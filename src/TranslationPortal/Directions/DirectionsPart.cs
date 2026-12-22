using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// The Directions part (Composition Directions): owns the outgoing mode on its one thread (R1). Every other part hands it
/// events (a settings document, a presence report, captured sound, an engine's readiness, a key, an intent), and from
/// its state it alone decides what the outgoing direction lacks (G21) and the microphone's gain at Audio (the G6 entry).
/// While translating, each hold or detected speech interval becomes an outgoing utterance, taken through the engine's steps and
/// shown in the transcript, and voiced on the virtual microphone once the page has acknowledged its text (G7, G18). A
/// cancel, or leaving translating, stops the voice and discards what waits (G12). Each run starts in off, or in pass-through
/// as <c>DirectionsStartMode.cs</c> says; nothing of the mode is saved (State, Everything else).
/// </summary>
public sealed partial class DirectionsPart : IDisposable
{
    private readonly IClock clock;
    private readonly SettingsStore settings;
    private readonly Func<IAudioListener, AudioRouter> startAudio;
    private readonly IReadOnlyDictionary<EngineName, IEngine> engines;
    private readonly IDirectionsListener listener;
    private readonly DirectionsThread thread;
    private readonly Action<EngineName>? release;
    private readonly Action engineChanged;
    private readonly Transcript transcript;
    private readonly CallTurnCoordination coordination;
    private readonly OutgoingUtterances outgoing;
    private readonly IncomingUtterances incoming;
    private readonly OutgoingStamps stamps = new();
    private readonly ClipReports clips = new();
    private readonly Headphones headphones;

    private AudioRouter? router;
    private IDisposable? capture;
    private IDisposable? subscription;
    private SettingsDocument? document;
    private OutgoingMode mode = OutgoingMode.Off;
    private OutgoingSetback? setback;
    private DirectionsView? lastView;

    private bool microphoneHanded;
    private DeviceChoice? microphone;
    private long microphoneChosenAt;
    private string? runningMicrophoneId;
    private bool virtualMicrophonePresent;
    private VirtualCableListing cableListing = new(false, null);
    private List<(PresenceReport Report, long? Stream, long Order)>? answersDuringChoice;

    // Just after the last sample of the last block handled: the gain is confirmed up to here, so a key event handed
    // behind such a block takes effect from here, never recalling what passed (STAGE: instants and confirming a gain).
    private Instant? capturedThrough;

    private DirectionsPart(
        IClock clock, SettingsStore settings, Func<IAudioListener, AudioRouter> startAudio, IEnumerable<IEngine> engines, IDirectionsListener listener,
        Action<EngineName>? release = null)
    {
        this.clock = clock;
        this.settings = settings;
        this.startAudio = startAudio;
        this.listener = listener;
        this.engines = engines.ToDictionary(engine => engine.Name);
        this.release = release;
        thread = new DirectionsThread(AfterEvent);
        engineChanged = () => thread.Post(() => Reconsider());
        transcript = new Transcript(listener);
        coordination = new CallTurnCoordination(conversation);
        outgoing = new OutgoingUtterances(
            transcript, conversation, thread.Post, new OutgoingVoice(this), clips, clock, PlayFailureSound, HeadphoneTestFinished, noSpeechHeard,
            replayClips.Offer, coordination);
        incoming = new IncomingUtterances(
            transcript, conversation, thread.Post, new IncomingVoice(this), clips, clock, PlayIncomingFailureSound, replayClips.Offer,
            coordination);
        coordination.Attach(outgoing, incoming);
        headphones = new Headphones(() => thread.NextPlace);
    }

