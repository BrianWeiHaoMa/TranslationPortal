using System.Text.Json.Nodes;
using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The view's <c>volumeMatch</c>, beside <see cref="WindowMessages"/> (G7, G29): the one-sentence test's progress, the
/// change it suggests, and a token for each act the page may ask for. The view's own <c>engine</c> is the one a start
/// token discloses. Numbers and fixed reasons only, nothing of the sentence (N3, R4).
/// </summary>
internal static class VolumeMatchMessages
{
    public static JsonObject Match(VolumeMatchView match) => new()
    {
        ["startToken"] = match.StartToken,
        ["activeToken"] = match.ActiveToken,
        ["awaitingHold"] = match.AwaitingHold,
        ["awaitingSpeech"] = match.AwaitingSpeech,
        ["releaseHoldFirst"] = match.ReleaseHoldFirst,
        ["sentenceBegun"] = match.SentenceBegun,
        ["offer"] = match.Offer is { } offer
            ? new JsonObject
            {
                ["token"] = offer.Token,
                ["before"] = offer.Before,
                ["original"] = offer.Original,
                ["suggested"] = offer.Suggested,
                ["applied"] = offer.Applied,
            }
            : null,
        ["previewToken"] = match.PreviewToken,
        ["reason"] = match.Reason,
    };
}
