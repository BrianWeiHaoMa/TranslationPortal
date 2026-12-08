using System.Text.Json.Nodes;
using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The notice that a selection emptied the recent conversation, beside <see cref="WindowMessages"/>:
/// <c>conversation-emptied</c> with the words the page shows once (G24), and the clause and subject by which the page
/// joins it to that selection's confirmation (<see cref="SelectionConfirmations"/>). The host sends it only to the page
/// loaded when it happened and keeps nothing to replay.
/// </summary>
internal static class ConversationMessages
{
    public const string EmptiedType = "conversation-emptied";

    public static string Emptied(ConversationSelection selection) => new JsonObject
    {
        ["type"] = EmptiedType,
        ["text"] = selection.Cause switch
        {
            ConversationEmptying.Profile => "Conversation memory cleared for the new profile.",
            ConversationEmptying.Engine => "Conversation memory cleared for the new engine.",
            _ => throw new ArgumentOutOfRangeException(nameof(selection), selection.Cause, "Not a cause."),
        },
        ["clause"] = SelectionConfirmations.ClearedClause,
        ["subject"] = SelectionConfirmations.Subject(selection),
    }.ToJsonString();
}
