using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>
/// The outgoing utterances, in the order they began (the "Whole, in order" entry): the one being held, those whose
/// samples are still arriving or whose steps are to come, and those holding their whole clip. One utterance at a time
/// is taken through its stamped engine's three steps, oldest first; a failure marks it failed, retries nothing, and the
/// next proceeds (G19). Directions' thread only (R1): each step's end is handed back to it through
/// <paramref name="handBack"/>.
/// </summary>
internal sealed class OutgoingUtterances(Transcript transcript, Func<Action, bool> handBack)
{
    private static readonly StepFailure EngineStopped = new(FailureCause.EngineError, "The engine stopped with an error.");

    private readonly List<OutgoingUtterance> inOrder = [];

    /// <summary>The utterance whose hold is on, or null.</summary>
    public OutgoingUtterance? Held { get; private set; }

    /// <summary>Begins a hold from <paramref name="begun"/>, stamped with <paramref name="stamp"/>; its entry is published at once.</summary>
    public void Begin(Instant begun, UtteranceStamp stamp)
    {
        var utterance = new OutgoingUtterance(transcript.Open(Direction.Outgoing).Number, begun, stamp);
        inOrder.Add(utterance);
        Held = utterance;
    }

    /// <summary>Ends the hold at <paramref name="end"/>; its steps begin once every sample up to it has arrived.</summary>
    public void Release(Instant end, Instant? capturedThrough)
    {
        Held!.Release(end, capturedThrough);
        Held = null;
        StartNextSteps();
    }

    /// <summary>A captured block: each utterance still capturing takes its part of it.</summary>
    public void Take(CapturedBlock block)
    {
        foreach (var utterance in inOrder.Where(utterance => utterance.Phase == UtterancePhase.Capturing))
        {
            utterance.Take(block);
        }

        StartNextSteps();
    }

    /// <summary>
    /// Leaving translating (G12): the hold ends, and the utterance being captured and every one not yet voiced are
    /// discarded, their steps abandoned and their entries marked not voiced.
    /// </summary>
    public void DiscardUnvoiced()
    {
        Held = null;
        foreach (var utterance in inOrder)
        {
            utterance.Abandon.Cancel();
            transcript.Revise(utterance.Number, entry => entry with { Outcome = UtteranceOutcome.NotVoiced });
        }

        inOrder.Clear();
    }

    /// <summary>At shutdown: every open step is abandoned.</summary>
    public void AbandonAll()
    {
        foreach (var utterance in inOrder)
        {
            utterance.Abandon.Cancel();
        }
    }

    private void StartNextSteps()
    {
        if (inOrder.Any(utterance => utterance.Phase == UtterancePhase.InSteps)
            || inOrder.FirstOrDefault(utterance => utterance.Phase == UtterancePhase.Captured) is not { } next)
        {
            return;
        }

        next.Phase = UtterancePhase.InSteps;
        var samples = next.TakeSamples();
        Run(next, engine => engine.Recognize(samples, next.Stamp.Profile.UserLanguage, next.Abandon.Token), Recognized);
    }

    private void Recognized(OutgoingUtterance utterance, string text)
    {
        transcript.Revise(utterance.Number, entry => entry with { RecognizedText = text });
        var profile = utterance.Stamp.Profile;

        // The recent conversation does not exist yet: every translation is given an empty one (G17, G24).
        Run(
            utterance,
            engine => engine.Translate(text, profile.UserLanguage, profile.CallLanguage, profile.Context, [], utterance.Abandon.Token),
            Translated);
    }

    private void Translated(OutgoingUtterance utterance, string text)
    {
        transcript.Revise(utterance.Number, entry => entry with { TranslatedText = text });
        Run(
            utterance,
            engine => engine.Synthesize(text, utterance.Stamp.Profile.CallLanguage, utterance.Stamp.Voice, utterance.Abandon.Token),
            Synthesized);
    }

    private void Synthesized(OutgoingUtterance utterance, SynthesizedClip clip)
    {
        if (clip.Samples is null || clip.SampleRate <= 0)
        {
            Fail(utterance, EngineStopped);
            return;
        }

        utterance.Clip = clip;
        utterance.Phase = UtterancePhase.Whole;
        StartNextSteps();
    }

    private void Fail(OutgoingUtterance utterance, StepFailure failure)
    {
        transcript.Revise(utterance.Number, entry => entry with { Outcome = UtteranceOutcome.Failed, Failure = failure });
        inOrder.Remove(utterance);
        StartNextSteps();
    }

    /// <summary>Asks the stamped engine for one step and hands its end back to Directions' thread.</summary>
    private void Run<T>(OutgoingUtterance utterance, Func<IEngine, Task<StepResult<T>>> step, Action<OutgoingUtterance, T> then)
    {
        Task<StepResult<T>> asked;
        try
        {
            asked = step(utterance.Stamp.Engine);
        }
        catch (Exception thrown) when (thrown is not OutOfMemoryException)
        {
            asked = Task.FromException<StepResult<T>>(thrown);
        }

        // Handed back as the step ends, on the engine's thread: Directions then takes it in the order it ended.
        asked.ContinueWith(
            ended => handBack(() => StepEnded(utterance, ended, then)),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void StepEnded<T>(OutgoingUtterance utterance, Task<StepResult<T>> ended, Action<OutgoingUtterance, T> then)
    {
        if (utterance.Abandon.IsCancellationRequested || !inOrder.Contains(utterance))
        {
            return;
        }

        // A step that throws instead of ending in a failure is the engine's error (Composition Engines: one of four causes).
        var result = ended.IsCompletedSuccessfully ? ended.Result : null;
        if (result is null)
        {
            Fail(utterance, EngineStopped);
        }
        else if (result.Failure is { } failure)
        {
            Fail(utterance, failure);
        }
        else
        {
            then(utterance, result.Value!);
        }
    }
}
