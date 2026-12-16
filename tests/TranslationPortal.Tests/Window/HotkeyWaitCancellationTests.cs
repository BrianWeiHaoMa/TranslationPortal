using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A waiting hotkey assignment stops whenever the window is minimized, hidden or closed to the notification area, or
/// covered by either close question, leaving game keys unassigned and existing hotkeys such as Off acting at once; a
/// visible, unminimized window that merely loses foreground focus still assigns the next combination (G6, G11, G23, S3).
/// </summary>
public sealed class HotkeyWaitCancellationTests
{
    private const int WmActivate = 0x0006;
    private const int WaInactive = 0;
    private const int WmSysCommand = 0x0112;
    private const int ScClose = 0xF060;

    [Theory]
    [InlineData("minimized")]
    [InlineData("hidden-to-tray")]
    [InlineData("quit-question")]
    [InlineData("close-to-tray-question")]
    [InlineData("close-to-tray-immediate")]
    public void Hiding_minimizing_or_opening_a_close_question_ends_a_waiting_hotkey_keeps_W_unassigned_and_lets_Off_silence_pass_through(string trigger)
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.MakeEverythingPresent();
            Assert.True(app.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
            if (trigger is "close-to-tray-question" or "close-to-tray-immediate")
            {
                Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
            }

            if (trigger == "close-to-tray-immediate")
            {
                app.Host.Startup!.Update(choices => choices with { CloseToTrayNoticeShown = true });
            }

            app.PageLoaded();
            Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);
            Assert.Equal("pass-through", app.Mode);

            Assert.True(Assign(app, "pass-through", id: 1));
            Assert.Equal("pass-through", (string?)Latest(app)["waiting"]);
            var beforeTrigger = app.Sent.Count;

            switch (trigger)
            {
                case "minimized":
                    app.WindowThread.Run(() => app.Host.WindowVisibilityChanged(false));
                    break;
                case "hidden-to-tray":
                    app.WindowThread.Run(app.Host.WindowHiddenToTray);
                    break;
                case "quit-question":
                    app.WindowThread.Run(() => Assert.True(app.Host.HoldClose(CloseReason.UserClosing)));
                    break;
                case "close-to-tray-question":
                    app.WindowThread.Run(() => Assert.True(app.Host.HoldCloseToTray()));
                    break;
                case "close-to-tray-immediate":
                    app.WindowThread.Run(() => Assert.False(app.Host.HoldCloseToTray()));
                    break;
            }

            app.Settle();
            Assert.Null(Latest(app)["waiting"]);

            if (trigger is "quit-question" or "close-to-tray-question")
            {
                var after = app.Sent.Skip(beforeTrigger).Select(text => (string?)JsonNode.Parse(text)!["type"]).ToList();
                var expectedQuestion = trigger == "quit-question" ? QuitIntents.QuestionType : CloseToTrayIntents.QuestionType;
                var hotkeysIndex = after.IndexOf(HotkeyMessages.HotkeysType);
                var questionIndex = after.IndexOf(expectedQuestion);
                Assert.True(hotkeysIndex >= 0 && questionIndex > hotkeysIndex,
                    $"Expected cleared hotkeys state before {expectedQuestion}; saw [{string.Join(", ", after)}].");
            }

