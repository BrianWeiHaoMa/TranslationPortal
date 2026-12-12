using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The window at a text size: the control is zoomed by the saved size from its making, after every saved change, after a
/// reload and on a control made again, the user's own zoom gestures are off, and the window's minimum follows the size.
/// </summary>
public sealed partial class TextSizeMainWindowTests
{
    private static readonly string MainWindowSource =
        File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "MainWindow.cs"));

    [Fact]
    public void Only_the_saved_size_zooms_the_page_and_find_on_page_stays()
    {
        Assert.Contains("core.Settings.IsZoomControlEnabled = false;", MainWindowSource, StringComparison.Ordinal);
        Assert.DoesNotContain("AreBrowserAcceleratorKeysEnabled = false", MainWindowSource, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_control_is_made_at_the_saved_size_and_each_change_and_reload_zooms_it()
    {
        var calls = CreateWebViewCall().Matches(MainWindowSource).Select(match => match.Value).ToList();
        Assert.Equal(2, calls.Count);
        Assert.All(calls, call => Assert.Contains("host.TextSizeFactor", call, StringComparison.Ordinal));
        Assert.Contains("ZoomFactor = zoom,", MainWindowSource, StringComparison.Ordinal);
        Assert.Contains("host.TextSizeChanged += ApplyTextSize;", MainWindowSource, StringComparison.Ordinal);
        Assert.Contains("control.ZoomFactor = factor;", MainWindowSource, StringComparison.Ordinal);

        var reload = MainWindowSource[MainWindowSource.IndexOf("private void PageFailed(", StringComparison.Ordinal)..];
        var zoom = reload.IndexOf("control.ZoomFactor = host.TextSizeFactor;", StringComparison.Ordinal);
        Assert.True(zoom >= 0 && zoom < reload.IndexOf("core.Navigate(", StringComparison.Ordinal), "A reloaded page must be zoomed before it loads.");
    }

    [DesktopFact]
    public void The_window_opens_at_the_saved_size_follows_a_saved_change_and_keeps_it_on_a_new_control()
    {
        using var folder = new ScratchFolder();
        var settings = Saved(folder, TextSize.Largest);
        RunOnSta(() => ShowAndStep(folder, settings,
            window =>
            {
                Assert.Equal(1.5, Control(window).ZoomFactor);
                Assert.Equal(Expected(window, 1.5), window.MinimumSize);
                Assert.True(settings.ChooseTextSize(TextSize.Standard).IsSaved);
            },
            window =>
            {
                Assert.Equal(1.0, Control(window).ZoomFactor);
                Assert.Equal(Expected(window, 1.0), window.MinimumSize);
                Assert.True(settings.ChooseTextSize(TextSize.Larger).IsSaved);
            },
            window =>
            {
                Assert.Equal(1.25, Control(window).ZoomFactor);
                Assert.True(window.Width >= Expected(window, 1.25).Width && window.Height >= Expected(window, 1.25).Height);
                window.HandleBrowserProcessExited();
                Assert.Equal(1.25, Control(window).ZoomFactor);
            }));
    }

    [DesktopFact]
    public void A_size_chosen_while_maximized_restores_inside_the_monitor_and_closing_keeps_it_maximized()
    {
        using var folder = new ScratchFolder();
        var settings = Saved(folder, TextSize.Standard);
        var minimum = Size.Empty;
        RunOnSta(() => ShowAndStep(folder, settings,
            window =>
            {
                // A smallest window in the monitor's bottom-right corner, then maximized.
                var area = Screen.FromHandle(window.Handle).WorkingArea;
                var smallest = Expected(window, 1.0);
                window.Bounds = new Rectangle(area.Right - smallest.Width, area.Bottom - smallest.Height, smallest.Width, smallest.Height);
                window.WindowState = FormWindowState.Maximized;
            },
            _ => Assert.True(settings.ChooseTextSize(TextSize.Largest).IsSaved),
            window => window.WindowState = FormWindowState.Normal,
            window =>
            {
                minimum = Expected(window, 1.5);
                Assert.True(Screen.FromHandle(window.Handle).WorkingArea.Contains(window.Bounds), $"Restored to {window.Bounds}.");
                Assert.True(window.Width >= minimum.Width && window.Height >= minimum.Height);
                window.WindowState = FormWindowState.Maximized;
                Assert.True(settings.ChooseTextSize(TextSize.Standard).IsSaved);
                Assert.True(settings.ChooseTextSize(TextSize.Largest).IsSaved);
            },
            window => Assert.Equal(FormWindowState.Maximized, window.WindowState)));

        using var placement = JsonDocument.Parse(File.ReadAllText(folder.File("window.json")));
        var record = placement.RootElement;
        Assert.True(record.GetProperty("maximized").GetBoolean());
        Assert.True(record.GetProperty("width").GetInt32() >= minimum.Width && record.GetProperty("height").GetInt32() >= minimum.Height);
    }

    private static SettingsStore Saved(ScratchFolder folder, TextSize size)
    {
        var settings = SettingsStore.Open(Directory.CreateDirectory(folder.File("settings")).FullName);
        Assert.True(settings.ChooseTextSize(size).IsSaved);
        return settings;
    }

    private static WebView2 Control(MainWindow window) => Assert.Single(window.Controls.OfType<WebView2>());

    // Each step runs on the window's thread after everything the step before queued there (a saved size reaches the
    // window by a queued call), and the window closes after the last; a check that never reaches its last step fails.
    private static void ShowAndStep(ScratchFolder folder, SettingsStore settings, params Action<MainWindow>[] steps)
    {
        using var textSize = new WindowTextSize(settings);
        MainWindow? window = null;
        var host = new WindowHost(action => window!.Post(action), new StandInColourMode(), new StandInFileNaming()) { TextSize = textSize };
        window = new MainWindow(host, HeadlessPage.PageFolder, folder.File("WebView2"), setTitleBarDarkMode: null, placementFolder: folder.Path);
        using var shown = WebView2Teardown.Ending(window, folder.File("WebView2"));
        _ = window.Handle;
        ExceptionDispatchInfo? failure = null;
        var done = 0;
        void Run(int index) => window.Post(() =>
        {
            try
            {
                steps[index](window);
                done = index + 1;
            }
            catch (Exception e)
            {
                failure = ExceptionDispatchInfo.Capture(e);
                window.Close();
                return;
            }

            if (done < steps.Length)
            {
                Run(done);
            }
            else
            {
                window.Close();
            }
        });
        window.Shown += (_, _) => Run(0);
        using var timeout = new System.Windows.Forms.Timer { Interval = 20_000 };
        timeout.Tick += (_, _) => window.Close();
        timeout.Start();
        Application.Run(window);
        failure?.Throw();
        Assert.Equal(steps.Length, done);
    }

    private static Size Expected(MainWindow window, double factor) => WindowSizing.ComputeMinimumOuterSize(
        window.DeviceDpi, window.Size - window.ClientSize, Screen.FromHandle(window.Handle).WorkingArea, factor);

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

    [GeneratedRegex(@"(?<!private static WebView2 )CreateWebView\([^)]*\)")]
    private static partial Regex CreateWebViewCall();
}
