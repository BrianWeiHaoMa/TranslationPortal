using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>Choices in force at a press or a detected start, even when its samples or key report arrive later.</summary>
internal sealed class OutgoingStamps
{
    private readonly List<(Instant Since, OutgoingStamp Stamp)> history = [];

    public void Reset() => history.Clear();

    public void Remember(Instant since, OutgoingStamp stamp)
    {
        if (history.Count == 0 || history[^1].Stamp != stamp)
        {
            history.Add((since, stamp));
        }
    }

    public OutgoingStamp? At(Instant at)
    {
        var index = history.FindLastIndex(choice => choice.Since <= at);
        return index < 0 ? null : history[index].Stamp;
    }

    /// <summary>Each remembered stamp, oldest first, with the instant the next one took over, or null for the latest.</summary>
    public IEnumerable<(OutgoingStamp Stamp, Instant? Until)> Intervals() =>
        history.Select((choice, index) => (choice.Stamp, index + 1 < history.Count ? history[index + 1].Since : (Instant?)null));

    public void ForgetBefore(Instant oldest)
    {
        var index = history.FindLastIndex(choice => choice.Since <= oldest);
        if (index > 0)
        {
            history.RemoveRange(0, index);
        }
    }
}

internal sealed record OutgoingStamp(UtteranceStamp? Utterance, SpeechTiming Timing, OpenMicSensitivity Sensitivity);

public sealed partial class DirectionsPart
{
    private void RememberOutgoingStamp(Instant at)
    {
        if (mode != OutgoingMode.Translating && !HeadphoneTestActive)
        {
            return;
        }

        var facts = Facts();
        var stamp = facts is { Engine: { } engine, Profile: { } profile } && engine.Languages.Contains(profile.CallLanguage)
            ? UtteranceStamp.Take(document!, engine, profile, failedPreparation, conversation.Generation)
            : null;
        // Readiness controls the live route. Even missing choices end the preceding stamp's interval.
        stamps.Remember(at, new OutgoingStamp(stamp, SavedOpenMicTiming(), document!.OpenMicSensitivity));
    }

    /// <summary>The open mic pause and maximum lengths saved now, as an utterance beginning now would be stamped with them.</summary>
    private SpeechTiming SavedOpenMicTiming() => new(
        TimeSpan.FromMilliseconds(document!.OpenMicPauseMilliseconds), TimeSpan.FromMilliseconds(document.OpenMicMaximumMilliseconds));
}
