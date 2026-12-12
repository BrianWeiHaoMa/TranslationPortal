using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Start;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The real window, never shown unless a check shows it, over the composition on stand-ins with Outgoing in pass-through
/// and a page loaded, the page's place held by the check; no engine is registered.
/// </summary>
internal sealed class WindowCall : IDisposable
{
    public const string PassThroughTitle = "Pass-through · TranslationPortal";

    private readonly List<string> sent = [];
    private readonly RunningParts parts;
    private readonly string browserData;
    private readonly CloseToTraySetting closeToTray;

    private WindowCall(ScratchFolder folder, bool keepRunningOnClose, bool loadPage)
    {
        Clock = new StandInClock();
        Edge = new StandInAudioEdge(Clock);
        Edge.AddVirtualCable(StandInAudioEdge.Stereo48k);
        Microphone = Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, StandInAudioEdge.Stereo48k);
        var settings = SettingsStore.Open(Directory.CreateDirectory(folder.File("settings")).FullName);
        Assert.True(settings.ChooseMicrophone(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
        Assert.True(settings.SetCloseToTray(keepRunningOnClose).IsSaved);
        Settings = settings;
        closeToTray = new CloseToTraySetting(settings);
        MainWindow? window = null;
        // As the executable composes it: the saved close-to-tray choice and this run's startup file beside settings.json.
        Host = new WindowHost(action => window!.Post(action), new StandInColourMode(), new StandInFileNaming())
        {
            CloseToTray = closeToTray,
            Startup = new StartupFile(settings.Folder),
        };
        browserData = folder.File($"WebView2-{Guid.NewGuid():N}");
        window = new MainWindow(Host, HeadlessPage.PageFolder, browserData, setTitleBarDarkMode: null, placementFolder: folder.Path);
        Window = window;
        _ = Window.Handle;
        parts = RunningParts.Start(
            Clock, settings, (_, listener) => AudioRouter.Start(Edge, listener),
            (startClock, startSettings, receiver) => HotkeysPart.Start(new StandInKeyboardEdge(), startClock, startSettings, receiver),
            [], Host);
        if (loadPage)
        {
            Host.ConnectPage(sent.Add);
            Host.Receive("""{"type":"loaded"}""");
        }

        Assert.True(parts.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough)).GetAwaiter().GetResult().Accepted);
        PumpUntil(() => Window.Text == PassThroughTitle, "The title did not name pass-through.");
    }

    public StandInClock Clock { get; }

    public StandInAudioEdge Edge { get; }

    public StandInEndpoint Microphone { get; }

    public WindowHost Host { get; }

    public SettingsStore Settings { get; }

    /// <summary>Every message the host sent the page's place, in order.</summary>
    public IReadOnlyList<string> Sent => sent;

    public MainWindow Window { get; }

    public DirectionsPart Directions => parts.Directions;

    public int Questions => sent.Count(text => text.Contains($"\"type\":\"{QuitIntents.QuestionType}\"", StringComparison.Ordinal));

    public int CloseToTrayQuestions => sent.Count(text =>
        text.Contains($"\"type\":\"{CloseToTrayIntents.QuestionType}\"", StringComparison.Ordinal)
        && !text.Contains($"\"{CloseToTrayIntents.DismissedField}\":true", StringComparison.Ordinal));

    /// <param name="keepRunningOnClose">Keep running when I close the window, saved before the window is made.</param>
    /// <param name="loadPage">Whether a page has connected and loaded before the test acts.</param>
    public static WindowCall Open(ScratchFolder folder, bool keepRunningOnClose = false, bool loadPage = true) =>
        new(folder, keepRunningOnClose, loadPage);

    /// <summary>Runs <paramref name="action"/> on a thread of its own in a single-threaded apartment, as the window's thread is.</summary>
    public static void RunOnSta(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                failure = ExceptionDispatchInfo.Capture(e);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    public void ConnectAndLoadPage()
    {
        Host.ConnectPage(sent.Add);
        Host.Receive("""{"type":"loaded"}""");
    }

    public void Answer(string answer) => Host.Receive(
        $$$"""{"type":"intent","id":900,"name":"{{{QuitIntents.AnswerName}}}","arguments":{"request":"1","answer":"{{{answer}}}"}}""");

    public void AnswerCloseToTray(string answer, long request = 1, long id = 910) => Host.Receive(
        $$$"""{"type":"intent","id":{{{id}}},"name":"{{{CloseToTrayIntents.AnswerName}}}","arguments":{"request":"{{{request}}}","answer":"{{{answer}}}"}}""");

    /// <summary>Runs the window's queue until <paramref name="done"/>, as its message loop would.</summary>
    public void PumpUntil(Func<bool> done, string failure)
    {
        var started = Stopwatch.GetTimestamp();
        while (!done())
        {
            Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(20), failure);
            Application.DoEvents();
        }
    }

    /// <summary>Runs the window's queue until Directions has handled everything handed to it before the call.</summary>
    public void Settle()
    {
        var drained = Directions.Drained();
        PumpUntil(() => drained.IsCompleted, "Directions did not drain.");
        Application.DoEvents();
    }

    public void Dispose()
    {
        parts.Shutdown();
        Window.Dispose();
        closeToTray.Dispose();
        // Wait for any in-flight ShowPage() startup to settle before removing its data folder so WebView2 cannot
        // recreate lockfile during ScratchFolder.Dispose.
        PumpUntil(() => Window.PageStarted.IsCompleted, "The page's startup did not settle after disposal.");
        // A shown window starts the control, whose browser processes outlive it for a moment and hold its data folder.
        Assert.True(SpinWait.SpinUntil(BrowserDataDeleted, EventWait.Limit), $"{browserData} stayed in use after the window closed.");
    }

    private bool BrowserDataDeleted()
    {
        try
        {
            if (Directory.Exists(browserData))
            {
                Directory.Delete(browserData, recursive: true);
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
