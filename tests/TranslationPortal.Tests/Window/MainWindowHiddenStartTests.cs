using TranslationPortal.Audio;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The real window and WebView2 control started hidden, as Windows starts TranslationPortal at sign-in: the page loads
/// and is sent the state while the window has never been shown, so hotkeys and the page's acknowledgments work at once
/// (G11, G18), and the first show later makes no second control. Only where the process has a desktop.
/// </summary>
public sealed class MainWindowHiddenStartTests
{
    [DesktopFact]
    public void A_hidden_start_loads_the_page_unseen_and_a_later_show_keeps_the_one_control()
    {
        using var folder = new ScratchFolder();
        string? failure = null;
        WindowCall.RunOnSta(() => failure = StartHiddenThenShow(folder));
        Assert.Null(failure);
    }

    // Null when the page loaded and showed the state while hidden, the window was never seen until shown, and showing it
    // raised no failure; otherwise what went wrong.
    private static string? StartHiddenThenShow(ScratchFolder folder)
    {
        var clock = new StandInClock();
        var edge = new StandInAudioEdge(clock);
        var settings = SettingsStore.Open(Directory.CreateDirectory(Path.Combine(folder.Path, "settings")).FullName);
        var queued = 0;
        MainWindow? window = null;
        var host = new WindowHost(action =>
        {
            Interlocked.Increment(ref queued);
            window!.Post(action);
        }, new StandInColourMode(), new StandInFileNaming());
        window = new MainWindow(host, HeadlessPage.PageFolder, Path.Combine(folder.Path, "WebView2"));
        using var ending = WebView2Teardown.Ending(window, Path.Combine(folder.Path, "WebView2"));
        _ = window.Handle;
        var parts = RunningParts.Start(
            clock, settings, (_, listener) => AudioRouter.Start(edge, listener),
            (startClock, startSettings, receiver) => HotkeysPart.Start(new StandInKeyboardEdge(), startClock, startSettings, receiver),
            [], host);
        string? outcome = "The page did not load while hidden within 20 seconds.";
        var seenBeforeShow = false;
        DateTime? shownAt = null;
        var reading = false;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        using var context = new System.Windows.Forms.ApplicationContext();
        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        window.Failed += reason =>
        {
            outcome = reason;
            context.ExitThread();
        };
        parts.Directions.Drained().GetAwaiter().GetResult();
        window.StartHidden();
        var sentAtStart = Volatile.Read(ref queued);
        timer.Tick += async (_, _) =>
        {
            seenBeforeShow |= shownAt is null && window.Visible;
            if (DateTime.UtcNow > deadline || DateTime.UtcNow > shownAt?.AddSeconds(3))
            {
                context.ExitThread();
                return;
            }

            // Nothing changes after the start, so another view queued answers the page saying it has loaded.
            if (reading || shownAt is not null || Volatile.Read(ref queued) <= sentAtStart)
            {
                return;
            }

            reading = true;
            var control = window.Controls.OfType<Microsoft.Web.WebView2.WinForms.WebView2>().Single();
            var text = await control.ExecuteScriptAsync("document.getElementById('engine-name').textContent");
            reading = false;
            if (text == "\"Local engine\"")
            {
                outcome = seenBeforeShow ? "The window was seen before it was shown." : null;
                shownAt = DateTime.UtcNow;
                window.Show();
            }
        };
        timer.Start();
        try
        {
            System.Windows.Forms.Application.Run(context);
        }
        finally
        {
            parts.Shutdown();
            window.Dispose();
        }

        return outcome;
    }
}
