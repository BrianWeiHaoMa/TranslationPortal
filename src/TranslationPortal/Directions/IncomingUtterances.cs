using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>
/// One incoming utterance captured from the chosen call app (G13): its detected samples, transcript entry number,
/// start stamp, and lag-limit deadline. Directions' thread only (R1).
/// </summary>
internal sealed class IncomingUtterance(int number, Instant begun, UtteranceStamp stamp, bool listeningOnly = false)
{
    private float[]? detectedSamples;

    public int Number { get; } = number;

    public Instant Begun { get; } = begun;

    public Instant? Ended { get; private set; }

    /// <summary>True when captured while listening with incoming off: recognized only, marked Heard, never voiced (G25).</summary>
    public bool ListeningOnly { get; } = listeningOnly;

    /// <summary>
    /// Whether it is recognized only, marked Heard and never voiced: while listening (G25), or under the same-language
    /// profile it was stamped with (G13, G16).
    /// </summary>
    public bool RecognizedOnly => ListeningOnly || Stamp.Profile.IsSameLanguage;

    /// <summary>
    /// The latest instant its first sample may begin to play on the headphones, or null when no limit is set or it is
    /// recognized only, since nothing of it is voiced to be late (G15).
    /// </summary>
    public Instant? LatestStart => !RecognizedOnly && Ended is { } ended && Stamp.LagLimit is { } limit ? ended + limit : null;

    public UtteranceStamp Stamp { get; } = stamp;

    public UtterancePhase Phase { get; set; } = UtterancePhase.Capturing;

    /// <summary>Monotonic sequence assigned on Directions' thread when capture completes (<see cref="UtterancePhase.Captured"/>).</summary>
    public long CaptureCompletedOrder { get; set; }

    /// <summary>True once recognition succeeded and admitted recognized text to conversation memory.</summary>
    public bool RecognitionCompleted { get; set; }

    public CancellationTokenSource Abandon { get; } = new();

    public SynthesizedClip? Clip { get; set; }

    public UtteranceTimings Timings { get; } = new();

    public int? TextRevision { get; set; }

    public bool Acknowledged { get; set; }

    public void CompleteDetection(SpeechEnded end)
    {
        Ended = end.At;
        detectedSamples = end.Samples;
        Phase = UtterancePhase.Captured;
    }

    public float[] TakeSamples()
    {
        var all = detectedSamples!;
        detectedSamples = null;
        return all;
    }
}

/// <summary>Audio's headphone clip route at the incoming voice volume now saved (G13).</summary>
internal interface IIncomingVoice
{
    double Volume { get; }

    void PlayOnHeadphones(Clip clip);

    void StopOnHeadphones(long clipId);
}

