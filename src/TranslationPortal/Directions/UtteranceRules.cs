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

    /// <summary>
    /// Why a clip that ended unplayed was not voiced: expired, past the lag limit; stopped, for what stopped it; lost
    /// with its endpoint, its direction or test ended (G21). Null when it was voiced or cut short.
    /// </summary>
    public static NotVoicedReason? WhyNotVoicedForClipEnd(ClipEnd end, bool started, NotVoicedReason? stoppedFor) =>
        OutcomeForClipEnd(end, started) != UtteranceOutcome.NotVoiced ? null
        : end == ClipEnd.Expired ? NotVoicedReason.PastLagLimit
        : stoppedFor ?? NotVoicedReason.Ended;
}
