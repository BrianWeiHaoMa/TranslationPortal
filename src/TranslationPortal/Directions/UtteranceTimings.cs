using TranslationPortal.Clock;
using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>An engine step of one utterance, as its time is counted.</summary>
internal enum UtteranceStep
{
    Recognize,
    Translate,
    Synthesize,
}

/// <summary>
/// Where an utterance's delay went (G18's delay, taken apart): the time its recognition, translation (null when nothing
/// was translated, G17), and synthesis took, the rest of the delay spent waiting outside those steps (behind an earlier
/// utterance, for preparation, or for the page's acknowledgment), and, for the local engine, where its models served
/// the steps, the processor when any step was served there; null for a step served nowhere the card could be used.
/// </summary>
public sealed record StepTimes(TimeSpan Recognize, TimeSpan? Translate, TimeSpan Synthesize, TimeSpan Waited, LocalModelsHardware? Hardware);

/// <summary>
/// One utterance's step times as Directions runs its steps, each start and end read from the one clock (R7), kept in
/// memory with the utterance only (N3, R4). Directions' thread only (R1).
/// </summary>
internal sealed class UtteranceTimings
{
    private readonly TimeSpan[] spent = new TimeSpan[3];
    private bool translated;
    private UtteranceStep? running;
    private Instant runningSince;
    private LocalModelsHardware? hardware;

    public void Begin(UtteranceStep step, Instant now)
    {
        running = step;
        runningSince = now;
    }

    /// <summary>The step begun last ended at <paramref name="now"/>, served on <paramref name="servedOn"/> when the engine said where.</summary>
    public void End(Instant now, LocalModelsHardware? servedOn)
    {
        if (running is not { } step)
        {
            return;
        }

        spent[(int)step] += now - runningSince;
        translated |= step == UtteranceStep.Translate;
        running = null;
        // A step served on the processor sets the utterance's pace, whatever served its other steps.
        if (servedOn is { } served && hardware is null or LocalModelsHardware.GraphicsCard)
        {
            hardware = served;
        }
    }

    /// <summary>The steps' times for an utterance whose voicing started <paramref name="delay"/> after it ended.</summary>
    public StepTimes For(TimeSpan delay)
    {
        var inSteps = spent[0] + spent[1] + spent[2];
        var waited = delay > inSteps ? delay - inSteps : TimeSpan.Zero;
        return new StepTimes(
            spent[(int)UtteranceStep.Recognize],
            translated ? spent[(int)UtteranceStep.Translate] : null,
            spent[(int)UtteranceStep.Synthesize],
            waited,
            hardware);
    }
}
