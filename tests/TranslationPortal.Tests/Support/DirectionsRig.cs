using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Settings on a scratch folder, Audio over the edge stand-in with VB-CABLE, the scripted engine registered as
/// <c>local</c> and <c>gemini</c>, and Directions over all of them on the stand-in clock: the product's parts put
/// together as the app puts them, driven at their edges. Every helper waits until Directions has handled what it handed.
/// </summary>
public sealed class DirectionsRig : IDirectionsListener, IDisposable
{
    public const string MicrophoneId = "mic-1";
    public const string MicrophoneName = "Headset Microphone";
    public static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\app-1.0\Discord.exe", "Discord", "Discord Inc.");

    /// <summary>The format of Audio's captured blocks: a microphone in it reaches Directions sample for sample.</summary>
    public static readonly AudioFormat Mono16k = new(16_000, 1);

    private readonly CleanupSteps cleanup = new();
    private readonly List<DirectionsView> views = [];
    private readonly List<TranscriptEntry> entries = [];
    private readonly List<EngineName> released = [];

    /// <param name="folder">The settings folder; a scratch folder of the rig's own when null.</param>
    /// <param name="withCable">Whether VB-CABLE is installed.</param>
    /// <param name="engines">The engines registered; both when null.</param>
    /// <param name="audioListener">Stands between Audio and Directions' listener, when a check delays what Audio reports.</param>
    /// <param name="startInPassThrough">This PC's start choice, as the startup file holds it.</param>
    /// <param name="beforeStart">Changes Windows' devices before Directions starts.</param>
    public DirectionsRig(
        string? folder = null, bool withCable = true, EngineName[]? engines = null, Func<IAudioListener, IAudioListener>? audioListener = null,
        bool startInPassThrough = false, Action<StandInAudioEdge>? beforeStart = null, IEngine? localEngine = null)
    {
        try
        {
            folder ??= cleanup.Own(new ScratchFolder()).Path;
            Folder = folder;
            Edge = new StandInAudioEdge(Clock) { AfterCapture = Settle };
            Cable = withCable ? Edge.AddVirtualCable(StandInAudioEdge.Stereo48k) : null;
            beforeStart?.Invoke(Edge);
            Settings = SettingsStore.Open(folder);
            Local = new ScriptedEngine(EngineName.Local);
            Gemini = new ScriptedEngine(EngineName.Gemini);
            IEngine[] all = [localEngine ?? Local, Gemini];
            Directions = DirectionsPart.Start(
                Clock,
                Settings,
                listener => AudioRouter.Start(Edge, audioListener is null ? listener : audioListener(listener)),
                all.Where(engine => engines is null || engines.Contains(engine.Name)),
                this,
                name =>
                {
                    lock (released)
                    {
                        released.Add(name);
                    }

                    // As the composition's release of the local engine ends its host.
                    if (name == EngineName.Local)
                    {
                        if (localEngine is null)
                        {
                            Local.Unload();
                        }
                    }
                    else
                    {
                        Gemini.Unload();
                    }
                },
                startInPassThrough);
            cleanup.Own(Directions);
            Steps = new ScriptedSteps(Local, Gemini, Settle);
            Settle();
        }
        catch (Exception e)
        {
            cleanup.RollBack(e);
        }
    }

    public string Folder { get; }

    /// <summary>Each engine Directions released, in order: none of its selection, preparation, utterances or stamps remained.</summary>
    public List<EngineName> Released
    {
        get
        {
            lock (released)
            {
                return [.. released];
            }
        }
    }

    public StandInClock Clock { get; } = new();

    public StandInAudioEdge Edge { get; }

    /// <summary>VB-CABLE's playback endpoint: what reaches it is what the call hears.</summary>
    public StandInEndpoint? Cable { get; }

    public SettingsStore Settings { get; }

    public ScriptedEngine Local { get; }

    public ScriptedEngine Gemini { get; }

