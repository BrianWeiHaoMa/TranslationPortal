using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace TranslationPortal.Window;

/// <summary>
/// The app's own window: one WebView2 control showing the page from the app folder (F3, Foundations: Window). This is
/// the only code that names the control; it only carries messages between the control and <see cref="WindowHost"/>,
/// so everything the page is sent or asks is decided in the host. A window that cannot make its control says so
/// through <see cref="Failed"/>.
/// </summary>
public sealed partial class MainWindow : Form
{
    private const int WmSysCommand = 0x0112;
    private const int ScClose = 0xF060;

    private WebView2 control;
    private readonly WindowHost host;
    private readonly string pageFolder;
    private readonly string dataFolder;
    private readonly Icon appIcon;
    private readonly Action<nint, bool> setTitleBarDarkMode;
    private int lastMinimumDpi;
    private Rectangle lastMinimumWorkingArea;
    private bool inSizeMove;
    private readonly WindowPlacementFile? placementFile;
    private FormWindowState lastVisibleState;
    private Rectangle normalBounds;
    private bool measuringStartup;
    private bool startupApplied;
    private bool maximizeOnFirstShow;
    private bool pageFailed;
    private bool closingByCommand;
    private Task? pageStarted;

    /// <param name="pageFolder">The app folder's page files.</param>
    /// <param name="dataFolder">WebView2's own data folder (Foundations: Storage).</param>
    public MainWindow(WindowHost host, string pageFolder, string dataFolder)
        : this(host, pageFolder, dataFolder, null)
    {
    }

    internal MainWindow(WindowHost host, string pageFolder, string dataFolder, Action<nint, bool>? setTitleBarDarkMode,
        string? placementFolder = null)
    {
        this.host = host;
        this.pageFolder = pageFolder;
        this.dataFolder = dataFolder;
        placementFile = placementFolder is null ? null : new WindowPlacementFile(placementFolder);
        this.setTitleBarDarkMode = setTitleBarDarkMode ?? ((hwnd, dark) => WindowChrome.TrySetTitleBarDarkMode(hwnd, dark));
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(WindowSizing.BaseDpi, WindowSizing.BaseDpi);
        Text = host.Quit.Title;
        appIcon = WindowChrome.LoadAppIcon();
        Icon = appIcon;
        ClientSize = WindowSizing.TargetStartupClientCssSize;
        StartPosition = FormStartPosition.Manual;
        control = CreateWebView(host.IsDarkTheme, host.TextSizeFactor);
        Controls.Add(control);
        host.ThemeChanged += ApplyTheme;
        host.TextSizeChanged += ApplyTextSize;
        host.Quit.TitleChanged += ShowTitle;
        host.Quit.ShowIn(() => WindowState = FormWindowState.Minimized, Close);
        host.CloseToTrayQuestion.ShowIn(HideToTray);
        ApplyTheme(host.IsDarkTheme);
        StartTray();
        Load += async (_, _) => await StartPage();
    }

    /// <summary>The control could not be made or the page not shown; the words say why, for the user.</summary>
    public event Action<string>? Failed;

    /// <summary>
    /// Finishes once every page startup settles, the first and each after the browser's process exited, so disposal checks
    /// can wait before clearing its data folder.
    /// </summary>
    internal Task PageStarted => pageStarted ?? Task.CompletedTask;

