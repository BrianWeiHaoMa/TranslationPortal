using System.Drawing;
using System.Windows.Forms;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The window's sizes at a text size (F2, F3): the page is zoomed by the size's factor, so its minimum and startup client
/// sizes grow by that factor beside the display's, and never past the monitor's working area.
/// </summary>
public sealed class TextSizeWindowSizingTests
{
    private static readonly Rectangle Spacious = new(0, 0, 7680, 4320);
    private static readonly Size Frame = new(16, 39);

    [Theory]
    [InlineData(96, 1.0, 800, 580)]
    [InlineData(96, 1.25, 1000, 725)]
    [InlineData(96, 1.5, 1200, 870)]
    [InlineData(144, 1.0, 1200, 870)]
    [InlineData(144, 1.25, 1500, 1088)]
    [InlineData(144, 1.5, 1800, 1305)]
    public void The_minimum_client_keeps_800_by_580_css_pixels_at_every_scale_and_text_size(int dpi, double factor, int width, int height)
    {
        var minimum = WindowSizing.ComputeMinimumOuterSize(dpi, Frame, Spacious, factor);

        Assert.Equal(new Size(width, height), minimum - Frame);
        // The CSS viewport the zoomed page gets is never below the standard minimum where the monitor has room.
        Assert.True((minimum.Width - Frame.Width) / (dpi / 96.0 * factor) >= 800);
        Assert.True((minimum.Height - Frame.Height) / (dpi / 96.0 * factor) >= 580);
    }

    [Theory]
    [InlineData(96, 1.0)]
    [InlineData(96, 1.25)]
    [InlineData(96, 1.5)]
    [InlineData(144, 1.0)]
    [InlineData(144, 1.25)]
    [InlineData(144, 1.5)]
    public void On_a_full_hd_monitor_the_scaled_minimum_and_startup_stay_inside_its_working_area(int dpi, double factor)
    {
        var workingArea = new Rectangle(0, 0, 1920, 1032);

        var layout = WindowSizing.ComputeStartup(dpi, Frame, workingArea, factor);

        Assert.True(layout.MinimumOuterSize.Width <= workingArea.Width && layout.MinimumOuterSize.Height <= workingArea.Height);
        Assert.True(workingArea.Contains(layout.StartupBounds));
        Assert.True(layout.StartupBounds.Width >= layout.MinimumOuterSize.Width && layout.StartupBounds.Height >= layout.MinimumOuterSize.Height);
        var unclamped = WindowSizing.ScaleCssToDevice(WindowSizing.MinimumClientCssSize, dpi, factor) + Frame;
        Assert.Equal(Math.Min(unclamped.Width, 1920), layout.MinimumOuterSize.Width);
        Assert.Equal(Math.Min(unclamped.Height, 1032), layout.MinimumOuterSize.Height);
    }

    [Fact]
    public void The_startup_target_grows_by_the_text_size_where_the_monitor_allows()
    {
        var at100 = WindowSizing.ComputeStartup(96, Frame, Spacious, 1.0);
        var at150 = WindowSizing.ComputeStartup(96, Frame, Spacious, 1.5);

        Assert.Equal(new Size(1280, 800), at100.StartupBounds.Size - Frame);
        Assert.Equal(new Size(1920, 1200), at150.StartupBounds.Size - Frame);
        Assert.Equal(WindowSizing.ComputeStartup(96, Frame, Spacious), at100);
    }

    [Fact]
    public void A_saved_placement_too_small_for_the_saved_text_size_is_not_restored()
    {
        var workingArea = new Rectangle(0, 0, 2560, 1400);
        var savedAt100 = new WindowPlacement(100, 100, 900, 700, false);

        var (atStandard, _, _) = WindowSizing.SelectStartup(savedAt100, [workingArea], workingArea, area => Measure(area, 1.0));
        var (atLargest, _, _) = WindowSizing.SelectStartup(savedAt100, [workingArea], workingArea, area => Measure(area, 1.5));

        Assert.Equal(savedAt100.Bounds, atStandard.StartupBounds);
        Assert.NotEqual(savedAt100.Bounds, atLargest.StartupBounds);
        Assert.Equal(WindowSizing.ComputeStartup(96, Frame, workingArea, 1.5), atLargest);
    }

    [Fact]
    public void Growing_to_a_larger_text_size_keeps_the_window_inside_its_monitor()
    {
        var workingArea = new Rectangle(0, 0, 1920, 1032);
        var nearTheEdge = new Rectangle(1000, 400, 816, 619);
        var minimum = WindowSizing.ComputeMinimumOuterSize(96, Frame, workingArea, 1.5);

        var grown = WindowSizing.ClampBoundsToWorkingArea(nearTheEdge, minimum, workingArea);

        Assert.Equal(minimum, grown.Size);
        Assert.True(workingArea.Contains(grown));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_factor_that_is_no_size_counts_as_the_standard_size(double factor) =>
        Assert.Equal(WindowSizing.ComputeMinimumOuterSize(144, Frame, Spacious), WindowSizing.ComputeMinimumOuterSize(144, Frame, Spacious, factor));

    private static (WindowStartupLayout Layout, Padding InvisibleBorder) Measure(Rectangle area, double factor) =>
        (WindowSizing.ComputeStartup(96, Frame, area, factor), Padding.Empty);
}
