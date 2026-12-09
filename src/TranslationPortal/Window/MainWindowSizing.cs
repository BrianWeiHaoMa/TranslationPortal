namespace TranslationPortal.Window;

// The window's size and place: startup layout, saved placement, and the minimum size across monitors and DPI (F2, F3).
public sealed partial class MainWindow
{
    private bool fitOnRestore;

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        if (measuringStartup)
        {
            base.OnDpiChanged(e);
            return;
        }

        var pointerPosition = Cursor.Position;
        var workingArea = WindowSizing.SelectDpiChangeWorkingArea(
            inSizeMove && Control.MouseButtons != MouseButtons.None,
            lastMinimumWorkingArea,
            Screen.FromPoint(pointerPosition).WorkingArea,
            Screen.FromRectangle(e.SuggestedRectangle).WorkingArea);
        // Clear the prior DPI's minimum before WinForms applies the suggested rectangle so moving to a lower-DPI monitor can shrink.
        MinimumSize = Size.Empty;
        base.OnDpiChanged(e);
        var frame = NonClientFrame();
        var minimumOuter = WindowSizing.ComputeMinimumOuterSize(e.DeviceDpiNew, frame, workingArea, host.TextSizeFactor);
        lastMinimumDpi = e.DeviceDpiNew;
        lastMinimumWorkingArea = workingArea;
        MinimumSize = minimumOuter;
        if (WindowState == FormWindowState.Normal)
        {
            if (inSizeMove)
            {
                // Keep the OS-suggested origin during a cross-monitor drag so the window never snaps away from the pointer or oscillates.
                var clampedBounds = WindowSizing.ClampDpiChangedBounds(Bounds, minimumOuter, workingArea);
                if (Size != clampedBounds.Size)
                {
                    Size = clampedBounds.Size;
                }
            }
            else
            {
                // Outside a drag (e.g., Windows display scale change), keep the resized window wholly inside the monitor working area.
                var clampedBounds = WindowSizing.ClampBoundsToWorkingArea(Bounds, minimumOuter, workingArea);
                if (Bounds != clampedBounds)
                {
                    Bounds = clampedBounds;
                }
            }
        }
    }

    private void ApplyStartupLayout()
    {
        var cursorArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        var saved = placementFile?.Read();
        measuringStartup = true;
        try
        {
            var (layout, area, maximized) = WindowSizing.SelectStartup(saved, Screen.AllScreens.Select(s => s.WorkingArea), cursorArea, MeasureStartup);
            lastMinimumDpi = DeviceDpi;
            lastMinimumWorkingArea = area;
            Bounds = layout.StartupBounds;
            MinimumSize = layout.MinimumOuterSize;
            normalBounds = Bounds;
            // Handle creation finishes by synchronizing WindowState with the still-hidden native window.
            maximizeOnFirstShow = maximized;
        }
        finally
        {
            measuringStartup = false;
        }
    }

    private (WindowStartupLayout Layout, Padding InvisibleBorder) MeasureStartup(Rectangle workingArea)
    {
        MinimumSize = Size.Empty;
        if (Screen.FromHandle(Handle).WorkingArea != workingArea)
        {
            // Put the hidden HWND wholly on the target even if the old display was much larger.
            Bounds = new Rectangle(workingArea.Location, new Size(Math.Min(320, workingArea.Width), Math.Min(240, workingArea.Height)));
        }
        return (WindowSizing.ComputeStartup(DeviceDpi, NonClientFrame(), workingArea, host.TextSizeFactor), InvisibleBorder());
    }

    private void RefreshMinimumSizeForCurrentMonitor()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        // Moving between equal-DPI monitors with different working areas does not fire WM_DPICHANGED, and WinForms
        // can also constrain MinimumSize while straddling during OnDpiChanged; re-apply whenever the stored value differs.
        var dpi = DeviceDpi;
        var workingArea = Screen.FromHandle(Handle).WorkingArea;
        var minimumOuter = WindowSizing.ComputeMinimumOuterSize(dpi, NonClientFrame(), workingArea, host.TextSizeFactor);
        if (dpi == lastMinimumDpi && workingArea == lastMinimumWorkingArea && MinimumSize == minimumOuter)
        {
            return;
        }

        lastMinimumDpi = dpi;
        lastMinimumWorkingArea = workingArea;
        MinimumSize = minimumOuter;
    }

    private Size NonClientFrame()
    {
        var frame = Size - ClientSize;
        return new Size(Math.Max(0, frame.Width), Math.Max(0, frame.Height));
    }

    private Padding InvisibleBorder() => WindowSizing.InvisibleBorder(
        Bounds, WindowChrome.VisibleFrame(Handle), WindowChrome.DrawnBorderThickness(Handle), NonClientFrame());

    // A normal window smaller than the new minimum grows to it inside its monitor, bounds first so the minimum never
    // pushes it past the monitor's edge; a larger one keeps its size and place. A maximized or minimized window's normal
    // rectangle grows now, so the placement saved at close holds the new minimum, and its restore is fitted when it comes.
    private void FitToTextSize()
    {
        if (!IsHandleCreated || !startupApplied)
        {
            return;
        }

        var normal = WindowState == FormWindowState.Normal;
        // A minimized window's outer and client sizes say nothing of its frame: ask Windows for the frame of its style.
        var frame = normal ? NonClientFrame() : SizeFromClientSize(Size.Empty);
        var workingArea = Screen.FromHandle(Handle).WorkingArea;
        var minimumOuter = WindowSizing.ComputeMinimumOuterSize(DeviceDpi, frame, workingArea, host.TextSizeFactor);
        if (normal && (Width < minimumOuter.Width || Height < minimumOuter.Height))
        {
            Bounds = WindowSizing.ClampBoundsToWorkingArea(Bounds, minimumOuter, workingArea);
        }
        else if (!normal)
        {
            var restoreArea = Screen.FromRectangle(normalBounds).WorkingArea;
            var restoreMinimum = WindowSizing.ComputeMinimumOuterSize(DeviceDpi, frame, restoreArea, host.TextSizeFactor);
            if (normalBounds.Width < restoreMinimum.Width || normalBounds.Height < restoreMinimum.Height)
            {
                normalBounds = WindowSizing.ClampBoundsToWorkingArea(normalBounds, restoreMinimum, restoreArea);
            }

            fitOnRestore = true;
        }

        lastMinimumDpi = DeviceDpi;
        lastMinimumWorkingArea = workingArea;
        MinimumSize = minimumOuter;
    }

    // Windows restores a window to the rectangle it kept, which a larger minimum then grows past the monitor's edge.
    private void FitAfterRestore()
    {
        if (!fitOnRestore || WindowState != FormWindowState.Normal)
        {
            return;
        }

        fitOnRestore = false;
        var workingArea = Screen.FromHandle(Handle).WorkingArea;
        var minimumOuter = WindowSizing.ComputeMinimumOuterSize(DeviceDpi, NonClientFrame(), workingArea, host.TextSizeFactor);
        var fitted = WindowSizing.ClampBoundsToWorkingArea(Bounds, minimumOuter, workingArea);
        if (fitted != Bounds)
        {
            Bounds = fitted;
        }
    }
}
