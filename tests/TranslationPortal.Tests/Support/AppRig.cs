using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Start;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The app's own composition (<see cref="RunningParts"/>) on R8's stand-ins: Settings on a scratch folder, Audio on
/// <see cref="StandInAudioEdge"/>, Hotkeys on <see cref="StandInKeyboardEdge"/>, the stand-in clock, the scripted
/// engine as <c>local</c> and <c>gemini</c>, and the window's host on a stand-in window thread, with the check in the
/// page's place: it reads the message text the host sends and sends the page's messages as text.
/// </summary>
public sealed class AppRig : IDisposable
{
    public const string MicrophoneId = "mic-1";
    public const string MicrophoneName = "Headset Microphone";

    private readonly CleanupSteps cleanup = new();
    private readonly ScratchFolder folder = null!;
    private readonly ScratchFolder aboutFolder = null!;
    private readonly bool realLocal;
    private readonly List<string> sent = [];
    private bool connected;

    /// <param name="withCable">Whether VB-CABLE is installed.</param>
    /// <param name="pageConnected">Whether a page listens from the start; otherwise the host's messages are lost until <see cref="ConnectPage"/>.</param>
    /// <param name="beforeStart">Run on the window's thread after the page is connected and before the parts start.</param>
    /// <param name="startHotkeys">Hotkeys' start; by default on <see cref="Keyboard"/>.</param>
    /// <param name="gemini">The Gemini stand-in, optionally with controllable key changes.</param>
    /// <param name="storage">A scratch folder owned by the test, for restarting over the same files.</param>
    /// <param name="openProductionKeys">Starts the executable's real registration of both engines with this key owner.</param>
    /// <param name="withLocal">Registers a scripted local engine for checks that use it.</param>
    /// <param name="openLocalModels">
    /// Starts the executable's real registration of both engines with this store of the models, the real engine host
    /// built beside the checks, and a key owner whose sending fails unless <paramref name="openProductionKeys"/> is given.
    /// </param>
    /// <param name="scriptedCloud">With <paramref name="openLocalModels"/>, the scripted <see cref="Gemini"/> is the cloud engine beside the real local one.</param>
    /// <param name="local">The local engine's stand-in, for one offering voices by the catalogue's names.</param>
    /// <param name="graphics">With the real local engine, this PC's graphics as read before a download; by default a probe that fails.</param>
    /// <param name="startHidden">Whether the app started hidden at Windows sign-in (<see cref="WindowsStartup.TrayArgument"/>).</param>
    public AppRig(
        bool withCable = true, bool pageConnected = true, Action<AppRig>? beforeStart = null, HotkeysStart? startHotkeys = null,
        ScriptedEngine? gemini = null, ScratchFolder? storage = null, Func<string, CloudKeys>? openProductionKeys = null,
        bool withLocal = true, Func<string, LocalModels>? openLocalModels = null, bool scriptedCloud = false, ScriptedEngine? local = null,
        ScratchRunKey? runKey = null, StandInGraphics? graphics = null, bool startHidden = false)
    {
        try
        {
            folder = storage ?? cleanup.Own(new ScratchFolder());
            aboutFolder = cleanup.Own(new ScratchFolder());
            WindowThread = cleanup.Own(new StandInWindowThread());
            realLocal = openLocalModels is not null || openProductionKeys is not null;
            Edge = new StandInAudioEdge(Clock) { AfterCapture = SettleDirections };
            Cable = withCable ? Edge.AddVirtualCable(StandInAudioEdge.Stereo48k) : null;
            Settings = SettingsStore.Open(folder.Path);
            Local = local ?? new ScriptedEngine(EngineName.Local);
            Gemini = gemini ?? new ScriptedEngine(EngineName.Gemini);
            // About's targets here are never there: an app folder without README.txt or the notices, and a data folder that
            // cannot be made because a file holds its name, so no check starts Notepad or File Explorer (R8).
            Directory.CreateDirectory(AboutAppFolder);
            File.WriteAllText(AboutDataFolder, "");
            var textSize = cleanup.Own(new WindowTextSize(Settings));
            var closeToTray = cleanup.Own(new CloseToTraySetting(Settings));
            Host = new WindowHost(WindowThread.Post, ColourMode, FileNaming)
            {
                About = new AboutIntents(AboutAppFolder, AboutDataFolder),
                TextSize = textSize,
                CloseToTray = closeToTray,
                Startup = new StartupFile(folder.Path),
                WindowsStartup = runKey is null ? null : new WindowsStartup(runKey.Path, runKey.Executable),
            };
            Steps = new ScriptedSteps(Local, Gemini, Settle);
            if (pageConnected)
            {
                ConnectPage();
            }

            if (beforeStart is not null)
            {
                WindowThread.Run(() => beforeStart(this));
            }

            AudioStart audio = (_, listener) => AudioRouter.Start(Edge, listener);
            HotkeysStart hotkeys = startHotkeys ?? ((clock, settings, receiver) => HotkeysPart.Start(Keyboard, clock, settings, receiver));
            Parts = openProductionKeys is null && openLocalModels is null
                ? RunningParts.Start(Clock, Settings, audio, hotkeys, withLocal ? [Local, Gemini] : [Gemini], Host, startHidden)
                : scriptedCloud && openLocalModels is not null
                    ? RunningParts.StartWithEngines(Clock, Settings, audio, hotkeys, openLocalModels(folder.Path), RealLocalEngine.HostPath, [Gemini], Host,
                        graphics ?? new StandInGraphics(null), startHidden)
                    : RunningParts.StartWithEngines(
                        Clock, Settings, audio, hotkeys, (openLocalModels ?? LocalModels.Open)(folder.Path), RealLocalEngine.HostPath,
                        EngineRegistry.OpenProviders(provider => openProductionKeys is not null && provider == GeminiProvider.Keys
                            ? openProductionKeys(folder.Path)
                            : CloudKeys.Open(folder.Path, provider, SendsNothing)),
                        Host, graphics ?? new StandInGraphics(null), startHidden);
            cleanup.Add(Parts.Shutdown);
            Settle();
        }
        catch (Exception e)
        {
            cleanup.RollBack(e);
        }
    }

