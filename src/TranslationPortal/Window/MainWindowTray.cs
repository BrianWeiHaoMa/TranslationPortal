using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The window's notification-area icon and its hidden state. Hidden, the window keeps its handle and its page, so
/// hotkeys act and the page acknowledges what is voiced (G11, G18); hidden or minimized, Audio's microphone chooser no
/// longer counts as seen (G33).
/// </summary>
public sealed partial class MainWindow
{
    // A click on the notification area activates the taskbar first: a window deactivated this recently was in front.
    private const long InFrontAtPressMilliseconds = 500;

    private TrayIcon? tray;
    private TrayMenu? trayMenu;
    private long deactivatedAt = long.MinValue / 2;
    private bool inFrontAtPress;
    private bool reportedVisible = true;
    private bool everShown;

    internal TrayIcon? Tray => tray;

    internal TrayMenu? TrayMenu => trayMenu;

    /// <summary>
    /// On the window's thread, before the message loop, for a start at sign-in: the window stays hidden in the notification
    /// area, never flashing on screen or the taskbar, and its page starts now, at the low memory target, so hotkeys act and
    /// the page acknowledges what is voiced before the window is first shown (G11, G18). Audio's microphone chooser counts
    /// as unseen until then (G33).
    /// </summary>
    internal void StartHidden()
    {
        reportedVisible = false;
        host.WindowVisibilityChanged(false);
        _ = StartPage();
    }

    /// <summary>On the window's thread: hides the window to the notification area, its place and state kept for showing again.</summary>
    internal void HideToTray()
    {
        if (!Visible)
        {
            return;
        }

        host.WindowHiddenToTray();
        SavePlacement();
        Hide();
    }

    /// <summary>
    /// On the window's thread: the user closed the window with <c>Keep running when I close the window</c> on. The first
    /// close on this PC asks inside the window when a page can answer, restoring a minimized window to show it; once
    /// answered, or with no page able to answer, it hides immediately.
    /// </summary>
    private void CloseToTray()
    {
        if (host.HoldCloseToTray())
        {
            if (!Visible || WindowState == FormWindowState.Minimized)
            {
                BringForward();
            }

            return;
        }

        HideToTray();
    }

    /// <summary>
    /// On the window's thread: a left click on the icon, as if the window was in front when it was pressed or not.
    /// While <c>Keep running when I close the window</c> is off, a click never hides the window; while it is on, clicking
    /// a visible window in front hides it without asking or writing <c>startup.json</c>.
    /// </summary>
    internal void ToggleFromTray(bool wasInFront)
    {
        if (host.ClosesToTray && wasInFront && Visible && WindowState != FormWindowState.Minimized)
        {
            HideToTray();
        }
        else
        {
            BringForward();
        }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        ReportVisibility();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        deactivatedAt = Environment.TickCount64;
        base.OnDeactivate(e);
    }

    private void StartTray()
    {
        trayMenu = new TrayMenu(host, BringForward);
        tray = new TrayIcon(
            trayMenu.Strip,
            () => inFrontAtPress = host.ClosesToTray
                && (ContainsFocus || Environment.TickCount64 - deactivatedAt < InFrontAtPressMilliseconds),
            () => ToggleFromTray(inFrontAtPress),
            BringForward);
        host.TrayViewShown += ShowInTray;
    }

    private void StopTray()
    {
        host.TrayViewShown -= ShowInTray;
        tray?.Dispose();
        tray = null;
        trayMenu?.Dispose();
        trayMenu = null;
    }

    private void ShowInTray(DirectionsView view)
    {
        tray?.Show(view);
        trayMenu?.Show(view);
    }

    // Seen means shown and not minimized; the page's memory target follows whether it is shown at all. Before its first
    // showing the window is being laid out, and Directions keeps its own start, seen.
    private void ReportVisibility()
    {
        everShown |= Visible;
        if (!everShown)
        {
            return;
        }

        var visible = Visible && WindowState != FormWindowState.Minimized;
        if (visible != reportedVisible)
        {
            reportedVisible = visible;
            host.WindowVisibilityChanged(visible);
        }

        ApplyMemoryTarget();
    }
}
