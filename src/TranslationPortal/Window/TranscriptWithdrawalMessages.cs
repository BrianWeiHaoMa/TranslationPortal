using System.Text.Json.Nodes;

namespace TranslationPortal.Window;

/// <summary>
/// An entry that left the transcript, beside <see cref="WindowMessages"/> (Composition Window, G18): the page removes the
/// entry by its number and acknowledges nothing, since nothing of it is voiced.
/// </summary>
public static class TranscriptWithdrawalMessages
{
    public const string WithdrawnType = "entry-withdrawn";

    /// <summary>Entry <paramref name="number"/> left the transcript.</summary>
    public static string Withdrawn(int number) => new JsonObject
    {
        ["type"] = WithdrawnType,
        ["number"] = number,
    }.ToJsonString();
}
