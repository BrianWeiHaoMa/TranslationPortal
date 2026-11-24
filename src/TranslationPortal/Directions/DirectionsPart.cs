using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// The Directions part (Composition Directions): owns the outgoing mode on its one thread (R1). Every other part hands it
/// events (a settings document, a presence report, captured sound, an engine's readiness, a key, an intent), and from
/// its state it alone decides what the outgoing direction lacks (G21) and the microphone's gain at Audio (the G6 entry).
/// While translating, each push-to-talk hold becomes one outgoing utterance (G8), taken through the engine's steps and
/// shown in the transcript. Each run starts in off; nothing of the mode is saved (State, Everything else).
/// </summary>
public sealed class DirectionsPart : IDisposable
{
    private readonly IClock clock;
    private readonly SettingsStore settings;
    private readonly Func<IAudioListener, AudioRouter> startAudio;
    private readonly IReadOnlyDictionary<EngineName, IEngine> engines;
    private readonly IDirectionsListener listener;
    private readonly DirectionsThread thread = new();
    private readonly Action engineChanged;
    private readonly OutgoingUtterances outgoing;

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
    private bool microphonePresent;
    private bool virtualMicrophonePresent;
    private List<PresenceReport>? answersDuringChoice;

    // Just after the last sample of the last block handled: the gain is confirmed up to here, so a key event handed
    // behind such a block takes effect from here, never recalling what passed (STAGE: instants and confirming a gain).
    private Instant? capturedThrough;
    private Instant translatingSince;

    private DirectionsPart(
        IClock clock, SettingsStore settings, Func<IAudioListener, AudioRouter> startAudio, IEnumerable<IEngine> engines, IDirectionsListener listener)
    {
        this.clock = clock;
        this.settings = settings;
        this.startAudio = startAudio;
        this.listener = listener;
        this.engines = engines.ToDictionary(engine => engine.Name);
        engineChanged = () => thread.Post(Reconsider);
        outgoing = new OutgoingUtterances(new Transcript(listener), thread.Post);
    }