    /// <summary>Queues <paramref name="action"/> to the window's thread and returns at once; dropped once the window is gone.</summary>
    public void Post(Action action)
    {
        try
        {
            BeginInvoke(action);
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
        {
            // The window is closing or gone: nobody is left to show anything to.
        }
    }

    /// <summary>On the window's thread: shows the window in front, restored if it was minimized (G22).</summary>
    public void BringForward()
    {
        if (WindowState == FormWindowState.Minimized)
        {
            var previousBounds = normalBounds;
            WindowState = lastVisibleState;
            var previousArea = Screen.FromRectangle(previousBounds).WorkingArea;
            // The border is measured where the window now is; on a monitor at another scale it has another width.
            var invisibleBorder = Screen.FromHandle(Handle).WorkingArea == previousArea ? InvisibleBorder() : Padding.Empty;
            if (WindowState == FormWindowState.Normal && WindowSizing.FitsWorkingArea(previousBounds, previousArea, invisibleBorder))
            {
                Bounds = previousBounds;
            }
        }

        Show();
        // Raising it to the top and back puts it in front of other windows even where Windows keeps the focus away.
        TopMost = true;
        TopMost = false;
        Activate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyTheme(host.IsDarkTheme);
        if (!startupApplied)
        {
            ApplyStartupLayout();
            startupApplied = true;
        }
    }

    protected override void SetVisibleCore(bool value)
    {
        if (value)
        {
            // RunningParts attaches WindowTheme after Handle creation and before Application.Run shows the form:
            // re-apply synchronously before Windows paints the title bar and background for the first time.
            ApplyTheme(host.IsDarkTheme);
            if (maximizeOnFirstShow)
            {
                maximizeOnFirstShow = false;
                WindowState = lastVisibleState = FormWindowState.Maximized;
            }
        }

        base.SetVisibleCore(value);
    }

    protected override void OnResizeBegin(EventArgs e)
    {
        inSizeMove = true;
        base.OnResizeBegin(e);
    }

    protected override void OnMove(EventArgs e)
    {
        base.OnMove(e);
        RememberNormalBounds();
        if (!inSizeMove && !measuringStartup)
        {
            RefreshMinimumSizeForCurrentMonitor();
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RememberNormalBounds();
        if (WindowState != FormWindowState.Minimized)
        {
            lastVisibleState = WindowState;
        }

        ReportVisibility();
        FitAfterRestore();
    }

    private void RememberNormalBounds()
    {
        if (startupApplied && WindowState == FormWindowState.Normal)
        {
            normalBounds = Bounds;
        }
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        inSizeMove = false;
        base.OnResizeEnd(e);
        RefreshMinimumSizeForCurrentMonitor();
    }

    // Title-bar Close, Alt+F4 and the taskbar's Close window arrive as SC_CLOSE; since Windows 8.1 so does Task Manager's
    // End task, which no window can tell apart (CloseReason docs). Once a close was held, WinForms goes on reporting
    // UserClosing for any later close, a raw WM_CLOSE's included, so only a close inside this command is the user's.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg != WmSysCommand || ((int)m.WParam & 0xFFF0) != ScClose)
        {
            base.WndProc(ref m);
            return;
        }

        closingByCommand = true;
        try
        {
            base.WndProc(ref m);
        }
        finally
        {
            closingByCommand = false;
        }
    }

    // Only the user's own close asks first, or hides with Keep running when I close the window on: Windows ending the
    // session, a raw WM_CLOSE, or the app itself is never held up.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        var reason = e.CloseReason == CloseReason.UserClosing && !closingByCommand ? CloseReason.None : e.CloseReason;
        if (!e.Cancel && reason == CloseReason.UserClosing && host.ClosesToTray)
        {
            // Keep running when I close the window: the first close on this PC asks inside the window when a page can
            // answer; once answered, or with no page able to answer, it hides and whatever runs goes on running.
            e.Cancel = true;
            CloseToTray();
        }
        else if (!e.Cancel && host.HoldClose(reason))
        {
            e.Cancel = true;
            // A close from the taskbar reaches a minimized window, and the question it asks or shows again is inside it.
            if (WindowState == FormWindowState.Minimized)
            {
                BringForward();
            }
        }

        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        SavePlacement();
        StopTray();
        host.ThemeChanged -= ApplyTheme;
        host.TextSizeChanged -= ApplyTextSize;
        host.Quit.TitleChanged -= ShowTitle;
        host.DisconnectPage();
        base.OnFormClosed(e);
    }

    // A window never shown (a start at sign-in quit from the tray, or Windows ending the session first) still holds only its
    // hidden layout, a maximized record's deferred and a record that did not fit the monitors replaced: the saved one stands.
    private void SavePlacement()
    {
        if (everShown && !pageFailed && placementFile is not null)
        {
            var bounds = WindowState == FormWindowState.Normal ? Bounds : normalBounds;
            var maximized = WindowState == FormWindowState.Minimized
                ? lastVisibleState == FormWindowState.Maximized : WindowState == FormWindowState.Maximized;
            placementFile.Write(new WindowPlacement(bounds.X, bounds.Y, bounds.Width, bounds.Height, maximized));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopTray();
            host.ThemeChanged -= ApplyTheme;
            host.TextSizeChanged -= ApplyTextSize;
            host.Quit.TitleChanged -= ShowTitle;
            appIcon.Dispose();
        }

        base.Dispose(disposing);
    }

    // Once per window: a hidden start begins it before the first show, whose Load must not make the control again.
    private Task StartPage() => pageStarted ??= ShowPage();

