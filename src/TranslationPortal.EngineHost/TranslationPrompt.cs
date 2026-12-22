using System.Text;
using TranslationPortal.Engines;

namespace TranslationPortal.EngineHost;

/// <summary>
/// The text the translation model is given for one request: earlier conversation turns first (clearly marked as older
/// context to ignore after a topic shift), then the profile's background information and glossary rule (after earlier
/// turns so naming rules override conflicting earlier wording, yet before the immediate exchange so a profile topic is
/// never wedged between the latest turn and the source text), then the immediate latest exchange, then the instruction
/// and the text to translate (G16, G17, G24, Composition Engines). Nothing of the context or conversation is shortened
/// or left out; a request that does not fit fails instead (<see cref="HostTranslation"/>).
/// </summary>
public static class TranslationPrompt
{
    private const string NamingRule =
        "Strictly apply any naming rule below (use the exact specified name instead of translating a person, title, or role, even if conversation turns did not).";

    private const string EnforceGlossary =
        " Always enforce any naming or glossary rule from [Background Information and Glossary].";

    private const string TurnLegend =
        "Outgoing turns were spoken by the user; incoming turns by the other side of the call.";

    /// <summary>
    /// The model's user turn for a request (<see cref="EngineHostWire.Translate"/>), without the chat template's markers;
    /// null when it lacks its text, names an unsupported language, or carries a turn with another direction.
    /// </summary>
    /// <param name="text">The text to translate.</param>
    /// <param name="from">Its language's stored name.</param>
    /// <param name="to">The stored name of the language to translate it into.</param>
    /// <param name="context">The profile's context.</param>
    /// <param name="conversation">The recent conversation in order: each turn's direction, recognized text and translated text.</param>
    public static string? Text(
        string? text, string? from, string? to, string? context,
        IReadOnlyList<(string? Direction, string? RecognizedText, string? TranslatedText)>? conversation)
    {
        if (text is null || LanguageName(from) is not { } fromName || LanguageName(to) is not { } toName)
        {
            return null;
        }

        var hasContext = !string.IsNullOrEmpty(context);
        var turnCount = conversation?.Count ?? 0;
        var hasConversation = turnCount > 0;
        var hasEarlier = turnCount > 1;
        var prompt = new StringBuilder();
        if (hasEarlier)
        {
            prompt.Append("[Earlier Conversation (Older Context — Ignore After a Topic Shift)]\n")
                .Append("Oldest first. ").Append(TurnLegend).Append('\n');
            for (var i = 0; i < turnCount - 1; i++)
            {
                if (!AppendTurn(prompt, conversation![i]))
                {
                    return null;
                }
            }

            prompt.Append('\n');
        }

        if (hasContext)
        {
            prompt.Append("[Background Information and Glossary]\n")
                .Append(NamingRule).Append('\n')
                .Append(context).Append("\n\n");
        }

        if (hasConversation)
        {
            prompt.Append("[Latest Exchange (Immediate Context)]\n")
                .Append("The turn immediately before [Source Text].");
            if (!hasEarlier)
            {
                prompt.Append(' ').Append(TurnLegend);
            }

            prompt.Append('\n');
            if (!AppendTurn(prompt, conversation![turnCount - 1]))
            {
                return null;
            }

            prompt.Append('\n');
        }

        if (!hasConversation)
        {
            prompt.Append("Please translate the following ").Append(fromName).Append(" text into ").Append(toName);
            if (hasContext)
            {
                prompt.Append(", taking the provided background information into consideration.")
                    .Append(EnforceGlossary)
                    .Append(" Output only the translated result without any additional explanation.\n");
            }
            else
            {
                prompt.Append(". Note that you should only output the translated result without any additional explanation.\n");
            }
        }
        else
        {
            prompt.Append("Please translate the following ").Append(fromName).Append(" text into ").Append(toName)
                .Append(". Resolve omitted subjects, objects, pronouns, and ambiguous words from [Latest Exchange (Immediate Context)] first; ")
                .Append(hasEarlier ? "ignore [Earlier Conversation] after a topic shift, and ignore garbled or unrelated turns." : "ignore garbled or unrelated turns.");
            if (hasContext)
            {
                prompt.Append(EnforceGlossary);
            }

            prompt.Append(" Output only the translated result without any additional explanation.\n");
        }

        prompt.Append("[Source Text]\n")
            .Append(text);
        return prompt.ToString();
    }

    private static bool AppendTurn(StringBuilder prompt, (string? Direction, string? RecognizedText, string? TranslatedText) item)
    {
        var direction = item.Direction switch
        {
            EngineHostTurn.Outgoing => "Outgoing",
            EngineHostTurn.Incoming => "Incoming",
            _ => null,
        };
        if (direction is null || item.RecognizedText is null)
        {
            return false;
        }

        prompt.Append(direction).Append(", said: ").Append(item.RecognizedText).Append('\n');
        if (item.TranslatedText is { } translated)
        {
            prompt.Append(direction).Append(", translated: ").Append(translated).Append('\n');
        }

        return true;
    }

    private static string? LanguageName(string? stored) => stored switch
    {
        "en" => "English",
        "ja" => "Japanese",
        "zh" => "Chinese",
        "es" => "Spanish",
        _ => null,
    };
}
