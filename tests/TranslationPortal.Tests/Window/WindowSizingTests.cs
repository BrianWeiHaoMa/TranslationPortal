using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// DPI-scaled minimum client size (800 × 580 CSS), target startup size (1280 × 800 CSS), working-area clamping, and
/// drift-free repeated DPI transitions for <see cref="WindowSizing"/> and <see cref="MainWindow"/> (F2, F3, R8).
/// </summary>
public sealed class WindowSizingTests
{
    [Theory]
    [InlineData(96, 16, 39, 800, 580, 1280, 800)]
    [InlineData(120, 20, 49, 1000, 725, 1600, 1000)]
    [InlineData(144, 24, 59, 1200, 870, 1920, 1200)]
    [InlineData(168, 28, 68, 1400, 1015, 2240, 1400)]
    [InlineData(192, 32, 78, 1600, 1160, 2560, 1600)]
    public void Outer_minimum_and_startup_bounds_preserve_css_client_sizes_across_windows_scales(
        int dpi,
        int frameWidth,
        int frameHeight,
        int expectedMinClientWidth,
        int expectedMinClientHeight,
        int expectedStartClientWidth,
        int expectedStartClientHeight)
    {
        var frame = new Size(frameWidth, frameHeight);
        var spaciousMonitor = new Rectangle(0, 0, 3840, 2100);

        var layout = WindowSizing.ComputeStartup(dpi, frame, spaciousMonitor);

        Assert.Equal(new Size(expectedMinClientWidth, expectedMinClientHeight), layout.MinimumOuterSize - frame);
        Assert.Equal(new Size(expectedStartClientWidth, expectedStartClientHeight), layout.StartupBounds.Size - frame);
        Assert.True(spaciousMonitor.Contains(layout.StartupBounds));
    }

    [Fact]
    public void Repeated_dpi_transitions_accumulate_no_rounding_drift()
    {
        var spaciousMonitor = new Rectangle(0, 0, 3840, 2100);
        var frameAt96 = new Size(16, 39);
        var initialAt96 = WindowSizing.ComputeMinimumOuterSize(96, frameAt96, spaciousMonitor);

        foreach (var (dpi, frame) in new[]
                 {
                     (120, new Size(20, 49)),
                     (144, new Size(24, 59)),
                     (168, new Size(28, 68)),
                     (192, new Size(32, 78)),
                     (144, new Size(24, 59)),
                     (120, new Size(20, 49)),
                     (96, frameAt96),
                     (192, new Size(32, 78)),
                     (96, frameAt96),
                 })
        {
            var minOuter = WindowSizing.ComputeMinimumOuterSize(dpi, frame, spaciousMonitor);
            var clientWidthCss = (minOuter.Width - frame.Width) * 96.0 / dpi;
            var clientHeightCss = (minOuter.Height - frame.Height) * 96.0 / dpi;
            Assert.True(clientWidthCss >= 800.0);
            Assert.True(clientHeightCss >= 580.0);
        }

        var finalAt96 = WindowSizing.ComputeMinimumOuterSize(96, frameAt96, spaciousMonitor);
        Assert.Equal(initialAt96, finalAt96);
    }

    [Theory]
    [InlineData(96, 0, 0, 1366, 728)]
    [InlineData(144, 0, 0, 1920, 1032)]
    [InlineData(192, 0, 0, 1366, 728)]
    [InlineData(144, 1920, 40, 1366, 728)]
    public void Startup_and_minimum_bounds_clamp_wholly_inside_smaller_monitor_working_areas(
        int dpi, int workX, int workY, int workWidth, int workHeight)
    {
        var frame = new Size((int)Math.Round(16 * dpi / 96.0), (int)Math.Round(39 * dpi / 96.0));
        var workingArea = new Rectangle(workX, workY, workWidth, workHeight);

        var layout = WindowSizing.ComputeStartup(dpi, frame, workingArea);

        Assert.True(layout.MinimumOuterSize.Width <= workingArea.Width);
        Assert.True(layout.MinimumOuterSize.Height <= workingArea.Height);
        Assert.True(workingArea.Contains(layout.StartupBounds),
            $"Startup bounds {layout.StartupBounds} escaped working area {workingArea}.");
        Assert.True(layout.StartupBounds.Width >= layout.MinimumOuterSize.Width);
        Assert.True(layout.StartupBounds.Height >= layout.MinimumOuterSize.Height);
    }

