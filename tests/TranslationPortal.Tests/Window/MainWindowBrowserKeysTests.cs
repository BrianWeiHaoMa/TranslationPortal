using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Real WebView2 control and native shortcut/menu checks: developer tools are disabled, browser accelerator keys remain
/// enabled for Ctrl+F, refresh/print/DevTools keys (including assigned F5 with the window focused) do nothing of the
/// browser's and preserve an open profile draft, Reload/Print/Inspect context-menu items are removed while copy/paste
/// stays, an ordinary reload withdraws a held quit without closing, and recreated controls preserve the same rules
/// (F3, G11, G16, G18, S9).
/// </summary>
public sealed class MainWindowBrowserKeysTests
{
    private static readonly KeyboardKey KeyF5 = new(0x3F, false, 0x74);

    [Theory]
    [InlineData(Keys.F5, true)]
    [InlineData(Keys.F5 | Keys.Control, true)]
    [InlineData(Keys.F5 | Keys.Shift, true)]
    [InlineData(Keys.F5 | Keys.Control | Keys.Shift, true)]
    [InlineData(Keys.BrowserRefresh, true)]
    [InlineData(Keys.R | Keys.Control, true)]
    [InlineData(Keys.R | Keys.Control | Keys.Shift, true)]
    [InlineData(Keys.P | Keys.Control, true)]
    [InlineData(Keys.P | Keys.Control | Keys.Shift, true)]
    [InlineData(Keys.F12, true)]
    [InlineData(Keys.I | Keys.Control | Keys.Shift, true)]
    [InlineData(Keys.F | Keys.Control, false)]
    [InlineData(Keys.C | Keys.Control, false)]
    [InlineData(Keys.V | Keys.Control, false)]
    [InlineData(Keys.X | Keys.Control, false)]
    [InlineData(Keys.A | Keys.Control, false)]
    [InlineData(Keys.Z | Keys.Control, false)]
    [InlineData(Keys.F4 | Keys.Alt, false)]
    [InlineData(Keys.R | Keys.Control | Keys.Alt, false)]
    [InlineData(Keys.P | Keys.Control | Keys.Alt, false)]
    [InlineData(Keys.R, false)]
    [InlineData(Keys.P, false)]
    [InlineData(Keys.I, false)]
    [InlineData(Keys.I | Keys.Control, false)]
    public void Browser_key_filter_blocks_refresh_print_and_devtools_while_keeping_find_editing_and_system_keys(Keys keyData, bool suppressed) =>
        Assert.Equal(suppressed, MainWindow.IsSuppressedBrowserKey(keyData));

    [DesktopFact]
    public void Real_WebView2_disables_devtools_keeps_accelerator_keys_for_find_filters_context_menu_and_suppresses_refresh_print_keys_even_when_F5_is_a_hotkey()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var rig = LiveWebViewHarness.Open(folder);
            var control = Assert.Single(rig.Window.Controls.OfType<WebView2>());
            var core = control.CoreWebView2;
            Assert.NotNull(core);

