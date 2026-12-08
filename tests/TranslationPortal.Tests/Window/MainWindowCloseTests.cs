using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The real window closed by the messages Windows sends it, while Outgoing is in pass-through over the app's composition
/// on stand-ins, with the check in the page's place: only the user's own close asks first (G22, State: Window placement).
/// </summary>
public sealed class MainWindowCloseTests
{
    private const int WmClose = 0x0010;
    private const int WmQueryEndSession = 0x0011;
    private const int WmSysCommand = 0x0112;
    private const int ScClose = 0xF060;
    private const string PassThroughTitle = "Pass-through · TranslationPortal";

    [Theory]
    [InlineData(WmSysCommand, ScClose, CloseReason.UserClosing, true)]
    [InlineData(WmQueryEndSession, 0, CloseReason.WindowsShutDown, false)]
    [InlineData(WmClose, 0, CloseReason.TaskManagerClosing, false)]
    public void Only_the_users_close_is_held_to_ask_first(int message, int command, CloseReason reason, bool held)
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            using var call = PassThroughCall.Open(folder);
            (CloseReason Reason, bool Cancel)? closing = null;
            call.Window.FormClosing += (_, e) => closing = (e.CloseReason, e.Cancel);

            SendMessage(call.Window.Handle, message, command, 0);

            Assert.Equal((reason, held), closing);
            Assert.Equal(held ? 1 : 0, call.Questions);
            if (message == WmClose)
            {
                Assert.True(call.Window.IsDisposed);
                Assert.True(File.Exists(folder.File("window.json")));
            }
        });
    }

    [Fact]
    public void Task_managers_close_after_a_cancelled_question_closes_without_asking()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            using var call = PassThroughCall.Open(folder);
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.Equal(1, call.Questions);
            call.Answer("cancel");

            SendMessage(call.Window.Handle, WmClose, 0, 0);

            Assert.True(call.Window.IsDisposed);
            Assert.Equal(1, call.Questions);
        });
    }

    [Fact]
    public void A_close_by_the_app_itself_is_never_held()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            using var call = PassThroughCall.Open(folder);

            call.Window.Close();

            Assert.True(call.Window.IsDisposed);
            Assert.Equal(0, call.Questions);
        });
    }

    [Fact]
    public void The_users_close_asks_and_quit_switches_off_then_closes_and_saves_the_placement()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            using var call = PassThroughCall.Open(folder);

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.False(call.Window.IsDisposed);
            Assert.Equal(1, call.Questions);
            Assert.Equal(PassThroughTitle, call.Window.Text);

            call.Answer("quit");
            call.PumpUntil(() => call.Window.IsDisposed, "The window did not close after Quit.");

            Assert.True(File.Exists(folder.File("window.json")));
            Assert.Equal("TranslationPortal", call.Host.Quit.Title);
        });
    }

    [Fact]
    public void Minimize_instead_minimizes_the_window_and_a_second_start_restores_it_still_in_pass_through()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            using var call = PassThroughCall.Open(folder);
            call.Window.Show();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            call.Answer("minimize");
            Assert.Equal(FormWindowState.Minimized, call.Window.WindowState);
            Assert.False(call.Window.IsDisposed);

            call.Window.BringForward();
            Assert.Equal(FormWindowState.Normal, call.Window.WindowState);
            Assert.Equal(PassThroughTitle, call.Window.Text);
        });
    }

    [Fact]
    public void A_close_from_the_taskbar_while_minimized_restores_the_window_to_show_the_question()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            using var call = PassThroughCall.Open(folder);
            call.Window.Show();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            call.Answer("minimize");
            Assert.Equal(FormWindowState.Minimized, call.Window.WindowState);

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.Equal(FormWindowState.Normal, call.Window.WindowState);
            Assert.False(call.Window.IsDisposed);
            Assert.Equal(2, call.Questions);

            // Minimized again with the question still open: the next close shows that question, never a second one.
            call.Window.WindowState = FormWindowState.Minimized;
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.Equal(FormWindowState.Normal, call.Window.WindowState);
            Assert.False(call.Window.IsDisposed);
            Assert.Equal(2, call.Questions);
        });
    }

    [Fact]
    public void A_close_while_minimized_and_both_directions_off_closes_without_restoring()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            using var call = PassThroughCall.Open(folder);
            call.Window.Show();
            Assert.True(call.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.Off)).GetAwaiter().GetResult().Accepted);
            call.PumpUntil(() => call.Window.Text == "TranslationPortal", "The title did not return to the product name at Off.");
            call.Window.WindowState = FormWindowState.Minimized;
            var restored = false;
            call.Window.Resize += (_, _) => restored |= call.Window.WindowState != FormWindowState.Minimized;

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.True(call.Window.IsDisposed);
            Assert.False(restored);
            Assert.Equal(0, call.Questions);
        });
    }

    [Fact]
    public void The_shown_windows_title_follows_each_later_mode_change()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            using var call = PassThroughCall.Open(folder);
            call.Window.Show();

            Assert.True(call.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.Off)).GetAwaiter().GetResult().Accepted);
            call.PumpUntil(() => call.Window.Text == "TranslationPortal", "The title did not return to the product name at Off.");

            Assert.True(call.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough)).GetAwaiter().GetResult().Accepted);
            call.PumpUntil(() => call.Window.Text == PassThroughTitle, "The title did not name pass-through again.");
        });
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    private static void RunOnSta(Action action)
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

    /// <summary>The window, never shown unless a check shows it, over the composition with Outgoing in pass-through and a page loaded.</summary>
    private sealed class PassThroughCall : IDisposable
    {
        private readonly List<string> sent = [];
        private readonly RunningParts parts;

        private PassThroughCall(ScratchFolder folder)
        {
            var clock = new StandInClock();
            var edge = new StandInAudioEdge(clock);
            edge.AddVirtualCable(StandInAudioEdge.Stereo48k);
            edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, StandInAudioEdge.Stereo48k);
            var settings = SettingsStore.Open(Directory.CreateDirectory(folder.File("settings")).FullName);
            Assert.True(settings.ChooseMicrophone(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
            MainWindow? window = null;
            Host = new WindowHost(action => window!.Post(action), new StandInColourMode(), new StandInFileNaming());
            window = new MainWindow(Host, HeadlessPage.PageFolder, folder.File("WebView2"), setTitleBarDarkMode: null, placementFolder: folder.Path);
            Window = window;
            _ = Window.Handle;
            parts = RunningParts.Start(
                clock, settings, (_, listener) => AudioRouter.Start(edge, listener),
                (startClock, startSettings, receiver) => HotkeysPart.Start(new StandInKeyboardEdge(), startClock, startSettings, receiver),
                [], Host);
            Host.ConnectPage(sent.Add);
            Host.Receive("""{"type":"loaded"}""");
            Assert.True(parts.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough)).GetAwaiter().GetResult().Accepted);
            PumpUntil(() => Window.Text == PassThroughTitle, "The title did not name pass-through.");
        }

        public WindowHost Host { get; }

        public MainWindow Window { get; }

        public DirectionsPart Directions => parts.Directions;

        public int Questions => sent.Count(text => text.Contains($"\"type\":\"{QuitIntents.QuestionType}\"", StringComparison.Ordinal));

        public static PassThroughCall Open(ScratchFolder folder) => new(folder);

        public void Answer(string answer) => Host.Receive(
            $$$"""{"type":"intent","id":900,"name":"{{{QuitIntents.AnswerName}}}","arguments":{"request":"1","answer":"{{{answer}}}"}}""");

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

        public void Dispose()
        {
            parts.Shutdown();
            Window.Dispose();
        }
    }
}
