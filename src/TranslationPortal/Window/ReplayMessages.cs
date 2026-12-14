using System.Text.Json.Nodes;
using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// What replay offers, beside <see cref="WindowMessages"/> (Composition Window, G18): the entries held for replay by
/// number and the one replaying, sent whenever either changes and again to a page that loaded. Numbers only (N3, R4).
/// </summary>
public static class ReplayMessages
{
    public const string StateType = "replay-state";

    public static string State(ReplayState state) => new JsonObject
    {
        ["type"] = StateType,
        ["available"] = new JsonArray([.. state.Available.Select(number => JsonValue.Create(number))]),
        ["playing"] = state.Playing,
    }.ToJsonString();
}