            // A game key pressed afterwards is not saved as Translate on/off, and Off silences Pass-through immediately.
            Press(app, KeyboardKey.W);
            app.Settle();
            Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), app.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
            Assert.Equal("pass-through", app.Mode);

            app.Tap(KeyboardKey.F7);
            Assert.Equal("off", app.Mode);
        }

        // Neither the cancelled wait nor W altered saved hotkeys across a restart (G23).
        using var restarted = new AppRig(storage: storage);
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), restarted.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F7), restarted.Settings.Current.Hotkeys[HotkeyAction.Off]);
    }

    [Theory]
    [InlineData("minimized")]
    [InlineData("quit-question")]
    [InlineData("close-to-tray-question")]
    public void A_delayed_assign_intent_arriving_after_minimize_or_opening_a_close_question_is_refused_and_never_captures_W(string state)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        if (state == "close-to-tray-question")
        {
            Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
        }

        app.PageLoaded();
        Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);

        switch (state)
        {
            case "minimized":
                app.WindowThread.Run(() => app.Host.WindowVisibilityChanged(false));
                break;
            case "quit-question":
                app.WindowThread.Run(() => Assert.True(app.Host.HoldClose(CloseReason.UserClosing)));
                break;
            case "close-to-tray-question":
                app.WindowThread.Run(() => Assert.True(app.Host.HoldCloseToTray()));
                break;
        }

        app.Settle();
        var delayed = Ask(app, "assign-hotkey", 1, new() { ["hotkey"] = "pass-through" });
        Assert.False((bool)delayed["accepted"]!);
        Assert.Null(Latest(app)["waiting"]);

        Press(app, KeyboardKey.W);
        app.Settle();
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), app.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
    }

    [Fact]
    public void Real_window_minimize_hide_to_tray_and_close_prompts_end_hotkey_wait_while_visible_unfocused_window_still_assigns()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var harness = RealWindowHotkeyHarness.Open(folder, keepRunningOnClose: false);
            harness.Window.Show();
            harness.Pump();

            // 1. Visible, unminimized window loses foreground focus (another program in front): assignment still succeeds (G11).
            harness.StartAssign("cancel", id: 1);
            SendMessage(harness.Window.Handle, WmActivate, WaInactive, 0);
            harness.Pump();
            Assert.Equal(FormWindowState.Normal, harness.Window.WindowState);
            Assert.True(harness.Window.Visible);

            harness.TapKey(KeyboardKey.W);
            harness.PumpUntil(() => harness.Settings.Current.Hotkeys.ContainsKey(HotkeyAction.Cancel),
                "A visible unfocused window did not assign the pressed key.");
            Assert.Equal(HotkeysRig.Key(KeyboardKey.W), harness.Settings.Current.Hotkeys[HotkeyAction.Cancel]);

            // 2. Minimizing the real window ends the wait; W is not assigned and Off silences Pass-through.
            harness.StartAssign("pass-through", id: 2);
            harness.Window.WindowState = FormWindowState.Minimized;
            harness.Pump();
            harness.TapKey(KeyboardKey.A);
            harness.Settle();
            Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), harness.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
            harness.TapKey(KeyboardKey.F7);
            harness.PumpUntil(() => harness.Window.Text == QuitIntents.ProductTitle, "Off did not silence Pass-through after minimize.");

            // Restore and return to Pass-through.
            harness.Window.BringForward();
            Assert.True(harness.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough)).GetAwaiter().GetResult().Accepted);
            harness.PumpUntil(() => harness.Window.Text == WindowCall.PassThroughTitle, "Did not return to Pass-through.");

            // 3. Hiding the real window to the notification area ends the wait; A stays unassigned and Off acts.
            harness.StartAssign("pass-through", id: 3);
            harness.Window.HideToTray();
            harness.Pump();
            harness.TapKey(KeyboardKey.A);
            harness.Settle();
            Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), harness.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
            harness.TapKey(KeyboardKey.F7);
            harness.PumpUntil(() => harness.Window.Text == QuitIntents.ProductTitle, "Off did not silence Pass-through after HideToTray.");

            // Restore and return to Pass-through.
            harness.Window.BringForward();
            Assert.True(harness.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough)).GetAwaiter().GetResult().Accepted);
            harness.PumpUntil(() => harness.Window.Text == WindowCall.PassThroughTitle, "Did not return to Pass-through.");

            // 4. User close opening the quit question ends the wait; A stays unassigned and Off silences Pass-through.
            harness.StartAssign("pass-through", id: 4);
            SendMessage(harness.Window.Handle, WmSysCommand, ScClose, 0);
            harness.Pump();
            harness.TapKey(KeyboardKey.A);
            harness.Settle();
            Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), harness.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
            harness.TapKey(KeyboardKey.F7);
            harness.PumpUntil(() => harness.Window.Text == QuitIntents.ProductTitle, "Off did not silence Pass-through during quit question.");
        });
    }

    [Fact]
    public void Real_window_closing_to_tray_ends_hotkey_wait_both_on_first_notice_and_on_direct_hide()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var harness = RealWindowHotkeyHarness.Open(folder, keepRunningOnClose: true);
            harness.Window.Show();
            harness.Pump();

            // First close opens the close-to-tray notice: hotkey wait ends before notice input.
            harness.StartAssign("pass-through", id: 1);
            SendMessage(harness.Window.Handle, WmSysCommand, ScClose, 0);
            harness.Pump();
            Assert.True(harness.Window.Visible);
            harness.TapKey(KeyboardKey.W);
            harness.Settle();
            Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), harness.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
            harness.TapKey(KeyboardKey.F7);
            harness.PumpUntil(() => harness.Window.Text == QuitIntents.ProductTitle, "Off did not act during close-to-tray notice.");

            // Confirm Hide so the next close hides directly without asking.
            harness.Host.Receive("""{"type":"intent","id":910,"name":"close-to-tray-answer","arguments":{"request":"1","answer":"hide"}}""");
            harness.PumpUntil(() => !harness.Window.Visible, "Window did not hide after confirming close-to-tray.");

            harness.Window.BringForward();
            Assert.True(harness.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough)).GetAwaiter().GetResult().Accepted);
            harness.PumpUntil(() => harness.Window.Text == WindowCall.PassThroughTitle, "Did not return to Pass-through.");

            // Second close hides directly to tray: hotkey wait still ends immediately.
            harness.StartAssign("pass-through", id: 2);
            SendMessage(harness.Window.Handle, WmSysCommand, ScClose, 0);
            harness.PumpUntil(() => !harness.Window.Visible, "Window did not hide on second close-to-tray.");
            harness.TapKey(KeyboardKey.W);
            harness.Settle();
            Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), harness.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
            harness.TapKey(KeyboardKey.F7);
            harness.PumpUntil(() => harness.Window.Text == QuitIntents.ProductTitle, "Off did not act after direct close-to-tray.");
        });
    }

    private sealed class RealWindowHotkeyHarness : IDisposable
    {
        private readonly List<string> sent = [];
        private readonly RunningParts? parts;
        private readonly string browserData;
        private readonly CloseToTraySetting closeToTray;

        private RealWindowHotkeyHarness(ScratchFolder folder, bool keepRunningOnClose)
        {
            Clock = new StandInClock();
            Keyboard = new StandInKeyboardEdge();
            var audio = new StandInAudioEdge(Clock);
            audio.AddVirtualCable(StandInAudioEdge.Stereo48k);
            audio.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, StandInAudioEdge.Stereo48k);
            var settings = SettingsStore.Open(Directory.CreateDirectory(folder.File("settings")).FullName);
            Assert.True(settings.ChooseMicrophone(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
            Assert.True(settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
            Assert.True(settings.SetCloseToTray(keepRunningOnClose).IsSaved);
            Settings = settings;
            closeToTray = new CloseToTraySetting(settings);
            MainWindow? window = null;
            Host = new WindowHost(action => window!.Post(action), new StandInColourMode(), new StandInFileNaming())
            {
                CloseToTray = closeToTray,
                Startup = new StartupFile(settings.Folder),
            };
            browserData = folder.File($"WebView2-{Guid.NewGuid():N}");
            window = new MainWindow(Host, HeadlessPage.PageFolder, browserData, setTitleBarDarkMode: null, placementFolder: folder.Path);
            Window = window;
            WebView2Teardown.SettleOnClosing(window);
            try
            {
                _ = Window.Handle;
                parts = RunningParts.Start(
                    Clock, settings, (_, listener) => AudioRouter.Start(audio, listener),
                    (startClock, startSettings, receiver) => HotkeysPart.Start(Keyboard, startClock, startSettings, receiver),
                    [], Host);
                Host.ConnectPage(sent.Add);
                Host.Receive("""{"type":"loaded"}""");
                Assert.True(parts.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough)).GetAwaiter().GetResult().Accepted);
                PumpUntil(() => Window.Text == WindowCall.PassThroughTitle, "Window did not enter Pass-through.");
            }
            catch (Exception failure)
            {
                Cleanup.After(() => ExceptionDispatchInfo.Throw(failure), Dispose);
                throw;
            }
        }

        public StandInClock Clock { get; }
        public StandInKeyboardEdge Keyboard { get; }
        public WindowHost Host { get; }
        public SettingsStore Settings { get; }
        public MainWindow Window { get; }
        public DirectionsPart Directions => parts!.Directions;

        public static RealWindowHotkeyHarness Open(ScratchFolder folder, bool keepRunningOnClose) => new(folder, keepRunningOnClose);

        public void StartAssign(string hotkey, long id)
        {
            Host.Receive($$$"""{"type":"intent","id":{{{id}}},"name":"assign-hotkey","arguments":{"hotkey":"{{{hotkey}}}"}}""");
            Pump();
        }

        public void TapKey(KeyboardKey key)
        {
            Clock.Advance(TimeSpan.FromMilliseconds(10));
            Keyboard.Down(key);
            Clock.Advance(TimeSpan.FromMilliseconds(10));
            Keyboard.Up(key);
        }

        public void Pump()
        {
            Application.DoEvents();
            Settle();
        }

        public void Settle()
        {
            var drained = Directions.Drained();
            PumpUntil(() => drained.IsCompleted, "Directions did not drain.");
            Application.DoEvents();
        }

        public void PumpUntil(Func<bool> done, string failure)
        {
            var deadline = Environment.TickCount64 + 15_000;
            while (!done())
            {
                Assert.True(Environment.TickCount64 < deadline, failure);
                Application.DoEvents();
                Thread.Sleep(5);
            }
        }

        public void Dispose() => Cleanup.All(
            () => parts?.Shutdown(),
            () => WebView2Teardown.BeforeDispose(Window),
            Window.Dispose,
            closeToTray.Dispose,
            () => WebView2Teardown.AfterDispose(Window, browserData));
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
}