    public DirectionsPart Directions { get; }

    /// <summary>Every view state Directions sent, in order.</summary>
    public IReadOnlyList<DirectionsView> Views
    {
        get
        {
            lock (views)
            {
                return [.. views];
            }
        }
    }

    public DirectionsView View => Views[^1];

    /// <summary>Every transcript entry revision Directions published, in order.</summary>
    public IReadOnlyList<TranscriptEntry> Entries
    {
        get
        {
            lock (entries)
            {
                return [.. entries];
            }
        }
    }

    /// <summary>The latest revision of entry <paramref name="number"/>.</summary>
    public TranscriptEntry Entry(int number) => Entries.Last(entry => entry.Number == number);

    /// <summary>
    /// While true, every entry revision is acknowledged as it is published, as the page does once it shows it; while
    /// false, a check acknowledges with <see cref="Acknowledge"/>.
    /// </summary>
    public bool AcknowledgeEachEntry { get; set; }

    /// <summary>The thread each view state was sent on.</summary>
    public List<int> ViewThreads { get; } = [];

    public Action<DirectionsView>? AfterView { get; set; }

    /// <summary>
    /// Adds the user's microphone to Windows' list, by default in the virtual microphone's own format so its samples can
    /// be found there whole; in <see cref="Mono16k"/>, its samples reach Directions whole.
    /// </summary>
    public StandInEndpoint AddMicrophone(string id = MicrophoneId, string name = MicrophoneName, AudioFormat? format = null)
    {
        var microphone = Edge.AddMicrophone(id, name, format ?? StandInAudioEdge.Stereo48k);
        Settle();
        return microphone;
    }

    public void ChooseMicrophone(string id = MicrophoneId, string name = MicrophoneName)
    {
        Assert.True(Settings.ChooseMicrophone(new DeviceChoice(id, name)).IsSaved);
        Settle();
    }

    /// <summary>
    /// The page shows Audio's microphone chooser (visit <paramref name="visit"/>), or leaves it (null): in a visible
    /// window that keeps the microphone's capture open while the outgoing direction is off.
    /// </summary>
    public void ShowMicrophoneChooser(int? visit = 1)
    {
        Directions.HandMicrophoneChooser(visit);
        Settle();
    }

    /// <summary>The native window is shown, or hidden or minimized.</summary>
    public void ShowWindow(bool visible)
    {
        Directions.HandWindowVisible(visible);
        Settle();
    }

    /// <summary>Creates a profile and selects it.</summary>
    public string SelectNewProfile(Language user = Language.Japanese, Language call = Language.English)
    {
        var created = Settings.CreateProfile("Apex – Japanese", user, call, "We are playing Apex Legends.");
        Assert.True(created.IsSaved);
        Assert.True(Settings.SelectProfile(created.ProfileId!).IsSaved);
        Settle();
        return created.ProfileId!;
    }

    /// <summary>A microphone added and chosen, a profile selected, the local engine selected and ready: translating needs nothing more.</summary>
    public StandInEndpoint MakeEverythingPresent(AudioFormat? microphoneFormat = null)
    {
        var microphone = AddMicrophone(format: microphoneFormat);
        ChooseMicrophone();
        SelectNewProfile();
        Local.SetReady(true);
        Settle();
        return microphone;
    }

