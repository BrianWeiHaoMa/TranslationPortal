using System.Diagnostics;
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
    private readonly WebView2 control = new() { Dock = DockStyle.Fill };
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
            core.ProcessFailed += (_, args) => PageFailed(core, args.ProcessFailedKind);
            host.ConnectPage(core.PostWebMessageAsJson);
            core.Navigate(WindowNavigation.PageAddress.AbsoluteUri);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Failed?.Invoke($"TranslationPortal could not show its window: {e.Message}");
        }
    }

    // The page's process failing loses what it showed: it is loaded again and, once it says so, sent everything again.
    private void PageFailed(CoreWebView2 core, CoreWebView2ProcessFailedKind kind)
    {
        host.DisconnectPage();
        if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            Failed?.Invoke("TranslationPortal's window stopped working.");
            return;
        }

        host.ConnectPage(core.PostWebMessageAsJson);
        core.Navigate(WindowNavigation.PageAddress.AbsoluteUri);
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