/// <summary>
/// The incoming utterances, in the order they began (G13, G15, G18, G19, G24): recognized in <c>CallLanguage</c>,
/// admitted to the recent conversation as soon as recognized text is published, translated to <c>UserLanguage</c>
/// (updating the retained turn in place), synthesized in the chosen <c>UserLanguage</c> voice, and voiced on the
/// headphones one at a time after page acknowledgment under the incoming lag limit. Shares <paramref name="clips"/>
/// with outgoing so clip IDs never collide across directions. Directions' thread only (R1).
/// </summary>
internal sealed partial class IncomingUtterances(
    Transcript transcript, RecentConversation conversation, Func<Action, bool> handBack, IIncomingVoice voice,
    ClipReports clips, IClock clock, Action playFailureSound, Action<TranscriptEntry, SynthesizedClip> offerForReplay,
    CallTurnCoordination coordination) : IClipOwner
{
    private readonly List<IncomingUtterance> inOrder = [];
    private Voicing? voicing;
    private IDisposable? wake;
    private Instant? wakeAt;

    /// <summary>The engines stamped on the incoming utterances that remain: captured, in steps, waiting, or being voiced.</summary>
    public IEnumerable<EngineName> StampedEngines() =>
        inOrder.Select(utterance => utterance.Stamp.Engine.Name)
            .Concat(voicing is { } current ? [current.Utterance.Stamp.Engine.Name] : []);

    /// <summary>Whether an utterance of <paramref name="generation"/> remains that could still enter the recent conversation (G24).</summary>
    public bool MayEnterConversation(long generation) =>
        inOrder.Any(utterance => utterance.Stamp.ConversationGeneration == generation);

    public IncomingUtterance BeginDetected(Instant begun, UtteranceStamp stamp, bool listeningOnly = false)
    {
        var utterance = new IncomingUtterance(
            transcript.Open(Direction.Incoming, isTest: false, stamp.Profile.CallLanguage, stamp.Profile.UserLanguage, stamp.Engine.Name, capturing: true).Number,
            begun, stamp, listeningOnly);
        inOrder.Add(utterance);
        return utterance;
    }

    public void CompleteDetection(IncomingUtterance utterance, SpeechEnded end)
    {
        utterance.CompleteDetection(end);
        utterance.CaptureCompletedOrder = coordination.NextCaptureOrder();
        transcript.Revise(utterance.Number, entry => entry with { Capturing = false });
        StartNextSteps();
        WakeAtNextLatestStart();
    }

    public void FailDetection(IncomingUtterance utterance, string cause)
    {
        Fail(utterance, new StepFailure(FailureCause.EngineError, cause));
        WakeAtNextLatestStart();
    }

    /// <summary>
    /// Turning incoming off (G13): stops any active incoming headphone clip, abandons queued/in-flight incoming
    /// utterances, and marks them not voiced, for <paramref name="why"/>. Never touches outgoing.
    /// </summary>
    public void DiscardUnvoiced(NotVoicedReason? why = NotVoicedReason.Ended)
    {
        if (voicing is { Stopping: false } current)
        {
            current.Stopping = true;
            current.StoppedFor = why;
            voice.StopOnHeadphones(current.ClipId);
        }

        foreach (var utterance in inOrder)
        {
            _ = utterance.Abandon.CancelAsync();
            transcript.Revise(utterance.Number, entry => entry with { Outcome = UtteranceOutcome.NotVoiced, WhyNotVoiced = why });
        }

        inOrder.Clear();
        WakeAtNextLatestStart();
    }

    /// <summary>At shutdown: abandons every open incoming step and disposes any lag-limit wake.</summary>
    public void AbandonAll()
    {
        foreach (var utterance in inOrder)
        {
            _ = utterance.Abandon.CancelAsync();
        }

        wake?.Dispose();
    }

    /// <summary>
    /// The page acknowledged revision <paramref name="revision"/> of entry <paramref name="number"/> (G18).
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

    public void ClipEnded(long clipId, ClipEnd end)
    {
        if (voicing is not { } current || current.ClipId != clipId)
        {
            return;
        }

        var outcome = UtteranceRules.OutcomeForClipEnd(end, current.Started);
        var why = UtteranceRules.WhyNotVoicedForClipEnd(end, current.Started, current.StoppedFor);
        var completed = transcript.Revise(current.Utterance.Number, entry => entry with { Outcome = outcome, WhyNotVoiced = why });
        offerForReplay(completed, current.Clip);

        voicing = null;
        VoiceNext();
        WakeAtNextLatestStart();
    }

    // The languages are the stamp's, the call's language heard and the user's language translated into (G16, G24).
    private void AdmitToConversation(IncomingUtterance utterance, string text) =>
        conversation.Add(utterance.Stamp.ConversationGeneration, utterance.Number, utterance.Stamp.Profile.CallLanguage,
            utterance.Stamp.Profile.UserLanguage, new(Direction.Incoming, text, null));

    private IncomingUtterance? NextCaptured() =>
        inOrder.FirstOrDefault(utterance => utterance.Phase != UtterancePhase.Whole) is { Phase: UtterancePhase.Captured } next
            ? next
            : null;

    private void StartNextSteps()
    {
        if (NextCaptured() is not { } next)
        {
            return;
        }

        if (coordination.ShouldDeferListening(next))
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

    private void Recognize(IncomingUtterance utterance)
    {
        if (SkipIfLate(utterance))
        {
            return;
        }

        var samples = utterance.TakeSamples();
        Run(utterance, UtteranceStep.Recognize, engine => engine.Recognize(samples, utterance.Stamp.Profile.CallLanguage, utterance.Abandon.Token), Recognized);
    }

    private void Recognized(IncomingUtterance utterance, string text)
    {
        utterance.RecognitionCompleted = true;
        if (utterance.RecognizedOnly)
        {
            // Recognized only, marked Heard without voicing, and admitted to the recent conversation (G13, G18, G24, G25).
            transcript.Revise(utterance.Number, entry => entry with { RecognizedText = text, Outcome = UtteranceOutcome.Heard });
            AdmitToConversation(utterance, text);
            inOrder.Remove(utterance);
            StartNextSteps();
            return;
        }

        transcript.Revise(utterance.Number, entry => entry with { RecognizedText = text });
        // Snapshot before adding so this utterance never receives its own turn and keeps the full preceding window (G24).
        var turns = conversation.Snapshot(utterance.Stamp.ConversationGeneration);
        AdmitToConversation(utterance, text);
        if (SkipIfLate(utterance))
        {
            return;
        }

        var profile = utterance.Stamp.Profile;
        Run(
            utterance,
            UtteranceStep.Translate,
            engine => engine.Translate(text, profile.CallLanguage, profile.UserLanguage, profile.Context, turns, utterance.Abandon.Token),
            Translated);
    }

    private void Translated(IncomingUtterance utterance, string text)
    {
        // The entry shows the very string given to synthesize (G18), and updates the retained conversation turn in place (G24).
        utterance.TextRevision = transcript.Revise(utterance.Number, entry => entry with { TranslatedText = text }).Revision;
        conversation.UpdateTranslatedText(utterance.Stamp.ConversationGeneration, utterance.Number, text);
        if (SkipIfLate(utterance))
        {
            return;
        }

        Run(
            utterance,
            UtteranceStep.Synthesize,
            engine => engine.Synthesize(
                text, utterance.Stamp.Profile.UserLanguage, utterance.Stamp.Voice, utterance.Abandon.Token, utterance.Stamp.Profile.VoiceStyle, utterance.Stamp.Speed),
            Synthesized);
    }

    private void Synthesized(IncomingUtterance utterance, SynthesizedClip clip)
    {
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
        StartNextSteps();
    }

    private void Fail(IncomingUtterance utterance, StepFailure failure)
    {
        transcript.Revise(utterance.Number, entry => entry with { Outcome = UtteranceOutcome.Failed, Failure = failure });
        playFailureSound();
        inOrder.Remove(utterance);
        VoiceNext();
        StartNextSteps();
    }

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
        voice.PlayOnHeadphones(playback);
    }

    private void Run<T>(IncomingUtterance utterance, UtteranceStep kind, Func<IEngine, Task<StepResult<T>>> step, Action<IncomingUtterance, T> then)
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

        asked.ContinueWith(
            ended => handBack(() => StepEnded(utterance, ended, then)),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void StepEnded<T>(IncomingUtterance utterance, Task<StepResult<T>> ended, Action<IncomingUtterance, T> then)
    {
        if (utterance.Abandon.IsCancellationRequested || !inOrder.Contains(utterance))
        {
            return;
        }

        var result = ended.IsCompletedSuccessfully ? ended.Result : null;
        utterance.Timings.End(clock.Now, result?.ServedOn);
        if (result is null)
        {
            Fail(utterance, StepFailure.EngineStopped);
        }
        else if (result.Failure is { } noWords && NoWords.Recognized(noWords))
        {
            // No failure (G19): nothing voiced, no sound, no entry; the queue moves on.
            transcript.Withdraw(utterance.Number);
            inOrder.Remove(utterance);
            VoiceNext();
            StartNextSteps();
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

    private bool IsLate(IncomingUtterance utterance) => UtteranceRules.IsPastLatestStart(utterance.LatestStart, clock.Now);

    private bool SkipIfLate(IncomingUtterance utterance)
    {
        if (!IsLate(utterance))
        {
            return false;
        }

        Skip(utterance);
        VoiceNext();
        StartNextSteps();
        return true;
    }

    private static bool WaitsOutsideSteps(IncomingUtterance utterance) => utterance.Phase != UtterancePhase.InSteps;

    private void SkipWaitingLate()
    {
        var late = inOrder.Where(utterance => WaitsOutsideSteps(utterance) && IsLate(utterance)).ToList();
        foreach (var utterance in late)
        {
            if (inOrder.Contains(utterance))
            {
                Skip(utterance);
            }
        }

        if (late.Count > 0)
        {
            StartNextSteps();
        }
    }

    private void Skip(IncomingUtterance utterance)
    {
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

    private sealed class Voicing(IncomingUtterance utterance, long clipId, SynthesizedClip clip)
    {
        public IncomingUtterance Utterance { get; } = utterance;

        public long ClipId { get; } = clipId;

        /// <summary>The voice clip itself, kept for replay once voiced (G18).</summary>
        public SynthesizedClip Clip { get; } = clip;

        public bool Started { get; set; }

        public bool Stopping { get; set; }

        /// <summary>Why it was stopped, for an outcome of not voiced when Audio reports no start (G18).</summary>
        public NotVoicedReason? StoppedFor { get; set; }
    }
}
