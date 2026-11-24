using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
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

    private readonly ScratchFolder? ownFolder;
    private readonly List<DirectionsView> views = [];

    /// <param name="folder">The settings folder; a scratch folder of the rig's own when null.</param>
    /// <param name="withCable">Whether VB-CABLE is installed.</param>
    /// <param name="engines">The engines registered; both when null.</param>
    public DirectionsRig(string? folder = null, bool withCable = true, EngineName[]? engines = null)
    {
        if (folder is null)
        {
            ownFolder = new ScratchFolder();
            folder = ownFolder.Path;
        }

        Folder = folder;
        Edge = new StandInAudioEdge(Clock) { AfterCapture = Settle };
        Cable = withCable ? Edge.AddVirtualCable(StandInAudioEdge.Stereo48k) : null;
        Settings = SettingsStore.Open(folder);
        Local = new ScriptedEngine(EngineName.Local);
        Gemini = new ScriptedEngine(EngineName.Gemini);
        IEngine[] all = [Local, Gemini];
        Directions = DirectionsPart.Start(
            Clock,
            Settings,
            listener => AudioRouter.Start(Edge, listener),
            all.Where(engine => engines is null || engines.Contains(engine.Name)),
            this);
        Settle();
    }

    public string Folder { get; }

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

    /// <summary>The thread each view state was sent on.</summary>
    public List<int> ViewThreads { get; } = [];

    /// <summary>Adds the user's microphone to Windows' list, in the virtual microphone's own format so its samples can be found there whole.</summary>
    public StandInEndpoint AddMicrophone(string id = MicrophoneId, string name = MicrophoneName)
    {
        var microphone = Edge.AddMicrophone(id, name, StandInAudioEdge.Stereo48k);
        Settle();
        return microphone;
    }

    public void ChooseMicrophone(string id = MicrophoneId, string name = MicrophoneName)
    {
        Assert.True(Settings.ChooseMicrophone(new DeviceChoice(id, name)).IsSaved);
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
    public StandInEndpoint MakeEverythingPresent()
    {
        var microphone = AddMicrophone();
        ChooseMicrophone();
        SelectNewProfile();
        Local.SetReady(true);
        Settle();
        return microphone;
    }

    public void Settle() => Directions.Drained().GetAwaiter().GetResult();

    /// <summary>Moves time, letting Directions handle each period's blocks before that period's render, as it keeps up in the app.</summary>
    public void Advance(TimeSpan span)
    {
        Edge.Advance(span);
        Settle();
    }

    public void Press(HotkeyAction hotkey)
    {
        Directions.HandKey(hotkey, KeyMotion.Press, Clock.Now);
        Settle();
    }

    public void Release(HotkeyAction hotkey)
    {
        Directions.HandKey(hotkey, KeyMotion.Release, Clock.Now);
        Settle();
    }

    public IntentAnswer Switch(OutgoingMode mode) => Ask(Intent.SwitchOutgoing(mode));

    public IntentAnswer Ask(Intent intent) => Directions.HandIntent(intent).GetAwaiter().GetResult();

    public void ViewChanged(DirectionsView view)
    {
        lock (views)
        {
            views.Add(view);
            ViewThreads.Add(Environment.CurrentManagedThreadId);
        }
    }

    public void Dispose()
    {
        Directions.Dispose();
        ownFolder?.Dispose();
    }
}