    public StandInClock Clock { get; } = new();

    private static Task<HttpResponseMessage> SendsNothing(HttpRequestMessage request, CancellationToken cancel) =>
        throw new InvalidOperationException("The checks send nothing to a provider.");

    public StandInAudioEdge Edge { get; }

    /// <summary>VB-CABLE's playback endpoint: what reaches it is what the call hears.</summary>
    public StandInEndpoint? Cable { get; }

    public StandInKeyboardEdge Keyboard { get; } = new();

    public SettingsStore Settings { get; }

    public ScriptedEngine Local { get; }

    public ScriptedEngine Gemini { get; }

    public StandInWindowThread WindowThread { get; } = null!;

    /// <summary>Windows' app colour mode, light until a check says otherwise.</summary>
    public StandInColourMode ColourMode { get; } = new();

    /// <summary>The user naming a file at the window's edge; a cancel until a check names a path.</summary>
    public StandInFileNaming FileNaming { get; } = new();

    public WindowHost Host { get; }

    /// <summary>The About card's app folder, holding neither file it opens.</summary>
    public string AboutAppFolder => aboutFolder.File("app");

    /// <summary>The About card's data folder, which cannot be made: a file holds its name.</summary>
    public string AboutDataFolder => aboutFolder.File("data");

    /// <summary>The scripted engines' steps, as the check ends or fails them.</summary>
    public ScriptedSteps Steps { get; }

    /// <summary>
    /// While true, the check, in the page's place, acknowledges each entry revision as the host sends it, as the page
    /// does once it shows it; while false, it acknowledges with <see cref="Acknowledge"/>.
    /// </summary>
    public bool AcknowledgeEachEntry { get; set; }

    /// <summary>How many times the host asked for the page to be loaded again.</summary>
    public int LoadsAsked { get; private set; }

    public RunningParts Parts { get; }

    public DirectionsPart Directions => Parts.Directions;

    /// <summary>Every message the host sent the page, as text, in order.</summary>
    public IReadOnlyList<string> Sent
    {
        get
        {
            lock (sent)
            {
                return [.. sent];
            }
        }
    }

    /// <summary>The number of each entry the host told the page left the transcript, in order.</summary>
    public List<int> WithdrawnSent => Messages(TranscriptWithdrawalMessages.WithdrawnType).Select(message => (int)message["number"]!).ToList();

    /// <summary>Every view message sent, parsed.</summary>
    public List<JsonObject> ViewsSent => Messages(WindowMessages.ViewType);

    /// <summary>The latest view message sent.</summary>
    public JsonObject View => ViewsSent[^1];

    public List<JsonObject> MicrophoneLevelsSent => Messages(WindowMessages.MicrophoneLevelType);

    /// <summary>The outgoing mode the latest view message names.</summary>
    public string Mode => (string)View["outgoing"]!["mode"]!;

    /// <summary>Every entry message sent, parsed, in order.</summary>
    public List<JsonObject> EntriesSent => Messages(WindowMessages.EntryType);

    /// <summary>The latest entry message sent for entry <paramref name="number"/>.</summary>
    public JsonObject Entry(int number) => EntriesSent.Last(entry => (int)entry["number"]! == number);

    /// <summary>The page acknowledges revision <paramref name="revision"/> of entry <paramref name="number"/>, by default its latest sent.</summary>
    public void Acknowledge(int number, int? revision = null) =>
        PageSays($$"""{"type":"acknowledged","number":{{number}},"revision":{{revision ?? (int)Entry(number)["revision"]!}}}""");