            AssertControlSettings(core);
            AssertContextMenusFiltered(core);
            AssertKeysAndDraftSurvive(rig, control, core);
            AssertReloadWithdrawsOpenQuitQuestion(rig, core);
            AssertRecreatedControlPreservesPolicy(rig, control);
        });
    }

    private static void AssertControlSettings(CoreWebView2 core)
    {
        Assert.False(core.Settings.AreDevToolsEnabled);
        Assert.True(core.Settings.AreBrowserAcceleratorKeysEnabled);
        Assert.False(core.Settings.IsZoomControlEnabled);
    }

    private static void AssertContextMenusFiltered(CoreWebView2 core)
    {
        List<(string Name, string Label)>? menuItems = null;
        core.ContextMenuRequested += (_, args) =>
        {
            menuItems = CollectItems(args.MenuItems);
            args.Handled = true;
        };

        // Open the profile editor and type a draft into #profile-name so both page and input context menus can be tested.
        Assert.Equal("true", RunJs(core, """
            (() => {
              document.getElementById('nav-profiles').click();
              document.getElementById('edit-profile-0').click();
              const input = document.getElementById('profile-name');
              input.value = 'Draft Kept Across Keys';
              input.dispatchEvent(new Event('input', { bubbles: true }));
              input.focus();
              input.select();
              return true;
            })()
            """));

        RightClick(core, 20, 20);
        PumpUntil(() => menuItems is not null, "Page ContextMenuRequested did not fire on right-click.");
        AssertNoBrowserMenuActions(menuItems!);

        menuItems = null;
        var inputBox = RunJs(core, """
            (() => {
              const r = document.getElementById('profile-name').getBoundingClientRect();
              return Math.round(r.left + r.width / 2) + ',' + Math.round(r.top + r.height / 2);
            })()
            """).Trim('"').Split(',');
        RightClick(core, int.Parse(inputBox[0]), int.Parse(inputBox[1]));
        PumpUntil(() => menuItems is not null, "Input ContextMenuRequested did not fire on right-click.");
        AssertNoBrowserMenuActions(menuItems!);
        Assert.Contains(menuItems!, item => item.Name == "copy");
        Assert.Contains(menuItems!, item => item.Name == "paste");
    }

    private static void AssertKeysAndDraftSurvive(LiveWebViewHarness rig, WebView2 control, CoreWebView2 core)
    {
        var navigationCount = 0;
        core.NavigationStarting += (_, _) => navigationCount++;

        Assert.Equal("true", RunJs(core, "document.getElementById('profile-name').focus() || true"));
        SendKey(core, "F5", VkF5);
        rig.Clock.Advance(TimeSpan.FromMilliseconds(10));
        rig.Keyboard.Down(KeyF5);
        rig.Clock.Advance(TimeSpan.FromMilliseconds(10));
        rig.Keyboard.Up(KeyF5);
        PumpUntil(() => rig.Window.Text == QuitIntents.ProductTitle, "Assigned F5 hotkey did not switch Pass-through to Off.");

        SendKey(core, "F5", VkF5, ctrl: true);
        SendKey(core, "r", VkR, ctrl: true);
        SendKey(core, "R", VkR, ctrl: true, shift: true);
        SendKey(core, "p", VkP, ctrl: true);
        SendKey(core, "F12", VkF12);
        SendKey(core, "I", VkI, ctrl: true, shift: true);
        SendKey(core, "f", VkF, ctrl: true);
        SendKey(core, "Escape", VkEscape);

        // Settle deterministically through two painted frames rather than a fixed wall-clock sleep.
        CallCdp(core, "Runtime.evaluate", new { expression = "new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(() => done(true))))", awaitPromise = true });
        Assert.Equal(0, navigationCount);
        Assert.Equal("\"Draft Kept Across Keys\"", RunJs(core, "document.getElementById('profile-name').value"));
        Assert.Equal("false", RunJs(core, "document.getElementById('profile-editor').hidden"));

        // Verify MainWindow's native KeyDown handler is wired on the control for refresh/print while leaving Ctrl+F unhandled.
        Assert.True(DispatchNativeKeyDown(control, Keys.F5));
        Assert.True(DispatchNativeKeyDown(control, Keys.R | Keys.Control));
        Assert.True(DispatchNativeKeyDown(control, Keys.P | Keys.Control));
        Assert.False(DispatchNativeKeyDown(control, Keys.F | Keys.Control));
    }

    private static void AssertReloadWithdrawsOpenQuitQuestion(LiveWebViewHarness rig, CoreWebView2 core)
    {
        Assert.True(rig.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.PassThrough)).GetAwaiter().GetResult().Accepted);
        PumpUntil(() => rig.Window.Text == WindowCall.PassThroughTitle, "Did not return to Pass-through.");
        Assert.True(rig.Host.HoldClose(CloseReason.UserClosing));
        PumpUntil(() => RunJs(core, "!document.getElementById('quit-scrim').hidden") == "true", "Quit question did not open.");

        core.Reload();
        PumpUntil(() => RunJs(core, "document.getElementById('waiting')?.hidden === true && document.getElementById('quit-scrim')?.hidden === true") == "true",
            "Reloaded page did not reach ready state without the quit prompt.");
        Assert.False(rig.Window.IsDisposed);
        Assert.Equal(WindowCall.PassThroughTitle, rig.Window.Text);
        // A later close asks again because the ordinary reload withdrew the previous request without quitting.
        Assert.True(rig.Host.HoldClose(CloseReason.UserClosing));
        PumpUntil(() => RunJs(core, "!document.getElementById('quit-scrim').hidden") == "true", "Later close did not ask again after reload.");
        Assert.Equal("true", RunJs(core, "(document.getElementById('quit-scrim').dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true })), true)"));
    }

    private static void AssertRecreatedControlPreservesPolicy(LiveWebViewHarness rig, WebView2 previous)
    {
        rig.Window.HandleBrowserProcessExited();
        var recreated = Assert.Single(rig.Window.Controls.OfType<WebView2>());
        Assert.NotSame(previous, recreated);
        Assert.True(DispatchNativeKeyDown(recreated, Keys.F5));
        Assert.True(DispatchNativeKeyDown(recreated, Keys.R | Keys.Control));
        Assert.True(DispatchNativeKeyDown(recreated, Keys.P | Keys.Control));
        Assert.False(DispatchNativeKeyDown(recreated, Keys.F | Keys.Control));
    }

    private sealed class LiveWebViewHarness : IDisposable
    {
        private readonly RunningParts? parts;
        private readonly string browserData;
        private readonly CloseToTraySetting closeToTray;

        private LiveWebViewHarness(ScratchFolder folder)
        {
            Clock = new StandInClock();
            Keyboard = new StandInKeyboardEdge();
            var audio = new StandInAudioEdge(Clock);
            audio.AddVirtualCable(StandInAudioEdge.Stereo48k);
            audio.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, StandInAudioEdge.Stereo48k);
            var settings = SettingsStore.Open(Directory.CreateDirectory(folder.File("settings")).FullName);
            Assert.True(settings.ChooseMicrophone(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
            Assert.True(settings.CreateProfile("Apex", Language.Japanese, Language.English, "Keep draft").IsSaved);
            Assert.True(settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyF5)).IsSaved);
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
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                _ = Window.Handle;
                parts = RunningParts.Start(
                    Clock, settings, (_, listener) => AudioRouter.Start(audio, listener),
                    (startClock, startSettings, receiver) => HotkeysPart.Start(Keyboard, startClock, startSettings, receiver),
                    [new ScriptedEngine(EngineName.Local)], Host);
                Window.Show();
                Window.BringForward();
                PumpUntil(() => Window.PageStarted.IsCompleted, "WebView2 page did not start.");
                var core = Assert.Single(Window.Controls.OfType<WebView2>()).CoreWebView2;
                PumpUntil(() => RunJs(core, "document.getElementById('nav-profiles') !== null && document.getElementById('waiting').hidden === true") == "true",
                    "Page did not finish loading its initial view.");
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
        public MainWindow Window { get; }
        public DirectionsPart Directions => parts!.Directions;

        public static LiveWebViewHarness Open(ScratchFolder folder) => new(folder);

        public void Dispose() => Cleanup.All(
            () => parts?.Shutdown(),
            () => WebView2Teardown.BeforeDispose(Window),
            Window.Dispose,
            closeToTray.Dispose,
            () => WebView2Teardown.AfterDispose(Window, browserData));
    }

    private static string RunJs(CoreWebView2 core, string script)
    {
        var task = core.ExecuteScriptAsync(script);
        PumpUntil(() => task.IsCompleted, "ExecuteScriptAsync timed out.");
        return task.GetAwaiter().GetResult();
    }

    private static bool DispatchNativeKeyDown(WebView2 control, Keys keyData)
    {
        var args = new KeyEventArgs(keyData);
        var onKeyDown = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        onKeyDown.Invoke(control, [args]);
        return args.Handled;
    }

    private static void RightClick(CoreWebView2 core, int x, int y)
    {
        CallCdp(core, "Input.dispatchMouseEvent", new { type = "mouseMoved", x, y, button = "none", buttons = 0 });
        CallCdp(core, "Input.dispatchMouseEvent", new { type = "mousePressed", x, y, button = "right", buttons = 2, clickCount = 1 });
        CallCdp(core, "Input.dispatchMouseEvent", new { type = "mouseReleased", x, y, button = "right", buttons = 0, clickCount = 1 });
    }

    private static void SendKey(CoreWebView2 core, string key, int vk, bool ctrl = false, bool shift = false)
    {
        var modifiers = (ctrl ? 2 : 0) | (shift ? 8 : 0);
        CallCdp(core, "Input.dispatchKeyEvent", new { type = "rawKeyDown", key, code = key, windowsVirtualKeyCode = vk, modifiers });
        CallCdp(core, "Input.dispatchKeyEvent", new { type = "keyUp", key, code = key, windowsVirtualKeyCode = vk, modifiers });
    }

    private static void CallCdp(CoreWebView2 core, string method, object parameters)
    {
        var task = core.CallDevToolsProtocolMethodAsync(method, JsonSerializer.Serialize(parameters));
        PumpUntil(() => task.IsCompleted, $"DevTools {method} timed out.");
        _ = task.GetAwaiter().GetResult();
    }

    private static void AssertNoBrowserMenuActions(List<(string Name, string Label)> items)
    {
        Assert.DoesNotContain(items, item => item.Name is "reload" or "print" or "inspectElement");
        foreach (var (_, label) in items)
        {
            var plain = label.Replace("&", "", StringComparison.Ordinal);
            Assert.DoesNotContain("Refresh", plain, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Reload", plain, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Print", plain, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Inspect", plain, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static List<(string Name, string Label)> CollectItems(IList<CoreWebView2ContextMenuItem> items)
    {
        var collected = new List<(string Name, string Label)>();
        foreach (var item in items)
        {
            if (item.Kind != CoreWebView2ContextMenuItemKind.Separator)
            {
                collected.Add((item.Name, item.Label));
            }

            if (item.Kind == CoreWebView2ContextMenuItemKind.Submenu)
            {
                collected.AddRange(CollectItems(item.Children));
            }
        }

        return collected;
    }

    private static void PumpUntil(Func<bool> done, string failure)
    {
        var deadline = Environment.TickCount64 + 8_000;
        while (!done())
        {
            Assert.True(Environment.TickCount64 < deadline, failure);
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }

    private const int VkEscape = 0x1B;
    private const int VkF = 0x46;
    private const int VkI = 0x49;
    private const int VkP = 0x50;
    private const int VkR = 0x52;
    private const int VkF5 = 0x74;
    private const int VkF12 = 0x7B;
}
