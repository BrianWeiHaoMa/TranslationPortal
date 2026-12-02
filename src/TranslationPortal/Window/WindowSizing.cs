namespace TranslationPortal.Window;

/// <summary>
/// Derives device-pixel window bounds and minimum outer size from the app's CSS-pixel client sizes at any Windows
/// display DPI, clamped inside the current monitor's working area (F2, F3).
/// </summary>
public static class WindowSizing
{
    public const int BaseDpi = 96;

    /// <summary>Minimum CSS-pixel client viewport held across Windows display scales.</summary>
    public static readonly Size MinimumClientCssSize = new(800, 580);

    /// <summary>Target startup CSS-pixel client viewport when the monitor's working area allows it.</summary>
    public static readonly Size TargetStartupClientCssSize = new(1280, 800);

    /// <summary>Converts a CSS-pixel size (96 DPI) to device pixels at <paramref name="dpi"/>, rounding up so the CSS viewport never shrinks below the requested size.</summary>
    public static Size ScaleCssToDevice(Size cssSize, int dpi)
    {
        var effectiveDpi = NormalizeDpi(dpi);
        return new Size(ScaleDimension(cssSize.Width, effectiveDpi), ScaleDimension(cssSize.Height, effectiveDpi));
    }

    /// <summary>Computes the outer minimum window size at <paramref name="dpi"/>, clamped inside <paramref name="workingArea"/>.</summary>
    public static Size ComputeMinimumOuterSize(int dpi, Size nonClientFrame, Rectangle workingArea)
    {
        var minClient = ScaleCssToDevice(MinimumClientCssSize, dpi);
        return ClampToSize(AddFrame(minClient, nonClientFrame), workingArea.Size);
    }

    /// <summary>Computes both the clamped outer minimum size and centered, clamped outer startup bounds for <paramref name="workingArea"/>.</summary>
    public static WindowStartupLayout ComputeStartup(int dpi, Size nonClientFrame, Rectangle workingArea)
    {
        var minimumOuter = ComputeMinimumOuterSize(dpi, nonClientFrame, workingArea);
        var startClient = ScaleCssToDevice(TargetStartupClientCssSize, dpi);
        var startOuter = ClampToSize(AddFrame(startClient, nonClientFrame), workingArea.Size);
        startOuter = new Size(
            Math.Max(startOuter.Width, minimumOuter.Width),
            Math.Max(startOuter.Height, minimumOuter.Height));

        var x = workingArea.X + Math.Max(0, (workingArea.Width - startOuter.Width) / 2);
        var y = workingArea.Y + Math.Max(0, (workingArea.Height - startOuter.Height) / 2);
        return new WindowStartupLayout(minimumOuter, new Rectangle(x, y, startOuter.Width, startOuter.Height));
    }

    /// <summary>Clamps an outer window size to stay at least <paramref name="minimumOuterSize"/> and no larger than <paramref name="workingArea"/>.</summary>
    public static Size ClampOuterSize(Size outerSize, Size minimumOuterSize, Rectangle workingArea)
    {
        var clampedMin = ClampToSize(minimumOuterSize, workingArea.Size);
        var maxWidth = workingArea.Width > 0 ? Math.Max(clampedMin.Width, workingArea.Width) : Math.Max(clampedMin.Width, outerSize.Width);
        var maxHeight = workingArea.Height > 0 ? Math.Max(clampedMin.Height, workingArea.Height) : Math.Max(clampedMin.Height, outerSize.Height);
        return new Size(
            Math.Clamp(outerSize.Width, clampedMin.Width, maxWidth),
            Math.Clamp(outerSize.Height, clampedMin.Height, maxHeight));
    }

    /// <summary>Clamps outer window bounds so the window is at least <paramref name="minimumOuterSize"/> and fits wholly inside <paramref name="workingArea"/>.</summary>
    public static Rectangle ClampBoundsToWorkingArea(Rectangle bounds, Size minimumOuterSize, Rectangle workingArea)
    {
        var size = ClampOuterSize(bounds.Size, minimumOuterSize, workingArea);
        var x = workingArea.Width > 0
            ? Math.Clamp(bounds.X, workingArea.Left, Math.Max(workingArea.Left, workingArea.Right - size.Width))
            : bounds.X;
        var y = workingArea.Height > 0
            ? Math.Clamp(bounds.Y, workingArea.Top, Math.Max(workingArea.Top, workingArea.Bottom - size.Height))
            : bounds.Y;
        return new Rectangle(x, y, size.Width, size.Height);
    }

    private static int NormalizeDpi(int dpi) => dpi > 0 ? dpi : BaseDpi;

    private static int ScaleDimension(int cssPixels, int dpi) =>
        cssPixels <= 0 ? 0 : (int)Math.Ceiling(cssPixels * (double)dpi / BaseDpi);

    private static Size AddFrame(Size clientSize, Size nonClientFrame) =>
        new(clientSize.Width + Math.Max(0, nonClientFrame.Width), clientSize.Height + Math.Max(0, nonClientFrame.Height));

    private static Size ClampToSize(Size size, Size limit)
    {
        var width = limit.Width > 0 ? Math.Min(size.Width, limit.Width) : size.Width;
        var height = limit.Height > 0 ? Math.Min(size.Height, limit.Height) : size.Height;
        return new Size(Math.Max(0, width), Math.Max(0, height));
    }
}

/// <summary>The clamped outer minimum size and startup bounds for <see cref="MainWindow"/>.</summary>
public readonly record struct WindowStartupLayout(Size MinimumOuterSize, Rectangle StartupBounds);
