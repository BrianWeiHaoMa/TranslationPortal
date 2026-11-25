using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>
/// The outgoing utterances, in the order they began (the "Whole, in order" entry): those being captured, those whose
/// samples are still arriving or whose steps are to come, and those holding their whole clip. One utterance at a time
/// is taken through its stamped engine's three steps, oldest first; a failure marks it failed and the next proceeds
/// (G19). One clip at a time is voiced through <paramref name="voice"/>, a test only in the headphones (G29): the
/// oldest utterance's, once it is whole and the page has acknowledged the entry carrying its text (the G18 entry).
/// Directions' thread only (R1): each step's end, and Audio's reports, are handed back to it through
/// <paramref name="handBack"/>; each clip's identifier comes from <paramref name="clips"/>, which brings its reports here.
/// </summary>
internal sealed class OutgoingUtterances(
    Transcript transcript, RecentConversation conversation, Func<Action, bool> handBack, IOutgoingVoice voice, ClipReports clips,
    Action playFailureSound, Action<bool> testFinished) : IClipOwner
{
    // Mode changes discard the queue before entering the next mode. Only test utterances are admitted while off.
    private readonly List<OutgoingUtterance> inOrder = [];

    // A headset can still be draining the copy when the cable has already reported its end.
    private readonly HashSet<long> monitorCopies = [];

    // The utterance whose clip Audio has, from the hand-over until Audio reports its end: no other clip is handed
    // before then (G7: one at a time), even after a stop, since a stopped clip plays out what the endpoint already has.
    private Voicing? voicing;

    /// <summary>The utterance whose hold is on, or null.</summary>
    public OutgoingUtterance? Held { get; private set; }

    public bool HasActiveTest => inOrder.Any(utterance => utterance.IsTest)
        || voicing is { Utterance.IsTest: true, Stopping: false };

    /// <summary>Begins a hold from <paramref name="begun"/>, stamped with <paramref name="stamp"/>; its entry is published at once.</summary>
    public void BeginHold(Instant begun, UtteranceStamp stamp, bool isTest) =>
        Held = Open(begun, stamp, isTest, detected: false);

    public OutgoingUtterance BeginDetected(Instant begun, UtteranceStamp stamp, bool isTest) =>
        Open(begun, stamp, isTest, detected: true);

    private OutgoingUtterance Open(Instant begun, UtteranceStamp stamp, bool isTest, bool detected)
    {
        var utterance = new OutgoingUtterance(transcript.Open(Direction.Outgoing, isTest).Number, begun, stamp, isTest, detected);
        inOrder.Add(utterance);
        return utterance;
    }

    public void CompleteDetection(OutgoingUtterance utterance, SpeechEnded end)
    {
        utterance.CompleteDetection(end);
        StartNextSteps();
    }

    public void FailDetection(OutgoingUtterance utterance, string cause) =>
        Fail(utterance, new StepFailure(FailureCause.EngineError, cause));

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
        foreach (var utterance in inOrder.Where(utterance => utterance is { Phase: UtterancePhase.Capturing, Detected: false }))
        {
            utterance.Take(block);
        }

        StartNextSteps();
    }

    /// <summary>
    /// Leaving translating, or a cancel (G12): the clip being voiced is stopped, its outcome waiting for Audio's report
    /// of its end; the hold ends; and the utterance being captured and every one not yet voiced are discarded, their
    /// steps abandoned and their entries marked not voiced.
    /// </summary>
    public void DiscardUnvoiced()
    {
        if (voicing is { Stopping: false } current)
        {
            current.Stopping = true;
            if (current.Utterance.IsTest)
            {
                voice.StopOnHeadphones(current.ClipId);
            }
            else
            {
                voice.StopOnVirtualMicrophone(current.ClipId);
            }
        }

        foreach (var monitorId in monitorCopies)
        {
            voice.StopOnHeadphones(monitorId);
        }

        monitorCopies.Clear();

        Held = null;
        foreach (var utterance in inOrder)
        {
            _ = utterance.Abandon.CancelAsync();
            transcript.Revise(utterance.Number, entry => entry with { Outcome = UtteranceOutcome.NotVoiced });
        }

        inOrder.Clear();
    }

    /// <summary>At shutdown: every open step is abandoned.</summary>
    public void AbandonAll()
    {
        foreach (var utterance in inOrder)
        {
            _ = utterance.Abandon.CancelAsync();
        }
    }

    /// <summary>
    /// The page acknowledged revision <paramref name="revision"/> of entry <paramref name="number"/>. Only a revision
    /// published for that entry that carries its translated text counts, and it counts whether or not the clip is whole
    /// yet; anything else changes nothing.
    /// </summary>
    public void Acknowledge(int number, int revision)
    {
        if (inOrder.FirstOrDefault(utterance => utterance.Number == number) is not { TextRevision: { } carrying } utterance
            || revision < carrying
            || revision > transcript.LatestRevision(number))
        {
            return;
        }

        utterance.Acknowledged = true;
        VoiceNext();
    }

    /// <summary>Audio reports the clip's first sample began to play at <paramref name="at"/>: its entry gains the delay from the utterance's end.</summary>
    public void ClipStarted(long clipId, Instant at)
    {
        if (voicing is not { Started: false } current || current.ClipId != clipId)
        {
            return;
        }

        current.Started = true;
        var end = current.Utterance.End!.Value;
        transcript.Revise(current.Utterance.Number, entry => entry with { Delay = at - end });
    }

    /// <summary>
    /// Audio reports the clip ended: played whole, voiced; stopped or lost after its start, cut short; before it, not
    /// voiced. The next clip may then be handed over.
    /// </summary>
    public void ClipEnded(long clipId, ClipEnd end)
    {
        monitorCopies.Remove(clipId);
        if (voicing is not { } current || current.ClipId != clipId)
        {
            return;
        }

        var outcome = end == ClipEnd.PlayedWhole ? UtteranceOutcome.Voiced
            : current.Started ? UtteranceOutcome.CutShort
            : UtteranceOutcome.NotVoiced;
        var completed = transcript.Revise(current.Utterance.Number, entry => entry with { Outcome = outcome });
        if (completed is { Outcome: UtteranceOutcome.Voiced, IsTest: false, RecognizedText: { } recognized })
        {
            conversation.Add(current.Utterance.Stamp.ConversationGeneration, new(completed.Direction, recognized, completed.TranslatedText));
        }

        voicing = null;
        if (current.Utterance.IsTest)
        {
            testFinished(!current.Stopping && end == ClipEnd.LostWithEndpoint);
        }

        VoiceNext();
    }

    private void StartNextSteps()
    {
        if (inOrder.FirstOrDefault(utterance => utterance.Phase != UtterancePhase.Whole) is not { Phase: UtterancePhase.Captured } next)
        {
            return;
        }

        next.Phase = UtterancePhase.InSteps;
        if (next.Stamp.Preparation is not { Recovered: false } preparation)
        {
            Recognize(next);
        }
        else if (preparation.TakeFailure() is { } failure)
        {
            Fail(next, failure);
        }
        else
        {
            EnginePreparation.Start(next.Stamp.Engine, next.Abandon.Token, handBack, retried =>
            {
                if (retried is not null)
                {
                    Fail(next, retried);
                }
                else
                {
                    preparation.Recovered = true;
                    Recognize(next);
                }
            });
        }
    }

    private void Recognize(OutgoingUtterance utterance)
    {
        var samples = utterance.TakeSamples();
        Run(utterance, engine => engine.Recognize(samples, utterance.Stamp.Profile.UserLanguage, utterance.Abandon.Token), Recognized);
    }

    private void Recognized(OutgoingUtterance utterance, string text)
    {
        transcript.Revise(utterance.Number, entry => entry with { RecognizedText = text });
        var profile = utterance.Stamp.Profile;

        // The engine may read its request after later clip reports, clears, or selections have changed the conversation.
        var turns = conversation.Snapshot(utterance.Stamp.ConversationGeneration);
        Run(
            utterance,
            engine => engine.Translate(text, profile.UserLanguage, profile.CallLanguage, profile.Context, turns, utterance.Abandon.Token),
            Translated);
    }

    private void Translated(OutgoingUtterance utterance, string text)
    {
        // The entry shows the very string given to synthesize (the G18 entry).
        utterance.TextRevision = transcript.Revise(utterance.Number, entry => entry with { TranslatedText = text }).Revision;
        Run(
            utterance,
            engine => engine.Synthesize(text, utterance.Stamp.Profile.CallLanguage, utterance.Stamp.Voice, utterance.Abandon.Token),
            Synthesized);
    }

    private void Synthesized(OutgoingUtterance utterance, SynthesizedClip clip)
    {
        // A clip with no samples voices nothing: the engine could not voice it (G19), and it is never shown as voiced (G18).
        if (clip.Samples is not { Length: > 0 } || clip.SampleRate <= 0)
        {
            Fail(utterance, StepFailure.EngineStopped);
            return;
        }

        utterance.Clip = clip;
        utterance.Phase = UtterancePhase.Whole;
        VoiceNext();
        StartNextSteps();
    }

    private void Fail(OutgoingUtterance utterance, StepFailure failure)
    {
        transcript.Revise(utterance.Number, entry => entry with { Outcome = UtteranceOutcome.Failed, Failure = failure });
        playFailureSound();
        inOrder.Remove(utterance);
        if (utterance.IsTest)
        {
            testFinished(false);
        }

        VoiceNext();
        StartNextSteps();
    }

    /// <summary>
    /// Hands Audio the oldest utterance's clip once no clip is being voiced, it is whole, and its text was acknowledged
    /// (the "Whole, in order" and G18 entries), at the outgoing voice volume (G7).
    /// </summary>
    private void VoiceNext()
    {
        if (voicing is not null || inOrder.FirstOrDefault() is not { Phase: UtterancePhase.Whole, Acknowledged: true } next)
        {
            return;
        }

        inOrder.Remove(next);
        var clip = next.Clip!;
        next.Clip = null;
        voicing = new Voicing(next, clips.Take(this));
        var playback = new Clip(voicing.ClipId, clip.Samples, clip.SampleRate, voice.Volume);
        if (next.IsTest)
        {
            voice.PlayOnHeadphones(playback);
            return;
        }

        var monitorId = clips.Take(this);
        monitorCopies.Add(monitorId);
        voice.PlayOnVirtualMicrophone(playback, monitorId);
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
            Fail(utterance, StepFailure.EngineStopped);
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

    /// <summary>An utterance whose clip Audio has, and what Audio has reported of it.</summary>
    private sealed class Voicing(OutgoingUtterance utterance, long clipId)
    {
        public OutgoingUtterance Utterance { get; } = utterance;

        public long ClipId { get; } = clipId;

        public bool Started { get; set; }

        public bool Stopping { get; set; }
    }
}

/// <summary>Audio's two clip routes, at the outgoing voice volume now saved (G7, G29).</summary>
internal interface IOutgoingVoice
{
    double Volume { get; }

    void PlayOnVirtualMicrophone(Clip clip, long monitorId);

    void PlayOnHeadphones(Clip clip);

    void StopOnVirtualMicrophone(long clipId);

    void StopOnHeadphones(long clipId);
}