    /// <summary>
    /// The page's process fails, as the window tells the host: the host asks for the page again (counted in
    /// <see cref="LoadsAsked"/>); the page is back once the check says it has loaded.
    /// </summary>
    public void PageFails()
    {
        WindowThread.Run(() => Host.PageFailed(() => LoadsAsked++));
        Settle();
    }

    /// <summary>Moves time, letting Directions handle each period's blocks before that period's render, as it keeps up in the app.</summary>
    public void Advance(TimeSpan span)
    {
        Edge.Advance(span);
        Settle();
    }

    /// <summary>The push-to-talk key (F8) held at the keyboard edge for 0.3 s, then 50 ms more.</summary>
    public void Hold()
    {
        Keyboard.Down(KeyboardKey.F8);
        Settle();
        Advance(TimeSpan.FromMilliseconds(300));
        Keyboard.Up(KeyboardKey.F8);
        Settle();
        Advance(TimeSpan.FromMilliseconds(50));
    }

    /// <summary>One channel of every frame handed to the virtual microphone that is not silent: with the microphone silent, the clips'.</summary>
    public List<float> ClipFrames() => Signals.Channel(Cable!.HandedToEveryStream, 2, 0).Where(sample => sample != 0).ToList();

    /// <summary>A page starts listening: the host's messages reach the check from now on.</summary>
    public void ConnectPage()
    {
        if (!connected)
        {
            connected = true;
            WindowThread.Run(() => Host.ConnectPage(Record));
        }
    }

    /// <summary>No page listens any more, as when the window closes; <see cref="ConnectPage"/> connects one again.</summary>
    public void DisconnectPage()
    {
        WindowThread.Run(Host.DisconnectPage);
        connected = false;
        Settle();
    }

    /// <summary>The page sends <paramref name="json"/>, as the control hands it to the host on the window's thread.</summary>
    public void PageSays(string json)
    {
        var automatic = CanWaitForAutomaticPreparation();
        WindowThread.Run(() => Host.Receive(json));
        Settle();

        // An intent's answer comes once Directions has handled it, by way of the task it completes: wait for it.
        if (WindowMessages.Read(json) is not PageIntent intent)
        {
            return;
        }

        JsonObject? answer = null;
        ObservedChange.Wait(sent, () =>
        {
            answer = Messages(WindowMessages.AnswerType).LastOrDefault(message => (long)message["id"]! == intent.Id);
            return answer is not null;
        }, $"Intent {intent.Id} was not answered.");
        if (automatic && (bool)answer!["accepted"]!)
        {
            if (intent.Intent is { Name: Intent.OutgoingModeName } mode && mode.Arguments.GetValueOrDefault("mode") == "translating")
            {
                WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
            }
            else if (intent.Intent is { Name: Intent.IncomingModeName } incomingMode && incomingMode.Arguments.GetValueOrDefault("mode") == "on")
            {
                WaitForView(view => !(bool)view["incoming"]!["pending"]! && ((bool)view["incoming"]!["on"]! || view["incoming"]!["setback"] is not null));
            }
            else if (intent.Intent is { Name: Intent.StartHeadphoneTestName })
            {
                WaitForView(view => (bool)view["headphoneTest"]!["awaitingHold"]! || (bool)view["headphoneTest"]!["awaitingSpeech"]!);
            }
        }
    }

    public void PageLoaded() => PageSays("""{"type":"loaded"}""");

    public void PageChoosesEngine(EngineName engine, long id) =>
        PageSays($$$"""{"type":"intent","id":{{{id}}},"name":"choose-engine","arguments":{"engine":"{{{engine.Name()}}}"}}""");

    public static string EnterGeminiKey(long id, string candidate) => new JsonObject
    {
        ["type"] = WindowMessages.IntentType,
        ["id"] = id,
        ["name"] = CloudKeyIntents.EnterName,
        ["arguments"] = new JsonObject { ["engine"] = "gemini", ["key"] = candidate },
    }.ToJsonString();

    public void PageShowsMicrophoneChooser(int? visit) => PageSays(new JsonObject
    {
        ["type"] = WindowMessages.MicrophoneChooserType,
        ["visit"] = visit,
    }.ToJsonString());