    /// <summary>
    /// Starts Directions: Audio is started with Directions as its listener, the microphone's capture is kept open, and
    /// Settings hands it each document from the current one on. <paramref name="engines"/> are the engines there are,
    /// at most one per name; a selected engine not among them counts as not ready.
    /// </summary>
    public static DirectionsPart Start(
        IClock clock, SettingsStore settings, Func<IAudioListener, AudioRouter> startAudio, IEnumerable<IEngine> engines, IDirectionsListener listener)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(startAudio);
        ArgumentNullException.ThrowIfNull(engines);
        ArgumentNullException.ThrowIfNull(listener);
        var part = new DirectionsPart(clock, settings, startAudio, engines, listener);
        part.thread.Post(part.Begin);
        part.thread.Drained().GetAwaiter().GetResult();
        return part;
    }

    /// <summary>A hotkey pressed or released at <paramref name="at"/>, from any thread.</summary>
    public void HandKey(HotkeyAction hotkey, KeyMotion motion, Instant at) => thread.Post(() => OnKey(hotkey, motion, at));

    /// <summary>An intent from the page, from any thread; answered once Directions has handled it.</summary>
    public Task<IntentAnswer> HandIntent(Intent intent)
    {
        ArgumentNullException.ThrowIfNull(intent);
        var answer = new TaskCompletionSource<IntentAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!thread.Post(() => answer.SetResult(OnIntent(intent))))
        {
            answer.SetResult(IntentAnswer.No("TranslationPortal is closing."));
        }

        return answer.Task;
    }

    /// <summary>Completes once every event handed before the call has been handled.</summary>
    public Task Drained() => thread.Drained();

    public void Dispose()
    {
        thread.Post(() =>
        {
            subscription?.Dispose();
            capture?.Dispose();
            outgoing.AbandonAll();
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
        capture = router.OpenMicrophoneCapture();
        foreach (var engine in engines.Values)
        {
            engine.ReadinessChanged += engineChanged;
        }

        subscription = settings.Subscribe(handed => thread.Post(() => OnDocument(handed)));
    }

    private void OnDocument(SettingsDocument handed)
    {
        var volumeBefore = document?.OutgoingOriginalVolume;
        document = handed;
        if (!microphoneHanded || handed.Microphone != microphone)
        {
            ChooseMicrophone(handed.Microphone);
        }

        Reconsider();

        // A volume saved during a hold governs the rest of it, from the instant Directions takes it (G26).
        if (outgoing.Held is not null && handed.OutgoingOriginalVolume != volumeBefore)
        {
            router!.SetMicrophoneGain(MicrophoneGain(), Latest(clock.Now, capturedThrough));
        }
    }

    /// <summary>
    /// Hands Audio the chosen microphone, which counts as missing until Audio answers for it: reports handed before the
    /// choice are about an earlier one and are ignored, and the answer Audio gives during the call is taken at once.
    /// </summary>
    private void ChooseMicrophone(DeviceChoice? choice)
    {
        microphoneHanded = true;
        microphone = choice;
        microphonePresent = false;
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
            foreach (var answer in answers)
            {
                TakeMicrophoneReport(answer);
            }
        }
    }

    private void OnPresence(PresenceReport report, long place)
    {
        if (report.Device == AudioDevice.VirtualMicrophone)
        {
            virtualMicrophonePresent = report.IsPresent;
        }
        else if (place >= microphoneChosenAt)
        {
            TakeMicrophoneReport(report);
        }

        Reconsider();
    }

    private void TakeMicrophoneReport(PresenceReport report)
    {
        if (report.Microphone == microphone)
        {
            microphonePresent = report.IsPresent;
        }
    }

    // Blocks reach Directions only after their last sample was captured, and everything handed before them has been
    // handled, so the gain is settled through their last instant: in pass-through this alone keeps sound flowing.
    private void OnBlock(CapturedBlock block)
    {
        router!.ConfirmMicrophoneGainThrough(block.Last);
        capturedThrough = block.End;
        outgoing.Take(block);
    }

    private void OnKey(HotkeyAction hotkey, KeyMotion motion, Instant at)
    {
        if (hotkey == HotkeyAction.PushToTalk)
        {
            if (motion == KeyMotion.Press)
            {
                BeginHold(at);
            }
            else
            {
                EndHold(at);
            }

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
        }
    }

    /// <summary>
    /// A push-to-talk press: a hold begins only while translating (G8), never before translating was entered, stamped
    /// with the choices as they stand (the stamp entry), and the microphone is carried at the original volume (G26).
    /// </summary>
    private void BeginHold(Instant at)
    {
        if (mode != OutgoingMode.Translating || outgoing.Held is not null)
        {
            return;
        }

        var facts = Facts();
        var begun = Latest(Instant.Max(at, translatingSince), capturedThrough);
        outgoing.Begin(begun, UtteranceStamp.Take(document!, facts.Engine!, facts.Profile!));
        router!.SetMicrophoneGain(MicrophoneGain(), begun);
    }

    /// <summary>The release of a hold being captured ends its utterance there and closes the microphone; any other release does nothing.</summary>
    private void EndHold(Instant at)
    {
        if (outgoing.Held is not { } held)
        {
            return;
        }

        var end = Latest(Instant.Max(at, held.Begun), capturedThrough);
        outgoing.Release(end, capturedThrough);
        router!.SetMicrophoneGain(MicrophoneGain(), end);
    }

    private double MicrophoneGain() =>
        OutgoingNeeds.MicrophoneGain(mode, outgoing.Held is not null, document?.OutgoingOriginalVolume ?? 0);

    private static Instant Latest(Instant at, Instant? capturedThrough) =>
        capturedThrough is { } through ? Instant.Max(at, through) : at;

    private IntentAnswer OnIntent(Intent intent)
    {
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

    /// <summary>The user's switch: refused, changing nothing but the setback, when the mode it goes to lacks something (G21).</summary>
    private IntentAnswer Switch(OutgoingMode target)
    {
        var lacks = OutgoingNeeds.Lacks(target, Facts());
        if (lacks != OutgoingLacks.None)
        {
            setback = new OutgoingSetback(target, Refused: true, lacks);
            Publish();
            return IntentAnswer.No(OutgoingNeeds.Describe(target, lacks));
        }

        setback = null;
        Enter(target);
        Publish();
        return IntentAnswer.Yes;
    }

    /// <summary>After anything a mode needs may have changed: a mode that now lacks something goes to off before the next event (G21).</summary>
    private void Reconsider()
    {
        var lacks = OutgoingNeeds.Lacks(mode, Facts());
        if (lacks != OutgoingLacks.None)
        {
            setback = new OutgoingSetback(mode, Refused: false, lacks);
            Enter(OutgoingMode.Off);
        }

        Publish();
    }

    private void Enter(OutgoingMode target)
    {
        if (target == mode)
        {
            return;
        }

        if (mode == OutgoingMode.Translating)
        {
            outgoing.DiscardUnvoiced();
        }

        var now = clock.Now;
        if (target == OutgoingMode.Translating)
        {
            translatingSince = now;
        }

        mode = target;
        router!.SetMicrophoneGain(MicrophoneGain(), now);
    }

    private OutgoingFacts Facts() => new(
        microphone is not null && microphonePresent,
        virtualMicrophonePresent,
        document?.SelectedProfile,
        document is null ? null : engines.GetValueOrDefault(document.Engine));

    private void Publish()
    {
        if (document is null)
        {
            return;
        }

        var facts = Facts();
        var view = new DirectionsView(
            mode,
            OutgoingNeeds.Lacks(OutgoingMode.PassThrough, facts),
            OutgoingNeeds.Lacks(OutgoingMode.Translating, facts),
            setback,
            document.Engine,
            document.Engine.IsLocal(),
            OutgoingNeeds.TranslatingCarriesOwnVoice(mode, document.OutgoingOriginalVolume));
        if (view != lastView)
        {
            lastView = view;
            listener.ViewChanged(view);
        }
    }

    /// <summary>Audio's reports, queued onto Directions' thread in the order Audio made them.</summary>
    private sealed class AudioIntake(DirectionsPart part) : IAudioListener
    {
        public void MicrophoneCaptured(CapturedBlock block) => part.thread.Post(() => part.OnBlock(block));

        public void PresenceChanged(PresenceReport report)
        {
            if (part.thread.IsCurrent && part.answersDuringChoice is { } answers && report.Device == AudioDevice.Microphone)
            {
                answers.Add(report);
                return;
            }

            part.thread.Post(place => part.OnPresence(report, place));
        }

        // Directions plays no clip on the virtual microphone yet, so no clip's start or end can arrive.
        public void ClipStarted(long clipId, Instant at)
        {
        }

        public void ClipEnded(long clipId, ClipEnd end)
        {
        }
    }
}
