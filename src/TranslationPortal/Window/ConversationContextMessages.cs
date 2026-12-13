using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The recent conversation for Session's Translation context, beside <see cref="WindowMessages"/> (Composition Window,
/// G24): every turn held, oldest first, with its entry's number, direction, the languages its utterance was stamped with
/// (<c>en</c>, <c>ja</c>, <c>zh</c>), and its texts. A later revision replaces the earlier whole. Sent only to the page (N3).
/// </summary>
public static class ConversationContextMessages
{
    public const string ContextType = "conversation-context";

    public static string Context(ConversationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new JsonObject
        {
            ["type"] = ContextType,
            ["revision"] = context.Revision,
            ["items"] = new JsonArray([.. context.Items.Select(item => (JsonNode)new JsonObject
            {
                ["number"] = item.EntryNumber,
                ["direction"] = item.Turn.Direction == Direction.Outgoing ? "outgoing" : "incoming",
                ["recognizedLanguage"] = item.RecognizedLanguage.Name(),
                ["translatedLanguage"] = item.TranslatedLanguage.Name(),
                ["recognizedText"] = item.Turn.RecognizedText,
                ["translatedText"] = item.Turn.TranslatedText,
            })]),
        }.ToJsonString();
    }
}
