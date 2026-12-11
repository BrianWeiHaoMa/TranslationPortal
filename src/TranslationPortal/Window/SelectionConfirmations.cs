using System.Text.Json;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// One confirmation per selection (G16, G24): the words a saved profile or engine selection confirms with, and the
/// subject that ties it to the clearing of conversation memory the same selection causes. The clearing can arrive before
/// the save's answer (a profile) or after it (an engine's preparation), so the page merges the two by subject, never by
/// arrival time.
/// </summary>
internal static class SelectionConfirmations
{
    /// <summary>What a merged confirmation leads with when its selection emptied conversation memory.</summary>
    public const string ClearedClause = "Conversation memory cleared";

    public static IntentAnswer Engine(EngineName engine) =>
        new(true, $"{WindowMessages.EngineLabel(engine)} selected.") { Subject = Subject(engine) };

    /// <summary>A saved profile change confirmed with <paramref name="words"/>, about the profiles now governing.</summary>
    public static IntentAnswer Profiles(string words, SettingsDocument governing) =>
        new(true, words)
        {
            Subject = ProfilesSubject(governing.GoverningProfileId(Direction.Outgoing), governing.GoverningProfileId(Direction.Incoming)),
        };

    public static string Subject(ConversationSelection selection) => selection.Cause == ConversationEmptying.Engine
        ? Subject(selection.Engine ?? throw new ArgumentException("An engine selection names its engine.", nameof(selection)))
        : ProfilesSubject(selection.OutgoingProfileId, selection.IncomingProfileId);

    public static string Subject(EngineName engine) => "engine:" + engine.Name();

    private static string ProfilesSubject(string? outgoing, string? incoming) =>
        "profiles:" + JsonSerializer.Serialize(new[] { outgoing, incoming });
}
