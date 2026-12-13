using System.Text.Json.Nodes;

namespace TranslationPortal.Window;

/// <summary>
/// Entries the user cleared from the transcript, beside <see cref="WindowMessages"/> (Composition Window, G18): the page
/// removes them by number and acknowledges nothing. Numbers only, nothing of what they said (N3, R4).
/// </summary>
public static class TranscriptClearMessages
{
    public const string ClearedType = "transcript-cleared";

    /// <summary>Entries <paramref name="removedNumbers"/> left the transcript.</summary>
    public static string Cleared(IReadOnlyList<int> removedNumbers) => new JsonObject
    {
        ["type"] = ClearedType,
        ["removed"] = new JsonArray([.. removedNumbers.Select(number => JsonValue.Create(number))]),
    }.ToJsonString();
}
