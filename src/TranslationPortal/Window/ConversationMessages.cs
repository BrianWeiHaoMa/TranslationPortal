using System.Text.Json.Nodes;
using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The notice that a selection emptied the recent conversation, beside <see cref="WindowMessages"/>:
/// <c>conversation-emptied</c> with the words the page shows once (G24). The host sends it only to the page loaded when
/// it happened and keeps nothing to replay.
/// </summary>
internal static class ConversationMessages
{
    public const string EmptiedType = "conversation-emptied";

    public static string Emptied(ConversationEmptying cause) => new JsonObject
    {
        ["type"] = EmptiedType,
        ["text"] = cause switch
        {
            ConversationEmptying.Profile => "Recent conversation emptied for the new profile.",
            ConversationEmptying.Engine => "Recent conversation emptied for the new engine.",
            _ => throw new ArgumentOutOfRangeException(nameof(cause), cause, "Not a cause."),
        },
    }.ToJsonString();
}
