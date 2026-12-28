using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The page's <c>volume-match</c> intent: an action and the token the view gave for it. Directions alone judges both,
/// so a page showing an earlier engine, result or volume cannot act on a later one (G1, G7, G29, State Settings).
/// </summary>
internal static class VolumeMatchIntents
{
    public const string Name = "volume-match";

    public static bool Handles(string name) => name == Name;

    /// <summary>Whether <paramref name="intent"/> asks for a settings write, whose failure must outlive the page.</summary>
    public static bool Saves(Intent intent) => intent.Arguments.GetValueOrDefault("action") is "apply" or "undo";

    public static Task<IntentAnswer> Ask(DirectionsPart directions, Intent intent) =>
        intent.Arguments.Count == 2 && intent.Arguments.TryGetValue("action", out var action)
            && action is "start" or "cancel" or "preview" or "stop" or "apply" or "undo"
            && intent.Arguments.TryGetValue("token", out var token)
            ? directions.HandVolumeMatch(action, token)
            : Task.FromResult(IntentAnswer.No("Matching your volume takes an action and its token."));
}