    private async Task ShowPage()
    {
        try
        {
            // The G2, N3 entry and S9: no crash data to Microsoft, no autofill, no password saving.
            var options = new CoreWebView2EnvironmentOptions { IsCustomCrashReportingEnabled = true };
            var environment = await CoreWebView2Environment.CreateAsync(null, dataFolder, options);
            DeleteFailureReports(environment.FailureReportFolderPath);
            await control.EnsureCoreWebView2Async(environment);
            var core = control.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            // Only the saved text size zooms the page: Ctrl + wheel or Ctrl + +/- would shrink it below the window's
            // minimum unsaved. Browser accelerator keys stay on, so Ctrl + F still finds on the page.
            core.Settings.IsZoomControlEnabled = false;
            core.ContextMenuRequested += (_, args) => FilterContextMenu(args.MenuItems);
            // A new control, the first or one made after the browser's process exited, starts at the default target.
            ApplyMemoryTarget();
            core.SetVirtualHostNameToFolderMapping(WindowNavigation.PageHost, pageFolder, CoreWebView2HostResourceAccessKind.Deny);
            core.NavigationStarting += (_, args) => KeepToPage(args.Uri, () => args.Cancel = true);
            core.FrameNavigationStarting += (_, args) => KeepToPage(args.Uri, () => args.Cancel = true);
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                OpenInBrowser(args.Uri);
            };
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (_, args) =>
            {
                if (!WindowNavigation.IsPageFile(args.Request.Uri))
                {
                    args.Response = environment.CreateWebResourceResponse(null, 403, "Forbidden", "");
                }
            };
            core.WebMessageReceived += (_, args) => host.Receive(args.WebMessageAsJson);
            core.ProcessFailed += (_, args) =>
            {
                DeleteFailureReports(environment.FailureReportFolderPath);
                PageFailed(core, args.ProcessFailedKind);
            };
            host.ConnectPage(text => SendToPage(core, text));
            core.Navigate(WindowNavigation.PageAddressForTheme(host.IsDarkTheme).AbsoluteUri);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            pageFailed = true;
            Failed?.Invoke($"TranslationPortal could not show its window: {e.Message}");
        }
    }

    // The page's process failing loses what it showed: the host has it loaded again and, once it says so, Directions sends
    // it everything again (G18).
    private void PageFailed(CoreWebView2 core, CoreWebView2ProcessFailedKind kind)
    {
        if (kind != CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            host.PageFailed(() =>
            {
                control.ZoomFactor = host.TextSizeFactor;
                core.Navigate(WindowNavigation.PageAddressForTheme(host.IsDarkTheme).AbsoluteUri);
            });
            return;
        }

        // The browser's process took every process of the control with it: only a new control shows the page again.
        HandleBrowserProcessExited(() => pageStarted = Task.WhenAll(PageStarted, ShowPage()));
    }

    internal void HandleBrowserProcessExited(Action? loadAgain = null) => host.PageFailed(() =>
    {
        host.DisconnectPage();
        Controls.Remove(control);
        control.Dispose();
        control = CreateWebView(host.IsDarkTheme, host.TextSizeFactor);
        Controls.Add(control);
        loadAgain?.Invoke();
    });

    // Hidden in the notification area the page keeps running, never suspended, so hotkey utterances still get its
    // acknowledgment (G18); it only asks the browser to hold less memory until shown again.
    private void ApplyMemoryTarget()
    {
        try
        {
            if (control.CoreWebView2 is { } core)
            {
                core.MemoryUsageTargetLevel = Visible ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or COMException)
        {
            // The control's processes are failing or gone: the control made after them applies the target again.
        }
    }

    private void ShowTitle(string title)
    {
        if (!IsDisposed)
        {
            Text = title;
        }
    }

    private void ApplyTheme(bool dark)
    {
        if (IsDisposed)
        {
            return;
        }

        var background = WindowChrome.BackgroundColor(dark);
        BackColor = background;
        control.BackColor = background;
        control.DefaultBackgroundColor = background;
        if (IsHandleCreated)
        {
            setTitleBarDarkMode(Handle, dark);
        }
    }

    // The control keeps the zoom factor it is made with and gives it to its CoreWebView2 once that exists.
    private static WebView2 CreateWebView(bool dark, double zoom)
    {
        var background = WindowChrome.BackgroundColor(dark);
        var webView = new WebView2
        {
            Dock = DockStyle.Fill,
            BackColor = background,
            DefaultBackgroundColor = background,
            ZoomFactor = zoom,
        };
        webView.KeyDown += SuppressBrowserKeys;
        return webView;
    }

    // A size saved while running: the page zooms, and the window's minimum follows it.
    private void ApplyTextSize(double factor)
    {
        if (IsDisposed)
        {
            return;
        }

        control.ZoomFactor = factor;
        FitToTextSize();
    }

    // A crashed process of the control can leave a dump of its memory, which holds the transcript's text, in the failure
    // report folder (WebView2 SDK 1.0.4314.35: "Most crashes will generate dumps" there); nothing captured is kept (N3).
    // A dump still being written is left for the next failure or start.
    private static void DeleteFailureReports(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    // A message reaching the control as its processes fail is lost, as one sent while no page listens is: the page loaded
    // again is sent everything again (G18).
    private static void SendToPage(CoreWebView2 core, string text)
    {
        try
        {
            core.PostWebMessageAsJson(text);
        }
        catch (Exception e) when (e is InvalidOperationException or COMException)
        {
        }
    }

    private static void KeepToPage(string address, Action refuse)
    {
        if (!WindowNavigation.IsPageFile(address))
        {
            refuse();
            OpenInBrowser(address);
        }
    }

    private static void FilterContextMenu(IList<CoreWebView2ContextMenuItem> items) =>
        FilterContextMenuItems(
            items,
            item => item.Name,
            item => item.Kind == CoreWebView2ContextMenuItemKind.Submenu,
            item => item.Kind == CoreWebView2ContextMenuItemKind.Separator,
            item => item.Children);

    // A web address the page offers goes to the user's own browser, outside the engine host's job so closing the app
    // leaves it open; anything else goes nowhere.
    private static void OpenInBrowser(string address)
    {
        if (WindowNavigation.OpensInBrowser(address))
        {
            BrowserOpening.Open(address);
        }
    }
}
