using System.Diagnostics;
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
public sealed class MainWindow : Form
{
    private WebView2 control = new() { Dock = DockStyle.Fill };
    private readonly WindowHost host;
    private readonly string pageFolder;
    private readonly string dataFolder;

    /// <param name="pageFolder">The app folder's page files.</param>
    /// <param name="dataFolder">WebView2's own data folder (Foundations: Storage).</param>
    public MainWindow(WindowHost host, string pageFolder, string dataFolder)
    {
        this.host = host;
        this.pageFolder = pageFolder;
        this.dataFolder = dataFolder;
        Text = "TranslationPortal";
        ClientSize = new Size(1280, 800);
        MinimumSize = new Size(800, 560);
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(control);
        Load += async (_, _) => await ShowPage();
    }

    /// <summary>The control could not be made or the page not shown; the words say why, for the user.</summary>
    public event Action<string>? Failed;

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
            WindowState = FormWindowState.Normal;
        }

        Show();
        // Raising it to the top and back puts it in front of other windows even where Windows keeps the focus away.
        TopMost = true;
        TopMost = false;
        Activate();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        host.DisconnectPage();
        base.OnFormClosed(e);
    }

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
            core.Settings.IsGeneralAutofillEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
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
            core.Navigate(WindowNavigation.PageAddress.AbsoluteUri);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Failed?.Invoke($"TranslationPortal could not show its window: {e.Message}");
        }
    }

    // The page's process failing loses what it showed: the host has it loaded again and, once it says so, Directions sends
    // it everything again (G18).
    private void PageFailed(CoreWebView2 core, CoreWebView2ProcessFailedKind kind) => host.PageFailed(() =>
    {
        if (kind != CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            core.Navigate(WindowNavigation.PageAddress.AbsoluteUri);
            return;
        }

        // The browser's process took every process of the control with it: only a new control shows the page again.
        host.DisconnectPage();
        Controls.Remove(control);
        control.Dispose();
        control = new WebView2 { Dock = DockStyle.Fill };
        Controls.Add(control);
        _ = ShowPage();
    });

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

    // A web address the page offers goes to the user's own browser; anything else goes nowhere.
    private static void OpenInBrowser(string address)
    {
        if (WindowNavigation.OpensInBrowser(address))
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();
        }
    }
}
