using TranslationPortal.Clock;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>Choices in force when an incoming utterance begins, even when buffered frames report onset later.</summary>
internal sealed class IncomingStamps
{
    private readonly List<(Instant Since, IncomingStamp Stamp)> history = [];

    public void Reset() => history.Clear();

    public void Remember(Instant since, IncomingStamp stamp)
    {
        if (history.Count == 0 || history[^1].Stamp != stamp)
        {
            history.Add((since, stamp));
        }
    }

    public IncomingStamp? At(Instant at)
    {
        var index = history.FindLastIndex(choice => choice.Since <= at);
        return index < 0 ? null : history[index].Stamp;
    }

    /// <summary>Each remembered stamp, oldest first, with the instant the next one took over, or null for the latest.</summary>
    public IEnumerable<(IncomingStamp Stamp, Instant? Until)> Intervals() =>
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

internal sealed record IncomingStamp(UtteranceStamp? Utterance, SpeechTiming Timing);

public sealed partial class DirectionsPart
{
    private void RememberIncomingStamp(Instant at)
    {
        if ((!incomingOn && !listeningActive) || document is null)
        {
            return;
        }

        var facts = IncomingFactsNow();
        UtteranceStamp? stamp = null;
        if (IncomingNeeds.CanStamp(facts, incomingOn))
        {
            var engine = facts.Engine!;
            var profile = facts.Profile!;
            var voice = incomingOn ? UtteranceStamp.VoiceInUse(document, engine, profile.UserLanguage) : string.Empty;
            var lagLimit = incomingOn && document.IncomingLagLimitMilliseconds is { } milliseconds
                ? TimeSpan.FromMilliseconds(milliseconds)
                : (TimeSpan?)null;
            stamp = new UtteranceStamp(engine, profile, voice, incomingFailedPreparation, conversation.Generation, lagLimit, document.IncomingVoiceSpeed);
        }

        incomingStamps.Remember(at, new IncomingStamp(stamp, new SpeechTiming(
            TimeSpan.FromMilliseconds(document.IncomingPauseMilliseconds),
            TimeSpan.FromMilliseconds(document.IncomingMaximumMilliseconds))));
    }
}
