using TranslationPortal.Audio;
using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

/// <summary>
/// Shared utterance rules used by both outgoing and incoming queues (G15, G18, G27): acknowledgment revision check,
/// lag-limit comparison, and clip-end outcome mapping.
/// </summary>
internal static class UtteranceRules
{
    public static bool IsAcknowledgedRevision(int? textRevision, int revision, int? latestRevision) =>
        textRevision is { } carrying && revision >= carrying && revision <= latestRevision;

    public static bool IsPastLatestStart(Instant? latestStart, Instant now) =>
        latestStart is { } latest && now > latest;

    public static UtteranceOutcome OutcomeForClipEnd(ClipEnd end, bool started) =>
        end == ClipEnd.PlayedWhole ? UtteranceOutcome.Voiced
        : started ? UtteranceOutcome.CutShort
        : UtteranceOutcome.NotVoiced;
}
