using System.Windows.Forms;
using TranslationPortal.Directions;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The real window hidden to the notification area and shown again from its icon, over the composition on stand-ins: its
/// place and state survive, its handle and page stay, Audio's chooser stops counting as seen while it is hidden or
/// minimized, and a refused tray switch brings it forward (G21, G22, G33).
/// </summary>
public sealed class MainWindowTrayTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData(FormWindowState.Normal)]
    [InlineData(FormWindowState.Maximized)]
    public void A_click_on_the_window_in_front_hides_it_and_the_next_shows_it_as_it_was(FormWindowState state)
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            // Keep running when I close the window on: a click with the setting on still hides when in front, and
            // records nothing in startup.json.
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();
            call.Window.WindowState = state;
            var bounds = call.Window.Bounds;
            var handle = call.Window.Handle;

            call.Window.ToggleFromTray(wasInFront: true);

            Assert.False(call.Window.Visible);
            Assert.False(call.Window.IsDisposed);
            Assert.Equal(handle, call.Window.Handle);
            Assert.Equal(state, call.Window.WindowState);
            Assert.False(File.Exists(Path.Combine(call.Settings.Folder, "startup.json")));
            Assert.True(File.Exists(folder.File("window.json")));
            Assert.Contains($"\"maximized\":{(state == FormWindowState.Maximized ? "true" : "false")}", File.ReadAllText(folder.File("window.json")),
                StringComparison.OrdinalIgnoreCase);

            call.Window.ToggleFromTray(wasInFront: false);

            Assert.True(call.Window.Visible);
            Assert.Equal(state, call.Window.WindowState);
            Assert.Equal(bounds, call.Window.Bounds);
        });
    }

    [Fact]
    public void A_click_with_keep_running_off_never_hides_and_shows_from_every_state()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: false);
            call.Window.StartHidden();
            Assert.False(call.Window.Visible);

            // Hidden since a start at sign-in: clicking shows the window.
            call.Window.ToggleFromTray(wasInFront: false);
            Assert.True(call.Window.Visible);
            Assert.Equal(FormWindowState.Normal, call.Window.WindowState);

            // In front: a click and two clicks in a row leave it shown.
            call.Window.ToggleFromTray(wasInFront: true);
            Assert.True(call.Window.Visible);
            call.Window.ToggleFromTray(wasInFront: true);
            Assert.True(call.Window.Visible);

            // Behind another window: stays shown.
            call.Window.ToggleFromTray(wasInFront: false);
            Assert.True(call.Window.Visible);

            // Minimized: restores and stays shown regardless of the press heuristic.
            call.Window.WindowState = FormWindowState.Minimized;
            call.Window.ToggleFromTray(wasInFront: true);
            Assert.True(call.Window.Visible);
            Assert.Equal(FormWindowState.Normal, call.Window.WindowState);
        });
    }

    [Fact]
    public void The_tray_click_follows_keep_running_when_switched_on_and_off_in_the_same_run()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: false);
            call.Window.Show();

            call.Window.ToggleFromTray(wasInFront: true);
            Assert.True(call.Window.Visible);

            Assert.True(call.Settings.SetCloseToTray(true).IsSaved);
            call.Settle();
            call.Window.ToggleFromTray(wasInFront: true);
            Assert.False(call.Window.Visible);
            Assert.False(File.Exists(Path.Combine(call.Settings.Folder, "startup.json")));

            call.Window.ToggleFromTray(wasInFront: false);
            Assert.True(call.Window.Visible);

            Assert.True(call.Settings.SetCloseToTray(false).IsSaved);
            call.Settle();
            call.Window.ToggleFromTray(wasInFront: true);
            Assert.True(call.Window.Visible);
        });
    }

    [Fact]
    public void A_left_double_click_on_the_tray_icon_always_brings_the_window_forward()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();

            // Even with Keep running on and the window in front, double-clicking matches Open TranslationPortal.
            call.Window.Tray!.HandleMouseDoubleClick(MouseButtons.Left);
            Assert.True(call.Window.Visible);

            call.Window.HideToTray();
            Assert.False(call.Window.Visible);
            call.Window.Tray.HandleMouseDoubleClick(MouseButtons.Left);
            Assert.True(call.Window.Visible);
        });
    }

    [Fact]
    public void Choosing_an_unready_engine_from_the_tray_brings_the_hidden_window_forward_and_leads_to_engines()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();
            call.Window.HideToTray();
            var unready = new TrayMenuItem("Gemini", TrayMenuAct.ReadyEngine, Engine: "gemini");

            call.Window.TrayMenu!.Choose(unready);

            call.PumpUntil(() => call.Window.Visible, "Choosing an unready engine did not bring the window forward.");
            Assert.Contains(call.Sent, text => text.Contains($"\"type\":\"{EngineMessages.ReadyEngineType}\"", StringComparison.Ordinal)
                && text.Contains("\"engine\":\"gemini\"", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void A_click_shows_a_minimized_window_or_one_behind_others_instead_of_hiding_it()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder);
            call.Window.Show();

            call.Window.ToggleFromTray(wasInFront: false);
            Assert.True(call.Window.Visible);

            call.Window.WindowState = FormWindowState.Minimized;
            call.Window.ToggleFromTray(wasInFront: true);
            Assert.True(call.Window.Visible);
            Assert.Equal(FormWindowState.Normal, call.Window.WindowState);
        });
    }

    [Fact]
    public void A_second_start_shows_a_hidden_window()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder);
            call.Window.Show();
            call.Window.HideToTray();

            call.Window.BringForward();

            Assert.True(call.Window.Visible);
            Assert.Equal(FormWindowState.Normal, call.Window.WindowState);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Hidden_or_minimized_on_audio_the_microphone_closes_ten_seconds_later_and_reopens_when_shown(bool minimize)
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            // Keep running on for the tray-click hide branch; a click with it off never hides the window.
            using var call = WindowCall.Open(folder, keepRunningOnClose: !minimize);
            call.Window.Show();
            Assert.True(call.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.Off)).GetAwaiter().GetResult().Accepted);
            call.Host.Receive("""{"type":"microphone-chooser","visit":1}""");
            call.Settle();
            Assert.True(call.Microphone.Stream!.IsRunning);
            var streams = call.Microphone.Streams.Count;

            if (minimize)
            {
                call.Window.WindowState = FormWindowState.Minimized;
            }
            else
            {
                call.Window.ToggleFromTray(wasInFront: true);
            }

            call.Settle();
            Rest(call, 9 * Second);
            Assert.True(call.Microphone.Stream.IsRunning);
            Rest(call, Second);
            Assert.True(call.Microphone.Stream.IsDisposed);

            call.Window.BringForward();
            call.Settle();
            Assert.Equal(streams + 1, call.Microphone.Streams.Count);
            Assert.True(call.Microphone.Stream!.IsRunning);
        });
    }

    [Fact]
    public void A_refused_switch_from_the_tray_brings_the_hidden_window_forward()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder);
            call.Window.Show();
            call.Window.HideToTray();
            var translating = TrayMenu.ItemsFor(call.Host.LatestView, startWithWindows: null).Single(item => item.Text == "Outgoing")
                .Children.Single(item => item.Text == "Translating");

            // No engine is registered here: translating lacks one, and the refusal must be seen.
            call.Window.TrayMenu!.Choose(translating);

            call.PumpUntil(() => call.Window.Visible, "The refused switch did not bring the window forward.");
            Assert.Equal(OutgoingMode.PassThrough, call.Host.LatestView!.Mode);
            Assert.True(call.Window.Tray!.Look.Warning);
        });
    }

    [Fact]
    public void Only_the_window_file_names_webview2_and_it_sets_the_memory_target_on_every_new_control_and_visibility_change()
    {
        var window = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window");
        var main = File.ReadAllText(Path.Combine(window, "MainWindow.cs"));
        var tray = File.ReadAllText(Path.Combine(window, "MainWindowTray.cs"));

        Assert.Contains("CoreWebView2MemoryUsageTargetLevel.Low", main, StringComparison.Ordinal);
        Assert.Contains("CoreWebView2MemoryUsageTargetLevel.Normal", main, StringComparison.Ordinal);
        // Every control's core, the one made after the browser's process exited included, is set up in ShowPage.
        var showPage = main[main.IndexOf("private async Task ShowPage()", StringComparison.Ordinal)..];
        Assert.True(showPage.IndexOf("ApplyMemoryTarget();", StringComparison.Ordinal)
            > showPage.IndexOf("EnsureCoreWebView2Async", StringComparison.Ordinal));
        Assert.Contains("HandleBrowserProcessExited(() => pageStarted = Task.WhenAll(PageStarted, ShowPage()))", main, StringComparison.Ordinal);
        Assert.Contains("ApplyMemoryTarget();", tray, StringComparison.Ordinal);
        Assert.DoesNotContain("WebView2", tray, StringComparison.Ordinal);
        // Hidden, the page runs on: nothing suspends it or destroys the window's handle.
        foreach (var file in Directory.EnumerateFiles(window, "*.cs"))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("TrySuspend", text, StringComparison.Ordinal);
            Assert.DoesNotContain("DestroyHandle", text, StringComparison.Ordinal);
        }
    }

    private static void Rest(WindowCall call, TimeSpan span)
    {
        call.Clock.Advance(span);
        call.Settle();
    }
}
