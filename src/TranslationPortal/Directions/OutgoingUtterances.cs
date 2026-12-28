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
/// An utterance under a lag limit that cannot start in time is not voiced (G27): one waiting outside an engine step
/// is marked so as <paramref name="clock"/> passes its latest start, one in a step when the step ends, and one handed
/// over when Audio reports it expired.
/// Directions' thread only (R1): each step's end, Audio's reports, and the clock's wakes are handed back to it through
/// <paramref name="handBack"/>; each clip's identifier comes from <paramref name="clips"/>, which brings its reports here.
/// An utterance with no words leaves the queue and the transcript (<see cref="NoWords"/>), telling <paramref name="noSpeech"/>.
/// </summary>
internal sealed partial class OutgoingUtterances(
    Transcript transcript, RecentConversation conversation, Func<Action, bool> handBack, IOutgoingVoice voice, ClipReports clips,
    IClock clock, Action playFailureSound, Action<int> testBegan, Action<bool, TranscriptEntry?, OutgoingUtterance> testFinished, NoSpeechHeard noSpeech,
    Action<TranscriptEntry, SynthesizedClip> offerForReplay, CallTurnCoordination coordination) : IClipOwner
{
    // Mode changes discard the queue before entering the next mode. Only test utterances are admitted while off.
    private readonly List<OutgoingUtterance> inOrder = [];

    // A headset can still be draining the copy when the cable has already reported its end.
    private readonly HashSet<long> monitorCopies = [];

    // The utterance whose clip Audio has, from the hand-over until Audio reports its end: no other clip is handed
    // before then (G7: one at a time), even after a stop, since a stopped clip plays out what the endpoint already has.
    private Voicing? voicing;

    // The one wake for the earliest latest start among the utterances waiting outside an engine step.
    private IDisposable? wake;
    private Instant? wakeAt;

    /// <summary>The utterance whose hold is on, or null.</summary>
    public OutgoingUtterance? Held { get; private set; }

    /// <summary>
    /// Whether <see cref="DiscardUnvoiced"/> would stop or discard anything: voicing or an utterance it answers with the
    /// cancel sound, or a monitor copy still playing.
    /// </summary>
    public bool CanStopOrDiscard => StopsVoicingOrDiscards || monitorCopies.Count > 0;

    // A clip not yet being stopped, or an utterance being captured, in its steps, or waiting: what the cancel sound
    // answers (G30). A monitor copy left alone is no voicing to answer.
    private bool StopsVoicingOrDiscards => voicing is { Stopping: false } || inOrder.Count > 0;

    /// <summary>The engines stamped on the utterances that remain: captured, in steps, waiting, or being voiced.</summary>
    public IEnumerable<EngineName> StampedEngines() =>
        inOrder.Select(utterance => utterance.Stamp.Engine.Name)
            .Concat(voicing is { } current ? [current.Utterance.Stamp.Engine.Name] : []);

    /// <summary>Whether a call utterance of <paramref name="generation"/> remains that could still enter the recent conversation (G24).</summary>
    public bool MayEnterConversation(long generation) =>
        inOrder.Any(utterance => !utterance.IsTest && utterance.Stamp.ConversationGeneration == generation)
        || voicing is { Utterance: { IsTest: false } voiced } && voiced.Stamp.ConversationGeneration == generation;

    /// <summary>Begins a hold from <paramref name="begun"/>, stamped with <paramref name="stamp"/>; its entry is published at once.</summary>
    public void BeginHold(Instant begun, UtteranceStamp stamp, bool isTest) =>
        Held = Open(begun, stamp, isTest, detected: false);

    public OutgoingUtterance BeginDetected(Instant begun, UtteranceStamp stamp, bool isTest) =>
        Open(begun, stamp, isTest, detected: true);

    // A typed line's entry carries its text from the first revision and is never shown capturing.
    private OutgoingUtterance Open(Instant begun, UtteranceStamp stamp, bool isTest, bool detected, string? typed = null)
    {
        var entry = transcript.Open(
            Direction.Outgoing, isTest, stamp.Profile.UserLanguage, stamp.Profile.CallLanguage, stamp.Engine.Name, capturing: typed is null, recognizedText: typed);
        var utterance = new OutgoingUtterance(entry.Number, begun, stamp, isTest, detected);
        inOrder.Add(utterance);
        if (isTest)
        {
            testBegan(entry.Number);
        }
        noSpeech.Began(utterance.Number);
        return utterance;
    }

    public void CompleteDetection(OutgoingUtterance utterance, SpeechEnded end)
    {
        utterance.CompleteDetection(end);
        utterance.CaptureCompletedOrder = coordination.NextCaptureOrder();
        EndCapture(utterance);
        StartNextSteps();
        WakeAtNextLatestStart();
    }

    public void FailDetection(OutgoingUtterance utterance, string cause)
    {
        Fail(utterance, new StepFailure(FailureCause.EngineError, cause));
        WakeAtNextLatestStart();
    }

    /// <summary>
    /// Ends the hold, released at <paramref name="released"/>, with its samples up to <paramref name="end"/>; its steps
    /// begin once every sample up to there has arrived.
    /// </summary>
    public void Release(Instant released, Instant end, Instant? capturedThrough)
    {
        var held = Held!;
        held.Release(released, end, capturedThrough);
        if (held.Phase == UtterancePhase.Captured)
        {
            held.CaptureCompletedOrder = coordination.NextCaptureOrder();
        }

        EndCapture(held);
        Held = null;
        StartNextSteps();
        WakeAtNextLatestStart();
    }

    private void EndCapture(OutgoingUtterance utterance) =>
        transcript.Revise(utterance.Number, entry => entry with { Capturing = false });

    /// <summary>A captured block: each utterance still capturing takes its part of it.</summary>
    public void Take(CapturedBlock block)
    {
        foreach (var utterance in inOrder.Where(utterance => utterance is { Phase: UtterancePhase.Capturing, Detected: false }))
        {
            utterance.Take(block);
            if (utterance.Phase == UtterancePhase.Captured)
            {
                utterance.CaptureCompletedOrder = coordination.NextCaptureOrder();
            }
        }

        StartNextSteps();
        WakeAtNextLatestStart();
    }

    /// <summary>
    /// Leaving translating, or a cancel (G12): the clip being voiced is stopped, its outcome waiting for Audio's report
    /// of its end; the hold ends; and the utterance being captured and every one not yet voiced are discarded, their
    /// steps abandoned and their entries marked not voiced, except that one a cancel discards before any words were
    /// recognized for it leaves no entry (G18). Whether a clip was stopped or an utterance discarded (G30).
    /// </summary>
    public bool DiscardUnvoiced(bool cancelled = false)
    {
        var stopsOrDiscards = StopsVoicingOrDiscards;
        var why = cancelled ? NotVoicedReason.Cancelled : NotVoicedReason.Ended;
        if (voicing is { Stopping: false } current)
        {
            current.Stopping = true;
            current.StoppedFor = why;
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
        ClearContextWait();
        foreach (var utterance in inOrder)
        {
            _ = utterance.Abandon.CancelAsync();
            if (cancelled && transcript.Latest(utterance.Number)?.RecognizedText is null)
            {
                transcript.Withdraw(utterance.Number);
            }
            else
            {
                transcript.Revise(utterance.Number, entry => entry with { Outcome = UtteranceOutcome.NotVoiced, WhyNotVoiced = why });
            }
        }

        inOrder.Clear();
        coordination.ResumeDeferredListening();
        WakeAtNextLatestStart();
        return stopsOrDiscards;
    }

    /// <summary>At shutdown: every open step is abandoned.</summary>
    public void AbandonAll()
    {
        ClearContextWait();
        foreach (var utterance in inOrder)
        {
            _ = utterance.Abandon.CancelAsync();
        }

        wake?.Dispose();
    }

    /// <summary>
    /// The page acknowledged revision <paramref name="revision"/> of entry <paramref name="number"/>. Only a revision
    /// published for that entry that carries the text it voices counts, and it counts whether or not the clip is whole
    /// yet; anything else changes nothing.
    /// </summary>
    public void Acknowledge(int number, int revision)
    {
        if (inOrder.FirstOrDefault(utterance => utterance.Number == number) is not { } utterance
            || !UtteranceRules.IsAcknowledgedRevision(utterance.TextRevision, revision, transcript.LatestRevision(number)))
        {
            return;
        }

        utterance.Acknowledged = true;
        VoiceNext();
        WakeAtNextLatestStart();
    }

    /// <summary>Audio reports the clip's first sample began to play at <paramref name="at"/>: its entry gains the delay from the utterance's end.</summary>
    public void ClipStarted(long clipId, Instant at)
    {
        if (voicing is not { Started: false } current || current.ClipId != clipId)
        {
            return;
        }

        current.Started = true;
        var delay = at - current.Utterance.Ended!.Value;
        transcript.Revise(current.Utterance.Number, entry => entry with { Delay = delay, Steps = current.Utterance.Timings.For(delay) });
    }

    /// <summary>
    /// Audio reports the clip ended: played whole, voiced; stopped or lost after its start, cut short; before it, or
    /// expired, not voiced. The next clip may then be handed over.
    /// </summary>
    public void ClipEnded(long clipId, ClipEnd end)
    {
        monitorCopies.Remove(clipId);
        if (voicing is not { } current || current.ClipId != clipId)
        {
            return;
        }

        var outcome = UtteranceRules.OutcomeForClipEnd(end, current.Started);
        var why = UtteranceRules.WhyNotVoicedForClipEnd(end, current.Started, current.StoppedFor);
        var completed = transcript.Revise(current.Utterance.Number, entry => entry with { Outcome = outcome, WhyNotVoiced = why });
        if (completed is { Outcome: UtteranceOutcome.Voiced, IsTest: false, RecognizedText: { } recognized })
        {
            conversation.Add(current.Utterance.Stamp.ConversationGeneration, completed.Number, current.Utterance.Stamp.Profile.UserLanguage,
                current.Utterance.Stamp.Profile.CallLanguage, new(completed.Direction, recognized, completed.TranslatedText));
        }

        offerForReplay(completed, current.Clip);

        voicing = null;
        if (current.Utterance.IsTest)
        {
            testFinished(!current.Stopping && end == ClipEnd.LostWithEndpoint, completed, current.Utterance);
        }

        VoiceNext();
        WakeAtNextLatestStart();
    }

    private OutgoingUtterance? NextCaptured() =>
        inOrder.FirstOrDefault(utterance => utterance.Phase != UtterancePhase.Whole) is { Phase: UtterancePhase.Captured } next
            ? next
            : null;

    private void StartNextSteps()
    {
        if (NextCaptured() is not { } next)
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

                WakeAtNextLatestStart();
            });
        }
    }

    private void Recognize(OutgoingUtterance utterance)
    {
        if (SkipIfLate(utterance))
        {
            return;
        }

        // A typed line's submitted text is already its entry's recognized text (G7): no recognition.
        if (utterance.Typed)
        {
            TranslateOrVoice(utterance, transcript.Latest(utterance.Number)!);
            return;
        }

        var samples = utterance.TakeSamples();
        Run(utterance, UtteranceStep.Recognize, engine => engine.Recognize(samples, utterance.Stamp.Profile.UserLanguage, utterance.Abandon.Token), Recognized);
    }

    private void Recognized(OutgoingUtterance utterance, string text)
    {
        var recognized = transcript.Revise(utterance.Number, entry => entry with { RecognizedText = text });
        if (!SkipIfLate(utterance))
        {
            TranslateOrVoice(utterance, recognized);
        }
    }

    private void TranslateOrVoice(OutgoingUtterance utterance, TranscriptEntry recognized)
    {
        var text = recognized.RecognizedText!;
        var profile = utterance.Stamp.Profile;
        if (profile.IsSameLanguage)
        {
            // Nothing is translated (G17): the recognized text is the very string voiced, so the page must acknowledge
            // the revision carrying it (the G18 entry).
            utterance.TextRevision = recognized.Revision;
            Synthesize(utterance, text);
            return;
        }

        TranslateOrWaitForContext(utterance, text);
    }

    private void StartTranslate(OutgoingUtterance utterance, string text)
    {
        var profile = utterance.Stamp.Profile;
        // The engine may read its request after later clip reports, clears, or selections have changed the conversation.
        var turns = conversation.Snapshot(utterance.Stamp.ConversationGeneration);
        Run(
            utterance,
            UtteranceStep.Translate,
            engine => engine.Translate(text, profile.UserLanguage, profile.CallLanguage, profile.Context, turns, utterance.Abandon.Token),
            Translated);
    }

    private void Translated(OutgoingUtterance utterance, string text)
    {
        // The entry shows the very string given to synthesize (the G18 entry).
        utterance.TextRevision = transcript.Revise(utterance.Number, entry => entry with { TranslatedText = text }).Revision;
        if (SkipIfLate(utterance))
        {
            return;
        }

        Synthesize(utterance, text);
    }

    private void Synthesize(OutgoingUtterance utterance, string text) =>
        Run(
            utterance,
            UtteranceStep.Synthesize,
            engine => engine.Synthesize(
                text, utterance.Stamp.Profile.CallLanguage, utterance.Stamp.Voice, utterance.Abandon.Token, utterance.Stamp.Profile.VoiceStyle, utterance.Stamp.Speed),
            Synthesized);

    private void Synthesized(OutgoingUtterance utterance, SynthesizedClip clip)
    {
        // A clip with no samples voices nothing: the engine could not voice it (G19), and it is never shown as voiced (G18).
        if (clip.Samples is not { Length: > 0 } || clip.SampleRate <= 0)
        {
            Fail(utterance, StepFailure.EngineStopped);
            return;
        }

        if (SkipIfLate(utterance))
        {
            return;
        }

        utterance.Clip = clip;
        utterance.Phase = UtterancePhase.Whole;
        VoiceNext();
        AdvanceAfterStepExit();
    }

    private void Fail(OutgoingUtterance utterance, StepFailure failure)
    {
        ClearContextWaitIf(utterance);
        transcript.Revise(utterance.Number, entry => entry with { Outcome = UtteranceOutcome.Failed, Failure = failure });
        playFailureSound();
        inOrder.Remove(utterance);
        if (utterance.IsTest)
        {
            testFinished(false, null, utterance);
        }

        VoiceNext();
        AdvanceAfterStepExit();
    }

    /// <summary>
    /// Hands Audio the oldest utterance's clip once no clip is being voiced, it is whole, and its text was acknowledged
    /// (the "Whole, in order" and G18 entries), at the outgoing voice volume (G7).
    /// </summary>
    private void VoiceNext()
    {
        SkipWaitingLate();
        if (voicing is not null || inOrder.FirstOrDefault() is not { Phase: UtterancePhase.Whole, Acknowledged: true } next)
        {
            return;
        }

        inOrder.Remove(next);
        var clip = next.Clip!;
        next.Clip = null;
        voicing = new Voicing(next, clips.Take(this), clip);
        var playback = new Clip(voicing.ClipId, clip.Samples, clip.SampleRate, voice.Volume) { LatestStart = next.LatestStart };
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
    private void Run<T>(OutgoingUtterance utterance, UtteranceStep kind, Func<IEngine, Task<StepResult<T>>> step, Action<OutgoingUtterance, T> then)
    {
        utterance.Timings.Begin(kind, clock.Now);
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
        utterance.Timings.End(clock.Now, result?.ServedOn);
        if (result is null)
        {
            Fail(utterance, StepFailure.EngineStopped);
        }
        else if (result.Failure is { } noWords && NoWords.Recognized(noWords))
        {
            LeaveWithoutWords(utterance);
        }
        else if (result.Failure is { } failure)
        {
            Fail(utterance, failure);
        }
        else
        {
            then(utterance, result.Value!);
        }

        WakeAtNextLatestStart();
    }

    // No failure (G19): nothing voiced, no sound, no entry; the queue moves on.
    private void LeaveWithoutWords(OutgoingUtterance utterance)
    {
        transcript.Withdraw(utterance.Number);
        noSpeech.EndedWithoutWords(utterance.Number);
        inOrder.Remove(utterance);
        if (utterance.IsTest)
        {
            testFinished(false, null, utterance);
        }

        VoiceNext();
        AdvanceAfterStepExit();
    }

    /// <summary>Whether the clock has passed the latest start of <paramref name="utterance"/>: equality may still start (G27).</summary>
    private bool IsLate(OutgoingUtterance utterance) => UtteranceRules.IsPastLatestStart(utterance.LatestStart, clock.Now);

    /// <summary>
    /// After an engine step, or before the first: an utterance past its latest start goes no further and keeps what
    /// the engine produced; the queue then moves on.
    /// </summary>
    private bool SkipIfLate(OutgoingUtterance utterance)
    {
        if (!IsLate(utterance))
        {
            return false;
        }

        Skip(utterance);
        VoiceNext();
        AdvanceAfterStepExit();
        return true;
    }

    /// <summary>Whether it waits outside an engine step, where the clock alone can find it late; in a step, the step's end decides.</summary>
    private bool WaitsOutsideSteps(OutgoingUtterance utterance) =>
        utterance.Phase != UtterancePhase.InSteps || IsWaitingForContext(utterance);

    /// <summary>Marks not voiced each utterance past its latest start that waits outside an engine step.</summary>
    private void SkipWaitingLate()
    {
        var late = inOrder.Where(utterance => WaitsOutsideSteps(utterance) && IsLate(utterance)).ToList();
        foreach (var utterance in late)
        {
            // Failing an earlier one hands the queue on, which can already have settled a later one.
            if (inOrder.Contains(utterance))
            {
                Skip(utterance);
            }
        }

        if (late.Count > 0)
        {
            AdvanceAfterStepExit();
        }
    }

    private void Skip(OutgoingUtterance utterance)
    {
        ClearContextWaitIf(utterance);
        // A preparation failure it carries is what the engine would have answered first: it fails with that cause (G19).
        if (WaitsOutsideSteps(utterance)
            && utterance.Stamp.Preparation is { Recovered: false } preparation
            && preparation.TakeFailure() is { } failure)
        {
            Fail(utterance, failure);
            return;
        }

        utterance.Clip = null;
        inOrder.Remove(utterance);
        transcript.Revise(utterance.Number, entry => entry with { Outcome = UtteranceOutcome.NotVoiced, WhyNotVoiced = NotVoicedReason.PastLagLimit });
    }

    /// <summary>The clock wakes Directions just after the earliest latest start of an utterance waiting outside a step.</summary>
    private void WakeAtNextLatestStart()
    {
        var next = inOrder
            .Where(WaitsOutsideSteps)
            .Select(utterance => utterance.LatestStart)
            .Min();
        if (next == wakeAt)
        {
            return;
        }

        wake?.Dispose();
        wake = null;
        wakeAt = next;
        if (next is { } latest)
        {
            wake = clock.WakeAt(latest + TimeSpan.FromTicks(1), () => handBack(Woken));
        }
    }

    private void Woken()
    {
        VoiceNext();
        WakeAtNextLatestStart();
    }

    /// <summary>An utterance whose clip Audio has, and what Audio has reported of it.</summary>
    private sealed class Voicing(OutgoingUtterance utterance, long clipId, SynthesizedClip clip)
    {
        public OutgoingUtterance Utterance { get; } = utterance;

        public long ClipId { get; } = clipId;

        /// <summary>The voice clip itself, never its monitor copy, kept for replay once voiced (G18).</summary>
        public SynthesizedClip Clip { get; } = clip;

        public bool Started { get; set; }

        public bool Stopping { get; set; }

        /// <summary>Why it was stopped, for an outcome of not voiced when Audio reports no start (G18).</summary>
        public NotVoicedReason? StoppedFor { get; set; }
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
