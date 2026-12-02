using System.Drawing;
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
                using var window = new MainWindow(host, HeadlessPage.PageFolder, Path.GetTempPath());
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
}