    /// <summary>
    /// Everything present, the headphones chosen with mode sounds silenced, the monitor at <paramref name="monitor"/>,
    /// and the outgoing lag limit saved; returns the headphones.
    /// </summary>
    public StandInEndpoint MakeEverythingPresentUnderLagLimit(int? lagLimitMilliseconds, double monitor = 0)
    {
        MakeEverythingPresent();
        var headphones = Edge.AddHeadphones();
        Assert.True(Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        Assert.True(Settings.SetModeSoundsSilenced(true).IsSaved);
        Assert.True(Settings.SetMonitorVolume(monitor).IsSaved);
        Assert.True(Settings.SetOutgoingLagLimitMilliseconds(lagLimitMilliseconds).IsSaved);
        Settle();
        return headphones;
    }

    public StandInProcess AddCallApp(
        CallAppChoice? choice = null,
        int pid = 20,
        int parentPid = 0,
        long createdAtTicks = 200,
        AudioFormat? format = null,
        bool notify = true)
    {
        var chosen = choice ?? Discord;
        var process = Edge.AddProcess(pid, parentPid, createdAtTicks, chosen.Path, chosen.ProductName, chosen.CompanyName, format: format ?? Mono16k, notify: notify);
        Settle();
        return process;
    }

    public void ChooseCallApp(CallAppChoice? choice = null)
    {
        Assert.True(Settings.ChooseCallApp(choice ?? Discord).IsSaved);
        Settle();
    }

    public (StandInProcess CallApp, StandInEndpoint Headphones) MakeIncomingReady(
        CallAppChoice? choice = null,
        AudioFormat? callAppFormat = null,
        int? lagLimitMilliseconds = null,
        bool silenceModeSounds = false)
    {
        var app = AddCallApp(choice, format: callAppFormat ?? Mono16k);
        ChooseCallApp(choice ?? Discord);
        var headphones = Edge.AddHeadphones();
        Assert.True(Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        if (Settings.Current.SelectedProfileId is null)
        {
            SelectNewProfile();
        }

        if (silenceModeSounds)
        {
            Assert.True(Settings.SetModeSoundsSilenced(true).IsSaved);
        }

        if (lagLimitMilliseconds is not null)
        {
            Assert.True(Settings.SetIncomingLagLimitMilliseconds(lagLimitMilliseconds).IsSaved);
        }

        Local.SetReady(true);
        Settle();
        return (app, headphones);
    }

    public IntentAnswer SwitchIncoming(bool on) => Ask(Intent.SwitchIncoming(on));

    public void Settle() => Directions.Drained().GetAwaiter().GetResult();

    /// <summary>Moves time, letting Directions handle each period's blocks before that period's render, as it keeps up in the app.</summary>
    public void Advance(TimeSpan span)
    {
        Edge.Advance(span);
        Settle();
    }

    public void Press(HotkeyAction hotkey)
    {
        var waitForTranslating = hotkey == HotkeyAction.PassThrough
            && View.Mode != OutgoingMode.Translating
            && View.TranslatingLacks == OutgoingLacks.None
            && EffectiveEngine.PreparesAutomatically;
        var waitForIncoming = hotkey == HotkeyAction.Incoming
            && !View.Incoming.On
            && View.Incoming.Lacks == IncomingLacks.None
            && EffectiveEngine.PreparesAutomatically;
        Directions.HandKey(hotkey, KeyMotion.Press, Clock.Now);
        Settle();
        if (waitForTranslating)
        {
            WaitForView(view => view.Mode == OutgoingMode.Translating);
        }
        else if (waitForIncoming)
        {
            WaitForView(view => !view.Incoming.Pending);
        }
    }

    public void Release(HotkeyAction hotkey)
    {
        Directions.HandKey(hotkey, KeyMotion.Release, Clock.Now);
        Settle();
    }

    /// <summary>The scripted engines' steps, as the check ends or fails them.</summary>
    public ScriptedSteps Steps { get; }

    /// <summary>Ends the one open <c>recognize</c> step with <paramref name="text"/>; returns what it was given.</summary>
    public RecognizeGiven EndRecognize(string text) => Steps.EndRecognize(text);

    /// <summary>Ends the one open <c>translate</c> step with <paramref name="text"/>; returns what it was given.</summary>
    public TranslateGiven EndTranslate(string text) => Steps.EndTranslate(text);

    /// <summary>The clip <see cref="EndSynthesize"/> gives by default: 200 ms at 0.25, 24 kHz mono.</summary>
    public static SynthesizedClip ShortClip => ScriptedSteps.ShortClip;

    /// <summary>Ends the one open <c>synthesize</c> step with <paramref name="clip"/>, by default <see cref="ShortClip"/>; returns what it was given.</summary>
    public SynthesizeGiven EndSynthesize(SynthesizedClip? clip = null) => Steps.EndSynthesize(clip);

    /// <summary>A synthesized clip of one level, 24 kHz mono.</summary>
    public static SynthesizedClip ClipAt(float level, TimeSpan length) => new(Signals.Constant(level, length, 24_000), 24_000);

    /// <summary>A push-to-talk hold of 0.3 s while translating, then 50 ms more; returns its release's instant.</summary>
    public Instant Hold()
    {
        Press(HotkeyAction.PushToTalk);
        Advance(TimeSpan.FromMilliseconds(300));
        var releasedAt = Clock.Now;
        Release(HotkeyAction.PushToTalk);
        Advance(TimeSpan.FromMilliseconds(50));
        return releasedAt;
    }

    /// <summary>One channel of every frame handed to the virtual microphone that is not silent: with the microphone silent, the clips'.</summary>
    public List<float> ClipFrames() => Signals.Channel(Cable!.HandedToEveryStream, 2, 0).Where(sample => sample != 0).ToList();

    /// <summary>The page acknowledges revision <paramref name="revision"/> of entry <paramref name="number"/>.</summary>
    public void Acknowledge(int number, int revision)
    {
        Directions.HandAcknowledgment(number, revision);
        Settle();
    }

    /// <summary>The page acknowledges the latest revision of entry <paramref name="number"/>.</summary>
    public void Acknowledge(int number) => Acknowledge(number, Entry(number).Revision);

    /// <summary>The user cancels with the cancel hotkey.</summary>
    public void Cancel() => Press(HotkeyAction.Cancel);

    /// <summary>Fails the one open step given a <typeparamref name="TGiven"/>.</summary>
    public void FailStep<TGiven>(FailureCause cause, string sentence) => Steps.FailStep<TGiven>(cause, sentence);

    /// <summary>The one open step, of either engine, given a <typeparamref name="TGiven"/>.</summary>
    public ScriptedStep OpenStep<TGiven>() => Steps.OpenStep<TGiven>();

    /// <summary>Every step of either engine given a <typeparamref name="TGiven"/>, open or ended, in the order each engine was asked.</summary>
    public List<TGiven> Given<TGiven>() => Steps.Given<TGiven>();

    /// <summary>
    /// The capture instant of each frame of a stereo 48 kHz ramp (frame n is (n + 1) / 2^20, <see cref="Signals.Ramp"/>),
    /// fed from <paramref name="fedFrom"/>, that reached the virtual microphone at <paramref name="gain"/>.
    /// </summary>
    public List<Instant> CarriedCaptureInstants(Instant fedFrom, double gain) =>
        Signals.Channel(Cable!.HandedToEveryStream, 2, 0)
            .Where(sample => sample != 0)
            .Select(sample => fedFrom.PlusFrames((long)Math.Round(sample / gain * 1_048_576d) - 1, 48_000))
            .ToList();

    public IntentAnswer Switch(OutgoingMode mode) => Ask(Intent.SwitchOutgoing(mode));

    public IntentAnswer Ask(Intent intent)
    {
        var automatic = EffectiveEngine.PreparesAutomatically;
        var answer = AnswerTo(Directions.HandIntent(intent));
        if (answer.Accepted && automatic)
        {
            if (intent.Name == Intent.OutgoingModeName && intent.Arguments["mode"] == "translating")
            {
                WaitForView(view => view.Mode == OutgoingMode.Translating);
            }
            else if (intent.Name == Intent.StartHeadphoneTestName)
            {
                WaitForView(view => view.HeadphoneTest.AwaitingHold || view.HeadphoneTest.AwaitingSpeech);
            }
            else if (intent.Name == Intent.IncomingModeName && intent.Arguments["mode"] == "on")
            {
                WaitForView(view => !view.Incoming.Pending);
            }
        }

        return answer;
    }

    /// <summary>
    /// The answer to an intent handed over, waited for on the check's own thread: Directions completes it inline, so a check
    /// that awaits it can go on on Directions' thread and block it.
    /// </summary>
    public static IntentAnswer AnswerTo(Task<IntentAnswer> handed) => handed.WaitAsync(EventWait.Limit).GetAwaiter().GetResult();

    public void WaitForView(Func<DirectionsView, bool> matches) =>
        ObservedChange.Wait(views, () => views.Count > 0 && matches(views[^1]), "Directions did not publish the expected view.");

    public void ChooseEngine(EngineName name)
    {
        Assert.True(Settings.ChooseEngine(name).IsSaved);
        WaitForView(view => view.Engine == name);
    }

    private ScriptedEngine EffectiveEngine => View.Engine == EngineName.Local ? Local : Gemini;

    public void ViewChanged(DirectionsView view)
    {
        lock (views)
        {
            views.Add(view);
            ViewThreads.Add(Environment.CurrentManagedThreadId);
            Monitor.PulseAll(views);
        }

        AfterView?.Invoke(view);
    }

    public void MicrophoneLevelChanged(MicrophoneMeterLevel level) => MicrophoneLevels.Add(level);

    public void OpenMicMeterChanged(OpenMicMeterReading reading) => OpenMicMeterReadings.Add(reading);

    /// <summary>Every open mic timing meter reading, in the order Directions sent them.</summary>
    public List<OpenMicMeterReading> OpenMicMeterReadings { get; } = [];

    public void ConversationEmptied(ConversationSelection selection) => ConversationsEmptied.Add(selection.Cause);

    /// <summary>Each emptying of a held recent conversation Directions announced, in order.</summary>
    public List<ConversationEmptying> ConversationsEmptied { get; } = [];

    public List<MicrophoneMeterLevel> MicrophoneLevels { get; } = [];

    public void EntryChanged(TranscriptEntry entry, bool replayed)
    {
        lock (entries)
        {
            entries.Add(entry);
        }

        if (AcknowledgeEachEntry)
        {
            Directions.HandAcknowledgment(entry.Number, entry.Revision);
        }
    }

    /// <summary>The numbers of the entries Directions withdrew from its transcript, in order.</summary>
    public List<int> Withdrawn { get; } = [];

    public void EntryWithdrawn(int number)
    {
        lock (Withdrawn)
        {
            Withdrawn.Add(number);
        }
    }

    /// <summary>The numbers of each transcript clear Directions published, in order.</summary>
    public List<IReadOnlyList<int>> Cleared { get; } = [];

    public void TranscriptCleared(IReadOnlyList<int> removedNumbers)
    {
        lock (Cleared)
        {
            Cleared.Add(removedNumbers);
        }
    }

    /// <summary>Each recent conversation Directions handed the window, in order.</summary>
    public List<ConversationContext> Contexts { get; } = [];

    public void ConversationContextChanged(ConversationContext context)
    {
        lock (Contexts)
        {
            Contexts.Add(context);
        }
    }

    public List<ReplayState> Replays { get; } = [];

    /// <summary>The replay state Directions last sent, or null before any.</summary>
    public ReplayState? Replay
    {
        get
        {
            lock (Replays)
            {
                return Replays.Count > 0 ? Replays[^1] : null;
            }
        }
    }

    public void ReplayChanged(ReplayState state)
    {
        lock (Replays)
        {
            Replays.Add(state);
        }
    }

    /// <summary>Stops Directions, then deletes the rig's own folder, attempting both whatever fails.</summary>
    public void Dispose() => cleanup.Run();
}
