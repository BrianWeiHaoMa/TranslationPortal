using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

public sealed class WindowPlacementTests
{
    [DesktopFact]
    public void First_shown_uses_the_saved_normal_size_and_position()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            var saved = FittingBounds(folder);
            WritePlacement(folder, saved, maximized: false);

            ShowThenClose(folder, (_, firstShown) => Assert.Equal((saved, FormWindowState.Normal), firstShown));
        });
    }

    [DesktopFact]
    public void First_shown_is_maximized_and_unmaximizing_recovers_the_saved_normal_bounds()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            var saved = FittingBounds(folder);
            WritePlacement(folder, saved, maximized: true);

            ShowThenClose(folder, (window, firstShown) =>
            {
                Assert.Equal(FormWindowState.Maximized, firstShown.State);
                window.WindowState = FormWindowState.Normal;
                Assert.Equal(saved, window.Bounds);
            });

            Assert.Equal((saved, false), ReadPlacement(folder));
        });
    }

    [DesktopFact]
    public void A_window_placed_where_Windows_snaps_it_to_the_left_half_reopens_there()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            Rectangle snapped = default;
            ShowThenClose(folder, (window, _) =>
            {
                var area = Screen.FromHandle(window.Handle).WorkingArea;
                var frame = WindowChrome.VisibleFrame(window.Handle) ?? throw new InvalidOperationException("DWM gave no visible frame.");
                // Win+Left puts the visible frame on the working area's left half and its invisible border outside it.
                var left = area.Left - (frame.Left - window.Left);
                var right = Math.Max(area.Left + area.Width / 2 + (window.Right - frame.Right), left + window.MinimumSize.Width);
                snapped = Rectangle.FromLTRB(left, area.Top - (frame.Top - window.Top), right, area.Bottom + (window.Bottom - frame.Bottom));
                Assert.NotEqual(area, snapped);
                window.Bounds = snapped;
                Assert.Equal(snapped, window.Bounds);
            });

            Assert.Equal((snapped, false), ReadPlacement(folder));
            ShowThenClose(folder, (_, firstShown) => Assert.Equal((snapped, FormWindowState.Normal), firstShown));
        });
    }

    [Theory]
    [InlineData("{\"x\":")]
    [InlineData("{\"x\":1000000,\"y\":1000000,\"width\":1280,\"height\":800,\"maximized\":true}")]
    public void Invalid_placement_uses_the_same_startup_layout_as_no_record(string invalid)
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            var defaults = ReadHiddenLayout(folder);
            File.WriteAllText(folder.File("window.json"), invalid);

            Assert.Equal(FormWindowState.Normal, defaults.State);
            Assert.Equal(defaults, ReadHiddenLayout(folder));
        });
    }

    [Fact]
    public void Disposing_the_handle_before_showing_preserves_the_last_record()
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            var saved = FittingBounds(folder);
            WritePlacement(folder, saved, maximized: true);
            var before = File.ReadAllBytes(folder.File("window.json"));

            using (var window = OpenWindow(folder))
            using (WebView2Teardown.Ending(window, folder.File("WebView2")))
            {
                window.WindowState = FormWindowState.Normal;
            }

            Assert.Equal(before, File.ReadAllBytes(folder.File("window.json")));
        });
    }

    // A start at sign-in makes the handle hidden and may quit from the tray without ever showing the window.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Closing_a_window_never_shown_keeps_the_saved_record(bool fitsTheMonitors)
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            var saved = FittingBounds(folder);
            if (!fitsTheMonitors)
            {
                saved.Offset(1_000_000, 1_000_000);
            }

            WritePlacement(folder, saved, maximized: true);
            var before = File.ReadAllBytes(folder.File("window.json"));

            using (var window = OpenWindow(folder))
            using (WebView2Teardown.Ending(window, folder.File("WebView2")))
            {
                window.Close();
            }

            Assert.Equal(before, File.ReadAllBytes(folder.File("window.json")));
        });
    }

    [Theory]
    [InlineData(FormWindowState.Normal, false)]
    [InlineData(FormWindowState.Normal, true)]
    [InlineData(FormWindowState.Maximized, false)]
    [InlineData(FormWindowState.Maximized, true)]
    public void Minimizing_then_closing_keeps_the_visible_state_and_normal_rectangle(FormWindowState before, bool raise)
    {
        using var folder = new ScratchFolder();
        RunOnSta(() =>
        {
            using var window = OpenWindow(folder);
            using var windowEnding = WebView2Teardown.Ending(window, folder.File("WebView2"));
            // Native size and state notifications are synchronous, before the page needs a message loop.
            window.Show();
            var normal = MoveAndResize(window);
            window.WindowState = before;
            Assert.Equal(before, window.WindowState);
            window.WindowState = FormWindowState.Minimized;
            Assert.Equal(FormWindowState.Minimized, window.WindowState);
            if (raise)
            {
                window.BringForward();
                Assert.Equal(before, window.WindowState);
            }
            window.Close();
            Assert.Equal((normal, before == FormWindowState.Maximized), ReadPlacement(folder));
            using var reopened = OpenWindow(folder);
            using var reopenedEnding = WebView2Teardown.Ending(reopened, folder.File("WebView2"));
            reopened.Show();
            Assert.Equal(before, reopened.WindowState);
            reopened.WindowState = FormWindowState.Normal;
            Assert.Equal(normal, reopened.Bounds);
            reopened.Close();
        });
    }

    private static Rectangle FittingBounds(ScratchFolder folder)
    {
        using var window = OpenWindow(folder);
        using var windowEnding = WebView2Teardown.Ending(window, folder.File("WebView2"));
        return AlternativeBounds(window);
    }

    private static Rectangle MoveAndResize(MainWindow window)
    {
        var bounds = AlternativeBounds(window);
        window.Bounds = bounds;
        Assert.Equal(bounds, window.Bounds);
        return bounds;
    }

    private static Rectangle AlternativeBounds(MainWindow window)
    {
        var workArea = Screen.FromHandle(window.Handle).WorkingArea;
        var size = new Size(
            Math.Max(window.MinimumSize.Width, window.Width - 37),
            Math.Max(window.MinimumSize.Height, window.Height - 29));
        var bounds = new Rectangle(workArea.Location, size);
        if (bounds == window.Bounds)
        {
            bounds.Location = new Point(workArea.Right - size.Width, workArea.Bottom - size.Height);
        }

        Assert.True(workArea.Contains(bounds), $"Test bounds {bounds} must fit inside {workArea}.");
        return bounds;
    }

    private static (Rectangle Bounds, FormWindowState State) ReadHiddenLayout(ScratchFolder folder)
    {
        using var window = OpenWindow(folder);
        using var windowEnding = WebView2Teardown.Ending(window, folder.File("WebView2"));
        return (window.Bounds, window.WindowState);
    }

    private static MainWindow OpenWindow(ScratchFolder folder)
    {
        MainWindow? window = null;
        var host = new WindowHost(action => window!.Post(action), new StandInColourMode(), new StandInFileNaming());
        window = new MainWindow(host, HeadlessPage.PageFolder, folder.File("WebView2"),
            setTitleBarDarkMode: null, placementFolder: folder.Path);
        try
        {
            _ = window.Handle;
        }
        catch
        {
            window.Dispose();
            throw;
        }

        return window;
    }

    private static void ShowThenClose(
        ScratchFolder folder,
        Action<MainWindow, (Rectangle Bounds, FormWindowState State)> exercise)
    {
        using var window = OpenWindow(folder);
        using var windowEnding = WebView2Teardown.Ending(window, folder.File("WebView2"));
        var webView = Assert.Single(window.Controls.OfType<WebView2>());
        (Rectangle Bounds, FormWindowState State)? firstShown = null;
        var pageReady = false;
        var exercised = false;
        string? startupFailure = null;
        ExceptionDispatchInfo? checkFailure = null;
        window.Failed += Fail;
        window.Shown += (_, _) =>
        {
            firstShown = (window.Bounds, window.WindowState);
            ExerciseWhenReady();
        };
        webView.NavigationCompleted += (_, args) =>
        {
            if (!args.IsSuccess)
            {
                Fail($"The test page failed to load: {args.WebErrorStatus}.");
                return;
            }

            pageReady = true;
            ExerciseWhenReady();
        };

        RunWindow(window);
        Assert.Null(startupFailure);
        checkFailure?.Throw();
        Assert.True(exercised, "The window closed before the placement check ran.");

        void Fail(string reason)
        {
            startupFailure = reason;
            window.Post(window.Close);
        }

        void ExerciseWhenReady()
        {
            if (firstShown is not { } shown || !pageReady)
            {
                return;
            }

            // Take the snapshot at Shown, but keep the form alive until WebView2 has started successfully.
            window.Post(() =>
            {
                try
                {
                    exercise(window, shown);
                    exercised = true;
                }
                catch (Exception e)
                {
                    checkFailure = ExceptionDispatchInfo.Capture(e);
                }
                finally
                {
                    window.Close();
                }
            });
        }
    }

    private static void RunWindow(MainWindow window)
    {
        var timedOut = false;
        using var timeout = new System.Windows.Forms.Timer { Interval = 20_000 };
        timeout.Tick += (_, _) =>
        {
            timedOut = true;
            timeout.Stop();
            window.Close();
        };
        timeout.Start();
        Application.Run(window);
        Assert.False(timedOut, "The window did not complete startup or report its failure.");
    }

    private static void WritePlacement(ScratchFolder folder, Rectangle bounds, bool maximized) =>
        File.WriteAllText(folder.File("window.json"), JsonSerializer.Serialize(new
        {
            x = bounds.X,
            y = bounds.Y,
            width = bounds.Width,
            height = bounds.Height,
            maximized,
        }));

    private static (Rectangle Bounds, bool Maximized) ReadPlacement(ScratchFolder folder)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(folder.File("window.json")));
        var record = document.RootElement;
        var bounds = new Rectangle(
            record.GetProperty("x").GetInt32(), record.GetProperty("y").GetInt32(),
            record.GetProperty("width").GetInt32(), record.GetProperty("height").GetInt32());
        return (bounds, record.GetProperty("maximized").GetBoolean());
    }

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
}