    public JsonObject PageAsks(long id, string name, JsonObject? arguments = null)
    {
        var at = Sent.Count;
        PageSays(new JsonObject
        {
            ["type"] = WindowMessages.IntentType,
            ["id"] = id,
            ["name"] = name,
            ["arguments"] = arguments ?? new JsonObject(),
        }.ToJsonString());
        Settle();
        return Sent.Skip(at).Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);
    }

    /// <summary>The page asks to switch the outgoing mode, as intent <paramref name="id"/>; returns the answer message sent.</summary>
    public JsonObject PageAsks(string mode, long id = 1)
    {
        PageSays($$$"""{"type":"intent","id":{{{id}}},"name":"outgoing-mode","arguments":{"mode":"{{{mode}}}"}}""");
        return Messages(WindowMessages.AnswerType).Single(answer => (long)answer["id"]! == id);
    }

    /// <summary>The page asks to switch the incoming direction on or off, as intent <paramref name="id"/>; returns the answer message sent.</summary>
    public JsonObject PageAsksIncoming(string mode, long id = 1)
    {
        PageSays($$$"""{"type":"intent","id":{{{id}}},"name":"incoming-mode","arguments":{"mode":"{{{mode}}}"}}""");
        return Messages(WindowMessages.AnswerType).Single(answer => (long)answer["id"]! == id);
    }

    /// <summary>The key's make and break at the keyboard edge, each with an instant of its own.</summary>
    public void Tap(KeyboardKey key)
    {
        Settle();
        var waitForTranslating = CanWaitForAutomaticPreparation()
            && Settings.Current.Hotkeys.GetValueOrDefault(HotkeyAction.PassThrough) == HotkeysRig.Key(key)
            && Mode != "translating"
            && ((JsonArray)View["outgoing"]!["translatingLacks"]!).Count == 0;
        var waitForIncoming = CanWaitForAutomaticPreparation()
            && Settings.Current.Hotkeys.GetValueOrDefault(HotkeyAction.Incoming) == HotkeysRig.Key(key)
            && !(bool)View["incoming"]!["on"]!
            && ((JsonArray)View["incoming"]!["lacks"]!).Count == 0;
        Clock.Advance(TimeSpan.FromMilliseconds(10));
        Keyboard.Down(key);
        Clock.Advance(TimeSpan.FromMilliseconds(10));
        Keyboard.Up(key);
        Settle();
        if (waitForTranslating)
        {
            WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
        }

        if (waitForIncoming)
        {
            WaitForView(view => !(bool)view["incoming"]!["pending"]! && ((bool)view["incoming"]!["on"]! || view["incoming"]!["setback"] is not null));
        }
    }

    public void WaitForView(Func<JsonObject, bool> matches) =>
        ObservedChange.Wait(sent, () => ViewsSent.LastOrDefault() is { } view && matches(view), "The page did not receive the expected view.");

    // The real local engine's preparation starts a host and loads its model: its checks wait for it themselves.
    private bool CanWaitForAutomaticPreparation() =>
        ViewsSent.LastOrDefault() is { } view
        && ((string?)view["engine"]!["name"] == "local" ? !realLocal && Local.PreparesAutomatically : Gemini.PreparesAutomatically);

    /// <summary>
    /// A microphone added and chosen, by default in the virtual microphone's own format, a profile selected, the local
    /// engine selected and ready: translating needs nothing more.
    /// </summary>
    public StandInEndpoint MakeEverythingPresent(AudioFormat? microphoneFormat = null)
    {
        var microphone = Edge.AddMicrophone(MicrophoneId, MicrophoneName, microphoneFormat ?? StandInAudioEdge.Stereo48k);
        Assert.True(Settings.ChooseMicrophone(new DeviceChoice(MicrophoneId, MicrophoneName)).IsSaved);
        var created = Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "We are playing Apex Legends.");
        Assert.True(Settings.SelectProfile(created.ProfileId!).IsSaved);
        Local.SetReady(true);
        Settle();
        return microphone;
    }

    public StandInEndpoint MakeHeadphonesPresent()
    {
        var headphones = Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        Settle();
        Assert.True(headphones.Stream!.IsRunning);
        return headphones;
    }

    public IDisposable DenyCreatingSettingsFiles() => folder.DenyCreatingFiles();

    /// <summary>Waits until Directions has handled everything handed to it, and the window's thread has sent what that queued.</summary>
    public void Settle()
    {
        SettleDirections();
        WindowThread.Drain();
    }

    /// <summary>Shuts the parts down, then releases the rest last acquired first, attempting each whatever fails.</summary>
    public void Dispose() => cleanup.Run();

    private void SettleDirections() => Parts?.Directions.Drained().GetAwaiter().GetResult();

    private List<JsonObject> Messages(string type) =>
        Sent.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string)message["type"]! == type).ToList();

    // On the window's thread, as the page receives each message.
    private void Record(string text)
    {
        lock (sent)
        {
            sent.Add(text);
            Monitor.PulseAll(sent);
        }

        if (AcknowledgeEachEntry && JsonNode.Parse(text) is JsonObject { } message && (string)message["type"]! == WindowMessages.EntryType)
        {
            Host.Receive($$"""{"type":"acknowledged","number":{{message["number"]}},"revision":{{message["revision"]}}}""");
        }
    }
}
