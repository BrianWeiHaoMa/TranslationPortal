using System.Text;
using TranslationPortal.Engines;

namespace TranslationPortal.EngineHost;

/// <summary>
/// The text the translation model is given for one request: the profile's context, then the recent conversation in
/// order, each utterance with its direction, its recognized text and its translated text if it has one, then the
/// instruction and the text to translate (G17, Composition Engines). Nothing of the context or conversation is shortened
/// or left out; a request that does not fit fails instead (<see cref="HostTranslation"/>). Built after Hy-MT2's
/// published "background information" instruction, in English with the languages' English names.
/// </summary>
public static class TranslationPrompt
{
    /// <summary>
    /// The model's user turn for a request (<see cref="EngineHostWire.Translate"/>), without the chat template's markers;
    /// null when it lacks its text, names a language other than the three, or carries a turn with another direction.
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
        var hasConversation = conversation is { Count: > 0 };
        var prompt = new StringBuilder();
        if (hasContext)
        {
            prompt.Append("[Background Information]\n").Append(context).Append("\n\n");
        }

        if (hasConversation)
        {
            prompt.Append("[Recent Conversation]\n")
                .Append("Oldest first. Outgoing utterances were spoken by the user; incoming ones by the other side of the call.\n");
            foreach (var turn in conversation!)
            {
                var direction = turn.Direction switch
                {
                    EngineHostTurn.Outgoing => "Outgoing",
                    EngineHostTurn.Incoming => "Incoming",
                    _ => null,
                };
                if (direction is null || turn.RecognizedText is null)
                {
                    return null;
                }

                prompt.Append(direction).Append(", said: ").Append(turn.RecognizedText).Append('\n');
                if (turn.TranslatedText is { } translated)
                {
                    prompt.Append(direction).Append(", translated: ").Append(translated).Append('\n');
                }
            }

            prompt.Append('\n');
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
