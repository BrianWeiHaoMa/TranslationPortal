namespace TranslationPortal.Window;

/// <summary>
/// Derives device-pixel window bounds and minimum outer size from the app's CSS-pixel client sizes at any Windows
/// display DPI and text size, clamped inside the current monitor's working area (F2, F3). The page is zoomed by the text
/// size's factor, so the client sizes grow by it too and the page keeps its CSS-pixel room wherever the monitor allows.
/// </summary>
public static class WindowSizing
{
    public const int BaseDpi = 96;

    /// <summary>Minimum CSS-pixel client viewport held across Windows display scales.</summary>
    public static readonly Size MinimumClientCssSize = new(800, 580);

    /// <summary>Target startup CSS-pixel client viewport when the monitor's working area allows it.</summary>
    public static readonly Size TargetStartupClientCssSize = new(1280, 800);

    /// <summary>
    /// Converts a CSS-pixel size (96 DPI) to device pixels at <paramref name="dpi"/> with the page zoomed by
    /// <paramref name="textScale"/>, rounding up so the CSS viewport never shrinks below the requested size.
    /// </summary>
    public static Size ScaleCssToDevice(Size cssSize, int dpi, double textScale = 1.0)
    {
        var effectiveDpi = NormalizeDpi(dpi);
        var scale = NormalizeTextScale(textScale);
        return new Size(ScaleDimension(cssSize.Width, effectiveDpi, scale), ScaleDimension(cssSize.Height, effectiveDpi, scale));
    }

    /// <summary>Computes the outer minimum window size at <paramref name="dpi"/> and <paramref name="textScale"/>, clamped inside <paramref name="workingArea"/>.</summary>
    public static Size ComputeMinimumOuterSize(int dpi, Size nonClientFrame, Rectangle workingArea, double textScale = 1.0)
    {
        var minClient = ScaleCssToDevice(MinimumClientCssSize, dpi, textScale);
        return ClampToSize(AddFrame(minClient, nonClientFrame), workingArea.Size);
    }