    [Fact]
    public void Clamping_on_a_small_high_dpi_screen_caps_minimum_to_working_area_and_outer_size_follows()
    {
        var workingArea = new Rectangle(0, 0, 1366, 728);
        var frame = new Size(32, 78);

        var minOuter = WindowSizing.ComputeMinimumOuterSize(192, frame, workingArea);
        var clampedSmall = WindowSizing.ClampOuterSize(new Size(600, 400), minOuter, workingArea);
        var clampedLarge = WindowSizing.ClampOuterSize(new Size(2600, 1700), minOuter, workingArea);

        Assert.Equal(workingArea.Size, minOuter);
        Assert.Equal(workingArea.Size, clampedSmall);
        Assert.Equal(workingArea.Size, clampedLarge);
    }

    [Fact]
    public void Clamping_bounds_keeps_a_dpi_changed_window_wholly_inside_the_destination_working_area()
    {
        var workingArea = new Rectangle(1920, 0, 1600, 900);
        var minOuter = WindowSizing.ComputeMinimumOuterSize(144, new Size(24, 59), workingArea);
        var suggested = new Rectangle(1950, 220, 1700, 1200);

        var clamped = WindowSizing.ClampBoundsToWorkingArea(suggested, minOuter, workingArea);

        Assert.True(workingArea.Contains(clamped), $"Clamped bounds {clamped} escaped {workingArea}.");
        Assert.Equal(new Rectangle(1920, 0, 1600, 900), clamped);
    }

    [Theory]
    [InlineData(1330, 100)]
    [InlineData(800, 100)]
    public void Dpi_change_bounds_preserve_straddling_origin_when_size_fits_destination_monitor(int suggestedX, int suggestedY)
    {
        var destinationWorkingArea = new Rectangle(1920, 0, 2560, 1380);
        var minOuter = WindowSizing.ComputeMinimumOuterSize(144, new Size(24, 59), destinationWorkingArea);
        var suggested = new Rectangle(suggestedX, suggestedY, 1944, 1258);

        var clamped = WindowSizing.ClampDpiChangedBounds(suggested, minOuter, destinationWorkingArea);

        Assert.Equal(suggested, clamped);
    }

    [Fact]
    public void Dpi_change_bounds_clamp_only_size_when_straddling_window_exceeds_or_falls_below_destination_limits()
    {
        var destinationWorkingArea = new Rectangle(1920, 0, 1600, 900);
        var minOuter = WindowSizing.ComputeMinimumOuterSize(144, new Size(24, 59), destinationWorkingArea);
        var straddlingOrigin = new Point(1330, 100);

        var oversized = WindowSizing.ClampDpiChangedBounds(
            new Rectangle(straddlingOrigin, new Size(1944, 1258)),
            minOuter,
            destinationWorkingArea);
        var undersized = WindowSizing.ClampDpiChangedBounds(
            new Rectangle(straddlingOrigin, new Size(900, 600)),
            minOuter,
            destinationWorkingArea);

        Assert.Equal(new Rectangle(straddlingOrigin, destinationWorkingArea.Size), oversized);
        Assert.Equal(new Rectangle(straddlingOrigin, minOuter), undersized);
    }

    [Fact]
    public void Dpi_change_working_area_selects_destination_monitor_for_straddling_drags_and_suggested_monitor_otherwise()
    {
        var sourceMonitor = new Rectangle(0, 0, 1024, 728);
        var destinationMonitor = new Rectangle(1024, 0, 2560, 1380);

        // Pointer crossed onto destination while suggested rectangle still has more area on source.
        var pointerCrossedFirst = WindowSizing.SelectDpiChangeWorkingArea(
            isPointerDrag: true,
            previousWorkingArea: sourceMonitor,
            pointerMonitorWorkingArea: destinationMonitor,
            suggestedMonitorWorkingArea: sourceMonitor);
        // Window majority crossed onto destination while pointer on left title bar is still on source.
        var windowCrossedFirst = WindowSizing.SelectDpiChangeWorkingArea(
            isPointerDrag: true,
            previousWorkingArea: sourceMonitor,
            pointerMonitorWorkingArea: sourceMonitor,
            suggestedMonitorWorkingArea: destinationMonitor);
        // Non-drag DPI change (Win+Shift+Arrow or Windows Settings scale change) ignores a stationary pointer on source.
        var nonDragWithPointerOnSource = WindowSizing.SelectDpiChangeWorkingArea(
            isPointerDrag: false,
            previousWorkingArea: sourceMonitor,
            pointerMonitorWorkingArea: sourceMonitor,
            suggestedMonitorWorkingArea: destinationMonitor);
        // Return drag from destination back to source where pointer crossed first.
        var returnDragPointerCrossedFirst = WindowSizing.SelectDpiChangeWorkingArea(
            isPointerDrag: true,
            previousWorkingArea: destinationMonitor,
            pointerMonitorWorkingArea: sourceMonitor,
            suggestedMonitorWorkingArea: destinationMonitor);

        Assert.Equal(destinationMonitor, pointerCrossedFirst);
        Assert.Equal(destinationMonitor, windowCrossedFirst);
        Assert.Equal(destinationMonitor, nonDragWithPointerOnSource);
        Assert.Equal(sourceMonitor, returnDragPointerCrossedFirst);
    }