    /// <summary>
    /// Starts Directions: Audio is started with Directions as its listener, and Settings hands it each document from the
    /// current one on; the microphone's capture opens only on demand (<c>DirectionsMicrophoneCapture.cs</c>).
    /// <paramref name="engines"/> are the engines there are, at most one per name; a selected engine not among them counts as not ready. <paramref name="release"/> is handed,
    /// on Directions' thread, each engine once no selection, preparation, utterance or stamp still names it.
    /// <paramref name="startInPassThrough"/> is this PC's start choice (<c>DirectionsStartMode.cs</c>).
    /// </summary>
    public static DirectionsPart Start(
        IClock clock, SettingsStore settings, Func<IAudioListener, AudioRouter> startAudio, IEnumerable<IEngine> engines, IDirectionsListener listener,
        Action<EngineName>? release = null, bool startInPassThrough = false, bool preloadSavedLocalEngine = true)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(startAudio);
        ArgumentNullException.ThrowIfNull(engines);
        ArgumentNullException.ThrowIfNull(listener);
        var part = new DirectionsPart(clock, settings, startAudio, engines, listener, release)
        {
            startInPassThrough = startInPassThrough,
            preloadSavedLocalEngine = preloadSavedLocalEngine,
        };
        part.thread.Post(part.Begin);
        part.thread.Drained().GetAwaiter().GetResult();
        return part;
    }

    /// <summary>A hotkey pressed or released at <paramref name="at"/>, from any thread.</summary>
    public void HandKey(HotkeyAction hotkey, KeyMotion motion, Instant at) => thread.Post(() => OnKeyUnlessQuitting(hotkey, motion, at));

    /// <summary>An intent from the page, from any thread; answered once Directions has handled it.</summary>
    public Task<IntentAnswer> HandIntent(Intent intent)
    {
        ArgumentNullException.ThrowIfNull(intent);
        // Let WindowHost.WhenAnswered's ExecuteSynchronously continuation post directly to the window thread instead of queueing on the ThreadPool.
        var answer = new TaskCompletionSource<IntentAnswer>();
        if (!thread.Post(() => answer.SetResult(shuttingDown ? IntentAnswer.No(Quitting) : OnIntent(intent))))
        {
            answer.SetResult(IntentAnswer.No("TranslationPortal is closing."));
        }

        return answer.Task;
    }

    /// <summary>The page acknowledged revision <paramref name="revision"/> of transcript entry <paramref name="number"/>, from any thread.</summary>
    public void HandAcknowledgment(int number, int revision) => thread.Post(() =>
    {
        outgoing.Acknowledge(number, revision);
        incoming.Acknowledge(number, revision);
    });

    /// <summary>
    /// The page has loaded and listens, from any thread: Directions sends it the whole view state again, or the first one
    /// once it has one, every transcript entry of the run, each at its latest revision, then the recent conversation (sent
    /// after this event, by <see cref="PublishConversationContext"/>), all ordered with every later
    /// change by its thread (the G18 entry: "Directions sends the state and every entry again"). An utterance whose entry
    /// the page had not acknowledged goes on waiting for the page to acknowledge it now.
    /// </summary>
    internal void HandPageLoaded(long generation) => thread.Post(() =>
    {
        ResetMicrophoneMeterPage(generation, available: true);
        lastView = null;
        Publish();
        transcript.PublishAll();
        conversationContextSent = null;
        replaySent = null;
    });

    /// <summary>Completes once every event handed before the call has been handled.</summary>
    public Task Drained() => thread.Drained();

    public void Dispose()
    {
        thread.Post(() =>
        {
            subscription?.Dispose();
            samplesShutdown.Cancel();
            AbandonRoutePreparation();
            AbandonSelectionPreparation();
            AbandonStartupPreparation();
            speechDetector?.Dispose();
            previewDetector?.Dispose();
            EndMicrophoneCapture();
            outgoing.AbandonAll();
            DisposeIncoming();
            engineUseWake?.Dispose();
            UnwatchEngineReloads();
            foreach (var engine in engines.Values)
            {
                engine.ReadinessChanged -= engineChanged;
            }
        });
        thread.Dispose();
    }

    private void Begin()
    {
        router = startAudio(new AudioIntake(this));
        router.SetMicrophoneLevelFrom(null);
        foreach (var engine in engines.Values)
        {
            engine.ReadinessChanged += engineChanged;
        }

        WatchEngineReloads();
        subscription = settings.Subscribe(handed =>
        {
            var headphonesChoice = settings.HeadphonesChoiceVersion;
            thread.Post(() => OnDocument(handed, headphonesChoice));
        });
    }

    private void OnDocument(SettingsDocument handed, long headphonesChoiceVersion)
    {
        var before = document;
        var monitorBefore = document?.MonitorVolume;
        var engineBefore = document?.Engine;
        var takenAt = clock.Now;
        document = handed;
        TakeConversationSettings(before, handed);
        RememberOutgoingStamp(takenAt);
        RememberPreviewStamp(takenAt);
        RememberIncomingStamp(takenAt);
        if (handed.MonitorVolume != monitorBefore)
        {
            router!.SetMonitorVolume(handed.MonitorVolume);
        }

        if (!microphoneHanded || handed.Microphone != microphone)
        {
            ChooseMicrophone(handed.Microphone);
        }

        headphones.Choose(handed, headphonesChoiceVersion, router!);
        var hadCallAppCapture = TakeCallAppChoice(before, handed);

        TakeEngineChoice(engineBefore, handed.Engine);
        CheckPrerequisites(hadCallAppCapture: hadCallAppCapture);
        SettleStartMode();

        if (mode == OutgoingMode.Translating || HeadphoneTestActive)
        {
            TakeOutgoingCaptureChoices(before, Latest(takenAt, capturedThrough));
        }

        // The saved mute must reach Audio before the window clears the own-voice indication.
        Publish();
    }

    /// <summary>
    /// Hands Audio the chosen microphone, which counts as missing until Audio answers for it: reports handed before the
    /// choice are about an earlier one and are ignored, and the answer Audio gives during the call is taken at once.
    /// </summary>
    private void ChooseMicrophone(DeviceChoice? choice)
    {
        var previousStream = reportedMicrophoneStream;
        microphoneHanded = true;
        microphone = choice;
        runningMicrophoneId = null;
        reportedMicrophoneStream = null;
        microphoneChosenAt = thread.NextPlace;
        answersDuringChoice = [];
        try
        {
            router!.ChooseMicrophone(choice);
        }
        finally
        {
            var answers = answersDuringChoice;
            answersDuringChoice = null;
            foreach (var (report, stream, order) in answers)
            {
                TakeOrderedMicrophoneReport(report, stream, order);
            }

            OnMicrophoneStreamChanged(previousStream);
        }
    }

    private void OnPresence(PresenceReport report, long? stream, long place)
    {
        if (report.Device == AudioDevice.VirtualMicrophone)
        {
            virtualMicrophonePresent = report.IsPresent;
        }
        else if (report.Device == AudioDevice.Headphones)
        {
            headphones.Take(report, place);
        }

        Reconsider();
    }

    private void TakeMicrophoneReport(PresenceReport report, long? stream)
    {
        if (report.Choice == microphone)
        {
            runningMicrophoneId = report.EndpointId;
            reportedMicrophoneStream = stream;
        }
    }

    // Blocks reach Directions only after their last sample was captured, and everything handed before them has been
    // handled, so the gain is settled through their last instant: in pass-through this alone keeps sound flowing.
    private void OnBlock(CapturedBlock block)
    {
        router!.ConfirmMicrophoneGainThrough(block.Last);
        capturedThrough = Latest(block.End, capturedThrough);
        if (block.MicrophoneStream == reportedMicrophoneStream)
        {
            TakeOpenMic(block);
            TakeOpenMicPreview(block);
        }

        // A held interval also takes eligible samples already queued from the previous chosen microphone.
        outgoing.Take(block);
    }

    private void OnKey(HotkeyAction hotkey, KeyMotion motion, Instant at)
    {
        if (hotkey == HotkeyAction.PushToTalk)
        {
            OnPushToTalk(motion, at);
            return;
        }

        if (motion != KeyMotion.Press)
        {
            return;
        }

        switch (hotkey)
        {
            case HotkeyAction.PassThrough:
                Switch(mode == OutgoingMode.Translating ? OutgoingMode.PassThrough : OutgoingMode.Translating);
                break;
            case HotkeyAction.Off:
                Switch(OutgoingMode.Off);
                break;
            case HotkeyAction.Cancel:
                Cancel(at);
                break;
            case HotkeyAction.Incoming:
                SwitchIncoming(!incomingOn && preparingRoute is not { IncomingRequested: true });
                break;
            case HotkeyAction.ClearConversation:
                EmptyConversationByHotkey(at);
                break;
            case HotkeyAction.Replay:
                ReplayLatest();
                break;
        }
    }

    /// <summary>
    /// A push-to-talk press begins a translating hold or a test hold while the headphone test is on. Both use the same
    /// stamp and capture. Only translating opens the virtual microphone's gain (G6, G8, G26, G29). In off with no test
    /// on, or in pass-through, the press is answered by that mode's sound (G30).
    /// </summary>
    private void BeginHold(Instant at)
    {
        var wasDown = NotePushToTalkPressed();
        PlayPressedModeSound();
        var isTest = mode == OutgoingMode.Off;
        if (outgoing.Held is not null || waitingForCancelledHoldRelease
            || holdAllowedFrom is not { } since || at < since
            || (isTest ? !HeadphoneTestActive : mode != OutgoingMode.Translating))
        {
            NoteUncapturedPushToTalkPress(wasDown);
            return;
        }

        if (stamps.At(at)?.Utterance is not { } stamp)
        {
            return;
        }

        var begun = Latest(at, capturedThrough);
        outgoing.BeginHold(begun, stamp, isTest);
        stamps.ForgetBefore(at);
        if (!isTest)
        {
            router!.SetMicrophoneGain(MicrophoneGain(), begun);
        }

        Publish();
    }

    /// <summary>The release of a hold being captured ends its utterance there and closes the microphone; any other release clears key state.</summary>
    private void EndHold(Instant at)
    {
        var wasDown = ClearPushToTalkDown();
        if (outgoing.Held is not { } held)
        {
            EndUncapturedHold(at, wasDown);
            return;
        }

        var end = HoldEndsAt(at, held);
        outgoing.Release(at, end, capturedThrough);
        ApplyCaptureStyleAfterRelease(end);

        Publish();
    }

    private double MicrophoneGain() =>
        OutgoingNeeds.MicrophoneGain(mode, OpenMicEffective || outgoing.Held is not null, document?.OutgoingOriginalVolume ?? 0);

    /// <summary>Where a key event at <paramref name="at"/> ends <paramref name="held"/>: never before it began, nor before what was confirmed.</summary>
    private Instant HoldEndsAt(Instant at, OutgoingUtterance held) => Latest(Instant.Max(at, held.Begun), capturedThrough);

    private static Instant Latest(Instant at, Instant? capturedThrough) =>
        capturedThrough is { } through ? Instant.Max(at, through) : at;

    private IntentAnswer OnIntent(Intent intent)
    {
        if (intent.Name == Intent.PlayHeadphoneTestName)
        {
            return PlayHeadphoneTest();
        }

        if (intent.Name == Intent.StartHeadphoneTestName)
        {
            return intent.Arguments is { Count: 0 }
                ? StartHeadphoneTest()
                : IntentAnswer.No("Starting a headphone test takes no arguments.");
        }

        if (intent.Name == Intent.StopHeadphoneTestName)
        {
            return intent.Arguments is { Count: 0 }
                ? StopHeadphoneTest()
                : IntentAnswer.No("Stopping a headphone test takes no arguments.");
        }

        if (intent.Name == Intent.CancelName)
        {
            return CancelIntent(intent);
        }

        if ((ConversationIntent(intent) ?? ReplayIntent(intent) ?? SayTextIntent(intent) ?? CuePreviewIntent(intent)
            ?? OpenMicMeterIntent(intent)) is { } partAnswer)
        {
            return partAnswer;
        }

        if (intent.Name == Intent.ClearTranscriptName)
        {
            return ClearTranscript(intent);
        }

        if (intent.Name == Intent.SampleVoiceName)
        {
            return SampleVoice(intent);
        }

        if (intent.Name == Intent.IncomingModeName)
        {
            return OnIncomingIntent(intent);
        }

        if (intent.Name != Intent.OutgoingModeName)
        {
            return IntentAnswer.No($"No intent is named \"{intent.Name}\".");
        }

        if (intent.Arguments is null
            || !intent.Arguments.TryGetValue("mode", out var name)
            || !OutgoingModeNames.TryParse(name, out var target))
        {
            return IntentAnswer.No("The mode must be off, pass-through, or translating.");
        }

        return Switch(target);
    }

    private void Reconsider(IEngine? preparedSelection = null)
    {
        CheckPrerequisites(preparedSelection);
        Publish();
    }

    /// <summary>After anything a mode needs may have changed: a mode that now lacks something goes to off before the next event (G21).</summary>
    private void CheckPrerequisites(IEngine? preparedSelection = null, bool hadCallAppCapture = false)
    {
        AdoptMissingPendingEngine();
        var facts = Facts();
        ReconsiderHeadphoneTest(facts);
        var lacks = OutgoingNeeds.Lacks(mode, facts);
        if (lacks != OutgoingLacks.None)
        {
            setback = new OutgoingSetback(mode, Refused: false, lacks);
            Enter(OutgoingMode.Off);
            PlayWarningSound();
        }

        CheckIncomingPrerequisites(hadCallAppCapture, preparedSelection);
        ReconsiderRoutePreparation(facts, wentOff: lacks != OutgoingLacks.None, preparedSelection);
        RememberOutgoingStamp(clock.Now);
    }

    private bool Enter(OutgoingMode target)
    {
        if (target == mode)
        {
            return false;
        }

        if (mode == OutgoingMode.Translating)
        {
            outgoing.DiscardUnvoiced();
        }
        else if (mode == OutgoingMode.Off)
        {
            EndHeadphoneTest();
            headphoneTestSetback = null;
        }

        var now = clock.Now;
        stamps.Reset();
        mode = target;
        waitingForCancelledHoldRelease = false;
        ResetOutgoingCapture(now);
        RememberOutgoingStamp(now);
        router!.SetMicrophoneGain(MicrophoneGain(), now);
        return true;
    }

    private OutgoingFacts Facts() => new(
        microphone is not null && runningMicrophoneId is not null,
        virtualMicrophonePresent,
        document?.SelectedProfile,
        engines.GetValueOrDefault(effectiveEngine));

    private void AfterEvent()
    {
        // Re-evaluate any pre-translation context wait once the whole event (including prerequisite checks and shutdown)
        // has settled so deleting a profile or quitting never issues a doomed translation before discarding outgoing work.
        if (!shuttingDown)
        {
            outgoing.ReconsiderContextWait();
        }

        KeepOpenMicPreviewToState();
        KeepMicrophoneCaptureToDemand();
        // Engine and clip reports can change the recent conversation (its count, a budget eviction at the same count, whether
        // Clear would act), whether a cancel can act, or whether no speech was heard, alone.
        if (lastView is { } view && (view.RecentConversation != RecentConversationState() || view.CancelCanAct != CancelCanAct
            || view.NoSpeechHeard != noSpeechHeard.Shown))
        {
            Publish();
        }

        PublishConversationContext();
        PublishReplay();
        ReleaseUnusedEngines();
    }

    private void Publish()
    {
        // The first view shows the mode the run starts in.
        if (document is null || !startSettled)
        {
            return;
        }

        var facts = Facts();
        var microphoneView = DeviceView(AudioDevice.Microphone, document.Microphone, runningMicrophoneId);
        var view = new DirectionsView(
            mode,
            OutgoingNeeds.Lacks(OutgoingMode.PassThrough, facts),
            OutgoingNeeds.Lacks(OutgoingMode.Translating, facts),
            setback,
            effectiveEngine,
            effectiveEngine.IsLocal(),
            document.Engine,
            OutgoingNeeds.TranslatingCarriesOwnVoice(mode, document.OutgoingOriginalVolume),
            HeadphoneTestState(facts),
            microphoneView,
            DeviceView(AudioDevice.Headphones, document.Headphones, headphones.RunningEndpointId),
            new VirtualMicrophoneView(virtualMicrophonePresent, cableListing.Listed, cableListing.MicrophoneName, cableListing.RecordingPrograms),
            UpdateMicrophoneMeter(microphoneView.Present ? reportedMicrophoneStream : null))
        {
            Profiles = new(document.Profiles, document.SelectedProfileId, document.SeparateIncomingProfileId, facts.Engine?.Languages, EnginesLanguages()),
            SpeechDetectionFailure = speechDetectionFailure,
            CancelCanAct = CancelCanAct,
            CanSayText = CanSayText,
            NoSpeechHeard = noSpeechHeard.Shown,
            OutgoingSettings = OutgoingSettingsForView(document),
            RecentConversation = RecentConversationState(),
            Voices = VoicesState(),
            Incoming = IncomingState(),
            LocalModelsPreparing = LocalModelsPreparing(),
            RoutePreparing = preparingRoute is not null,
            TranslatingPending = preparingRoute is { TranslatingRequested: true },
            OpenMicPreview = OpenMicPreviewForView(),
        };
        view = WithSetbackOccurrences(view);
        if (view != lastView)
        {
            PublishConversationContext();
            lastView = view;
            listener.ViewChanged(view);
        }
    }

    /// <summary>Audio's reports, queued onto Directions' thread in the order Audio made them.</summary>
    private sealed partial class AudioIntake(DirectionsPart part) : IAudioListener
    {
        public void MicrophoneCaptured(CapturedBlock block) => part.thread.Post(() => part.OnBlock(block));

        public void MicrophoneLevelMeasured(MicrophoneReading reading) => part.thread.Post(() => part.OnMicrophoneLevel(reading));

        public void PresenceChanged(PresenceReport report, long? microphoneStream)
        {
            if (part.thread.IsCurrent && report.Device == AudioDevice.Headphones && part.headphones.TakeDuringChoice(report))
            {
                return;
            }

            part.thread.Post(place => part.OnPresence(report, microphoneStream, place));
        }

        public void VirtualCableListed(VirtualCableListing listing) => part.thread.Post(() =>
        {
            part.cableListing = listing;
            part.Publish();
        });

        public void DeviceOptionsChanged(AudioDeviceOptions options) => part.thread.Post(() =>
        {
            part.deviceOptions = options;
            part.Publish();
        });

        public void ClipStarted(long clipId, Instant at) => part.thread.Post(() => part.clips.Started(clipId, at));

        public void ClipEnded(long clipId, ClipEnd end) => part.thread.Post(() => part.clips.Ended(clipId, end));
    }

    /// <summary>The app's outgoing clip inputs at Audio, at the voice volume of the document in effect (G7, G29).</summary>
    private sealed class OutgoingVoice(DirectionsPart part) : IOutgoingVoice
    {
        public double Volume => part.document!.OutgoingVoiceVolume;

        public void PlayOnVirtualMicrophone(Clip clip, long monitorId) => part.router!.Play(clip, monitorId);

        public void PlayOnHeadphones(Clip clip) => part.PlayHeadphoneTestClip(clip);

        public void StopOnVirtualMicrophone(long clipId) => part.router!.Stop(clipId);

        public void StopOnHeadphones(long clipId) => part.router!.StopOnHeadphones(clipId);
    }
}