    /// <summary>Computes both the clamped outer minimum size and centered, clamped outer startup bounds for <paramref name="workingArea"/>.</summary>
    public static WindowStartupLayout ComputeStartup(int dpi, Size nonClientFrame, Rectangle workingArea, double textScale = 1.0)
    {
        var minimumOuter = ComputeMinimumOuterSize(dpi, nonClientFrame, workingArea, textScale);
        var startClient = ScaleCssToDevice(TargetStartupClientCssSize, dpi, textScale);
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

    /// <summary>
    /// Preserves the OS-suggested origin during a DPI change while clamping only the outer size to stay between
    /// <paramref name="minimumOuterSize"/> and <paramref name="workingArea"/>, so a cross-monitor drag does not snap
    /// away from the pointer or bounce back across the monitor boundary.
    /// </summary>
    public static Rectangle ClampDpiChangedBounds(Rectangle suggestedBounds, Size minimumOuterSize, Rectangle workingArea)
    {
        var size = ClampOuterSize(suggestedBounds.Size, minimumOuterSize, workingArea);
        return new Rectangle(suggestedBounds.Location, size);
    }

    /// <summary>
    /// Chooses which monitor working area governs a DPI change: outside a pointer drag the monitor matching the
    /// suggested rectangle governs; during a pointer drag, whichever of the suggested monitor or pointer monitor moved
    /// off <paramref name="previousWorkingArea"/> is the destination, handling both drags where the pointer crosses
    /// first and drags where the window's majority crosses first.
    /// </summary>
    public static Rectangle SelectDpiChangeWorkingArea(
        bool isPointerDrag,
        Rectangle previousWorkingArea,
        Rectangle pointerMonitorWorkingArea,
        Rectangle suggestedMonitorWorkingArea)
    {
        if (!isPointerDrag)
        {
            return suggestedMonitorWorkingArea;
        }

        if (!previousWorkingArea.IsEmpty)
        {
            if (suggestedMonitorWorkingArea != previousWorkingArea)
            {
                return suggestedMonitorWorkingArea;
            }

            if (pointerMonitorWorkingArea != previousWorkingArea)
            {
                return pointerMonitorWorkingArea;
            }
        }

        return pointerMonitorWorkingArea;
    }

    private static int NormalizeDpi(int dpi) => dpi > 0 ? dpi : BaseDpi;

    private static double NormalizeTextScale(double textScale) => double.IsFinite(textScale) && textScale > 0 ? textScale : 1.0;

    // Rectangle.Contains adds in Int32. A malformed coordinate near Int32.MaxValue can wrap onto the display.
    // The invisible border lies outside the visible frame, so a window snapped to a half or stretched to full height
    // overhangs its working area by exactly that border and still fits.
    internal static bool FitsWorkingArea(Rectangle bounds, Rectangle area, Padding invisibleBorder) =>
        bounds.Width > 0 && bounds.Height > 0
        && (long)bounds.X + invisibleBorder.Left >= area.X
        && (long)bounds.Y + invisibleBorder.Top >= area.Y
        && (long)bounds.X + bounds.Width - invisibleBorder.Right <= (long)area.X + area.Width
        && (long)bounds.Y + bounds.Height - invisibleBorder.Bottom <= (long)area.Y + area.Height;

    /// <summary>
    /// The invisible resize border between a window's outer rectangle and its visible frame ("the Window Rect now may
    /// include invisible resize borders", GetWindowRect): measured from DWM's visible frame when that lies inside the
    /// non-client frame and differs from the window, otherwise the non-client frame's side, which is also its bottom,
    /// less the border DWM draws, otherwise none, since a frame without DWM is drawn whole.
    /// </summary>
    internal static Padding InvisibleBorder(Rectangle window, Rectangle? visibleFrame, int? drawnBorder, Size nonClientFrame)
    {
        var side = Math.Max(0, nonClientFrame.Width / 2);
        if (visibleFrame is { } frame)
        {
            var measured = new Padding(frame.Left - window.Left, frame.Top - window.Top, window.Right - frame.Right, window.Bottom - frame.Bottom);
            if (measured != Padding.Empty && measured is { Left: >= 0, Top: >= 0, Right: >= 0, Bottom: >= 0 }
                && Math.Max(Math.Max(measured.Left, measured.Top), Math.Max(measured.Right, measured.Bottom)) <= side)
            {
                return measured;
            }
        }
        if (drawnBorder is >= 0 and var drawn)
        {
            var inset = Math.Max(0, side - drawn);
            return new Padding(inset, 0, inset, inset);
        }
        return Padding.Empty;
    }

    internal static (WindowStartupLayout Layout, Rectangle Area, bool Maximized) SelectStartup(
        WindowPlacement? saved, IEnumerable<Rectangle> workingAreas, Rectangle cursorArea,
        Func<Rectangle, (WindowStartupLayout Layout, Padding InvisibleBorder)> measure)
    {
        if (saved is not null)
        {
            foreach (var area in workingAreas)
            {
                // Measuring moves the hidden window onto the monitor; only one the saved rectangle touches can hold it.
                if (!area.IntersectsWith(saved.Bounds))
                {
                    continue;
                }
                var (layout, invisibleBorder) = measure(area);
                if (!FitsWorkingArea(saved.Bounds, area, invisibleBorder))
                {
                    continue;
                }
                if (saved.Width >= layout.MinimumOuterSize.Width && saved.Height >= layout.MinimumOuterSize.Height)
                {
                    return (layout with { StartupBounds = saved.Bounds }, area, saved.Maximized);
                }
                if (area == cursorArea)
                {
                    return (layout, area, false);
                }
            }
        }
        return (measure(cursorArea).Layout, cursorArea, false);
    }

    private static int ScaleDimension(int cssPixels, int dpi, double textScale) =>
        cssPixels <= 0 ? 0 : (int)Math.Ceiling(cssPixels * (double)dpi * textScale / BaseDpi);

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