    [Fact]
    public void Moving_from_a_clamped_small_monitor_to_a_larger_equal_dpi_monitor_restores_the_full_minimum()
    {
        var frame = new Size(32, 78);
        var smallMonitor = new Rectangle(0, 0, 1366, 728);
        var largeMonitor = new Rectangle(1366, 0, 3840, 2100);

        var clampedMin = WindowSizing.ComputeMinimumOuterSize(192, frame, smallMonitor);
        var restoredMin = WindowSizing.ComputeMinimumOuterSize(192, frame, largeMonitor);

        Assert.Equal(smallMonitor.Size, clampedMin);
        Assert.Equal(new Size(1600, 1160), restoredMin - frame);
    }

    [Fact]
    public void Main_window_configures_dpi_autoscaling_at_96_dpi_base()
    {
        Exception? failure = null;
        AutoScaleMode mode = default;
        SizeF dimensions = default;
        var thread = new Thread(() =>
        {
            try
            {
                var host = new WindowHost(_ => { }, new StandInColourMode(), new StandInFileNaming());
                using var data = new ScratchFolder();
                using var window = new MainWindow(host, HeadlessPage.PageFolder, data.File("WebView2"));
                using var ending = WebView2Teardown.Ending(window, data.File("WebView2"));
                mode = window.AutoScaleMode;
                dimensions = window.AutoScaleDimensions;
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.Equal(AutoScaleMode.Dpi, mode);
        Assert.Equal(new SizeF(96F, 96F), dimensions);
    }

    [Theory]
    [InlineData(96, 16, 39, true)]
    [InlineData(144, 24, 59, false)]
    public void A_saved_rectangle_must_meet_the_measured_candidate_displays_minimum(int dpi, int frameWidth, int frameHeight, bool fits)
    {
        var area = new Rectangle(-1920, 0, 1920, 1040);
        var cursorArea = new Rectangle(0, 0, 1920, 1040);
        var saved = new WindowPlacement(-1600, 30, 1100, 800, true);
        var cursorLayout = WindowSizing.ComputeStartup(dpi == 96 ? 144 : 96, new Size(20, 50), cursorArea);
        var measured = new List<Rectangle>();
        var result = WindowSizing.SelectStartup(saved, [cursorArea, area], cursorArea, monitor =>
        {
            measured.Add(monitor);
            return (monitor == cursorArea ? cursorLayout : WindowSizing.ComputeStartup(dpi, new Size(frameWidth, frameHeight), area), Padding.Empty);
        });
        Assert.Equal(fits ? [area] : new[] { area, cursorArea }, measured);
        Assert.Equal(fits ? saved.Bounds : cursorLayout.StartupBounds, result.Layout.StartupBounds);
        Assert.Equal(fits, result.Maximized);
    }

    [Fact]
    public void A_window_snapped_to_the_left_half_reopens_where_it_was_left()
    {
        var area = new Rectangle(0, 0, 1920, 1040);
        // Windows 11 at 100 %: a 7-pixel invisible resize border on the left, right and bottom of the visible frame.
        var snapped = new WindowPlacement(-7, 0, 974, 1047, false);
        var result = WindowSizing.SelectStartup(snapped, [area], area,
            monitor => (WindowSizing.ComputeStartup(96, new Size(16, 39), monitor), new Padding(7, 0, 7, 7)));
        Assert.Equal(snapped.Bounds, result.Layout.StartupBounds);
    }

    [Theory]
    [InlineData(-7, 0, 974, 1040, true)]
    [InlineData(953, 0, 974, 1040, true)]
    [InlineData(0, 0, 974, 1047, true)]
    [InlineData(-7, 0, 1934, 1047, true)]
    [InlineData(-8, 0, 974, 1040, false)]
    [InlineData(954, 0, 974, 1040, false)]
    [InlineData(0, 0, 974, 1048, false)]
    [InlineData(0, -1, 974, 1040, false)]
    public void A_saved_rectangle_may_overhang_the_working_area_by_its_invisible_border_and_no_more(int x, int y, int width, int height, bool fits)
    {
        Assert.Equal(fits, WindowSizing.FitsWorkingArea(new Rectangle(x, y, width, height), new Rectangle(0, 0, 1920, 1040), new Padding(7, 0, 7, 7)));
    }

    [Theory]
    [InlineData(true, 1, 7)]
    [InlineData(false, 1, 7)]
    [InlineData(false, 2, 6)]
    [InlineData(false, null, 0)]
    public void The_invisible_border_is_measured_from_the_visible_frame_or_the_frame_less_the_drawn_border(bool frameAnswers, int? drawnBorder, int expected)
    {
        var window = new Rectangle(-7, 0, 974, 1047);
        Rectangle? visibleFrame = frameAnswers ? Rectangle.FromLTRB(0, 0, 960, 1040) : null;
        Assert.Equal(new Padding(expected, 0, expected, expected), WindowSizing.InvisibleBorder(window, visibleFrame, drawnBorder, new Size(16, 39)));
    }

    [Theory]
    [InlineData(-7, 0, 974, 1047)]
    [InlineData(-9, 0, 978, 1049)]
    [InlineData(2, 0, 956, 1040)]
    public void A_visible_frame_outside_the_non_client_frame_or_equal_to_the_window_is_not_taken_as_measured(int x, int y, int width, int height)
    {
        var window = new Rectangle(-7, 0, 974, 1047);
        Assert.Equal(new Padding(7, 0, 7, 7), WindowSizing.InvisibleBorder(window, new Rectangle(x, y, width, height), 1, new Size(16, 39)));
    }

    [Theory]
    [InlineData(-1, 0, 1000, 800)]
    [InlineData(0, 241, 1000, 800)]
    [InlineData(int.MaxValue, 0, 1000, 800)]
    [InlineData(0, int.MaxValue, 1000, 800)]
    public void A_saved_rectangle_must_fit_wholly_without_coordinate_overflow(int x, int y, int width, int height)
    {
        Assert.False(WindowSizing.FitsWorkingArea(new Rectangle(x, y, width, height), new Rectangle(0, 0, 1920, 1040), Padding.Empty));
    }

    [Fact]
    public void Main_window_dpi_change_preserves_suggested_origin_and_clamps_only_size()
    {
        Exception? failure = null;
        Rectangle expectedFitting = default;
        Rectangle actualFitting = default;
        Rectangle expectedOversized = default;
        Rectangle actualOversized = default;

        var thread = new Thread(() =>
        {
            try
            {
                var host = new WindowHost(_ => { }, new StandInColourMode(), new StandInFileNaming());
                using (var fittingWindowData = new ScratchFolder())
                using (var fittingWindow = new MainWindow(host, HeadlessPage.PageFolder, fittingWindowData.File("WebView2")))
                using (WebView2Teardown.Ending(fittingWindow, fittingWindowData.File("WebView2")))
                {
                    var handle = fittingWindow.Handle;
                    var workingArea = Screen.FromHandle(handle).WorkingArea;
                    var targetDpi = fittingWindow.DeviceDpi == 96 ? 144 : 96;
                    var frame = fittingWindow.Size - fittingWindow.ClientSize;
                    var minOuter = WindowSizing.ComputeMinimumOuterSize(targetDpi, frame, workingArea);

                    var fittingSize = new Size(
                        Math.Min(workingArea.Width, Math.Max(minOuter.Width, 900)),
                        Math.Min(workingArea.Height, Math.Max(minOuter.Height, 640)));
                    var straddlingOrigin = new Point(workingArea.Left - 200, workingArea.Top + 20);
                    var fittingSuggested = new Rectangle(straddlingOrigin, fittingSize);
                    expectedFitting = fittingSuggested;
                    SendEnterSizeMove(handle);
                    SendDpiChanged(handle, targetDpi, fittingSuggested);
                    actualFitting = fittingWindow.Bounds;
                    SendExitSizeMove(handle);
                }

                // Use a fresh window so e.DeviceDpiNew != e.DeviceDpiOld and WinForms executes OnDpiChanged.
                using (var oversizedWindowData = new ScratchFolder())
                using (var oversizedWindow = new MainWindow(host, HeadlessPage.PageFolder, oversizedWindowData.File("WebView2")))
                using (WebView2Teardown.Ending(oversizedWindow, oversizedWindowData.File("WebView2")))
                {
                    var handle = oversizedWindow.Handle;
                    var workingArea = Screen.FromHandle(handle).WorkingArea;
                    var targetDpi = oversizedWindow.DeviceDpi == 96 ? 144 : 96;
                    var straddlingOrigin = new Point(workingArea.Left - 200, workingArea.Top + 20);
                    var oversizedSuggested = new Rectangle(
                        straddlingOrigin,
                        new Size(workingArea.Width + 200, workingArea.Height + 200));
                    expectedOversized = new Rectangle(straddlingOrigin, workingArea.Size);
                    SendEnterSizeMove(handle);
                    SendDpiChanged(handle, targetDpi, oversizedSuggested);
                    actualOversized = oversizedWindow.Bounds;
                    SendExitSizeMove(handle);
                }
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.Equal(expectedFitting.Location, actualFitting.Location);
        Assert.Equal(expectedFitting.Size, actualFitting.Size);
        Assert.Equal(expectedOversized.Location, actualOversized.Location);
        Assert.Equal(expectedOversized.Size, actualOversized.Size);
    }

    [Fact]
    public void Main_window_non_drag_dpi_change_clamps_bounds_inside_working_area()
    {
        Exception? failure = null;
        Rectangle workingArea = default;
        Rectangle actualBounds = default;

        var thread = new Thread(() =>
        {
            try
            {
                var host = new WindowHost(_ => { }, new StandInColourMode(), new StandInFileNaming());
                using var data = new ScratchFolder();
                using var window = new MainWindow(host, HeadlessPage.PageFolder, data.File("WebView2"));
                using var ending = WebView2Teardown.Ending(window, data.File("WebView2"));
                var handle = window.Handle;
                workingArea = Screen.FromHandle(handle).WorkingArea;
                var targetDpi = window.DeviceDpi == 96 ? 144 : 96;
                var offEdgeSuggested = new Rectangle(
                    workingArea.Left + 100,
                    workingArea.Top + 30,
                    workingArea.Width + 200,
                    workingArea.Height + 200);
                SendDpiChanged(handle, targetDpi, offEdgeSuggested);
                actualBounds = window.Bounds;
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.True(workingArea.Contains(actualBounds), $"Non-drag DPI bounds {actualBounds} escaped {workingArea}.");
        Assert.Equal(workingArea, actualBounds);
    }

    private static void SendEnterSizeMove(nint handle)
    {
        const uint wmEnterSizeMove = 0x0231;
        SendMessage(handle, wmEnterSizeMove, 0, 0);
    }

    private static void SendExitSizeMove(nint handle)
    {
        const uint wmExitSizeMove = 0x0232;
        SendMessage(handle, wmExitSizeMove, 0, 0);
    }

    private static void SendDpiChanged(nint handle, int dpi, Rectangle suggested)
    {
        const uint wmDpiChanged = 0x02E0;
        var rect = new NativeRect
        {
            Left = suggested.Left,
            Top = suggested.Top,
            Right = suggested.Right,
            Bottom = suggested.Bottom,
        };
        var lParam = Marshal.AllocHGlobal(Marshal.SizeOf<NativeRect>());
        try
        {
            Marshal.StructureToPtr(rect, lParam, false);
            var wParam = (nint)((dpi << 16) | (dpi & 0xFFFF));
            SendMessage(handle, wmDpiChanged, wParam, lParam);
        }
        finally
        {
            Marshal.FreeHGlobal(lParam);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll", SetLastError = false)]
    private static extern nint SendMessage(nint hWnd, uint msg, nint wParam, nint lParam);
}
