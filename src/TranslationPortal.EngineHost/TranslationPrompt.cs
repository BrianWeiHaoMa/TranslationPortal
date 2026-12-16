using System.Text;
using TranslationPortal.Engines;

namespace TranslationPortal.EngineHost;

/// <summary>
/// The text the translation model is given for one request: the profile's context and the recent conversation in order,
/// each utterance with its direction, its recognized text and its translated text if it has one, then the instruction
/// and the text to translate (G17, Composition Engines). Nothing of the context or conversation is shortened or left
/// out; a request that does not fit fails instead (<see cref="HostTranslation"/>). For Hy-MT2's own chat template with
/// a non-empty context, the recent conversation comes before <c>[Background Information]</c> and a glossary rule precedes
/// the context so naming rules hold even after conflicting turns; other models keep the default order and text.
/// </summary>
public static class TranslationPrompt
{
    private const string NamingRule =
        "Glossary rule: whenever a name is specified below for a person, title, or role, output that exact name instead of translating the title or role.";

    /// <summary>
    /// The model's user turn for a request (<see cref="EngineHostWire.Translate"/>), without the chat template's markers;
    /// null when it lacks its text, names an unsupported language, or carries a turn with another direction.
    /// </summary>
    /// <param name="text">The text to translate.</param>
    /// <param name="from">Its language's stored name.</param>
    /// <param name="to">The stored name of the language to translate it into.</param>
    /// <param name="context">The profile's context.</param>
    /// <param name="conversation">The recent conversation in order: each turn's direction, recognized text and translated text.</param>
    /// <param name="turn">The loaded model's turn framing, which gates Hy-MT2's context placement and glossary rule.</param>
    public static string? Text(
        string? text, string? from, string? to, string? context,
        IReadOnlyList<(string? Direction, string? RecognizedText, string? TranslatedText)>? conversation,
        TranslationTurn? turn = null)
    {
        if (text is null || LanguageName(from) is not { } fromName || LanguageName(to) is not { } toName)
        {
            return null;
        }

        var hasContext = !string.IsNullOrEmpty(context);
        var hasConversation = conversation is { Count: > 0 };
        var useNamingRule = turn?.NamingRule == true;
        var prompt = new StringBuilder();
        if (hasContext && !useNamingRule)
        {
            AppendBackground(includeNamingRule: false);
        }

        if (hasConversation)
        {
            prompt.Append("[Recent Conversation]\n")
                .Append("Oldest first. Outgoing utterances were spoken by the user; incoming ones by the other side of the call.\n");
            foreach (var item in conversation!)
            {
                var direction = item.Direction switch
                {
                    EngineHostTurn.Outgoing => "Outgoing",
                    EngineHostTurn.Incoming => "Incoming",
                    _ => null,
                };
                if (direction is null || item.RecognizedText is null)
                {
                    return null;
                }

                prompt.Append(direction).Append(", said: ").Append(item.RecognizedText).Append('\n');
                if (item.TranslatedText is { } translated)
                {
                    prompt.Append(direction).Append(", translated: ").Append(translated).Append('\n');
                }
            }

            prompt.Append('\n');
        }

        if (hasContext && useNamingRule)
        {
            AppendBackground(includeNamingRule: true);
        }

        var consider = (hasContext, hasConversation) switch
        {
            (true, true) => ", taking the provided background information and the recent conversation into consideration",
            (true, false) => ", taking the provided background information into consideration",
            (false, true) => ", taking the recent conversation into consideration",
            _ => "",
        };
        prompt.Append("Please translate the following ").Append(fromName).Append(" text into ").Append(toName).Append(consider)
            .Append(". Note that you should only output the translated result without any additional explanation.\n")
            .Append("[Source Text]\n")
            .Append(text);
        return prompt.ToString();

        void AppendBackground(bool includeNamingRule)
        {
            prompt.Append("[Background Information]\n");
            if (includeNamingRule)
            {
                prompt.Append(NamingRule).Append('\n');
            }

            prompt.Append(context).Append("\n\n");
        }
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
