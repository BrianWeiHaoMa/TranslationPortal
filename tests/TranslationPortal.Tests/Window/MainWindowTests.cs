using TranslationPortal.Audio;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The real window and WebView2 control, over the app's composition on stand-ins: the page loads from the app folder,
/// says so, and is sent the state (F3, Composition Window). Only where the process has a desktop.
/// </summary>
public sealed class MainWindowTests
{
    [DesktopFact]
    public void The_window_shows_the_page_which_says_it_has_loaded_and_shows_the_state_it_was_sent()
    {
        using var folder = new ScratchFolder();
        Exception? failure = null;
        string? shown = null;
        var thread = new Thread(() =>
        {
            try
            {
                shown = ShowAndReadThePage(folder);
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
        // What the page shows comes only from the host's messages: the engine's name is in none of its files.
        Assert.Equal("\"Local engine\"", shown);
    }

    /// <summary>Shows the window, waits for the page to say it has loaded, and returns what it shows as the engine (JSON text).</summary>
    private static string? ShowAndReadThePage(ScratchFolder folder)
    {
        var clock = new StandInClock();
        var edge = new StandInAudioEdge(clock);
        var keyboard = new StandInKeyboardEdge();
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
            clock,
            settings,
            (_, listener) => AudioRouter.Start(edge, listener),
            (startClock, startSettings, receiver) => HotkeysPart.Start(keyboard, startClock, startSettings, receiver),
            [],
            host);
        string? failed = null;
        string? shown = null;
        var reading = false;
        var sentAtStart = 0;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        using var timer = new System.Windows.Forms.Timer { Interval = 100 };
        window.Failed += reason =>
        {
            failed = reason;
            window.Close();
        };
        window.Shown += (_, _) =>
        {
            parts.Directions.Drained().GetAwaiter().GetResult();
            sentAtStart = Volatile.Read(ref queued);
            timer.Start();
        };
        // Nothing changes after the start, so another view queued answers the page saying it has loaded; once the
        // window's thread has sent it, the page is read.
        timer.Tick += async (_, _) =>
        {
            if (DateTime.UtcNow > deadline)
            {
                window.Close();
                return;
            }

            if (reading || Volatile.Read(ref queued) <= sentAtStart)
            {
                return;
            }

            reading = true;
            var control = window.Controls.OfType<Microsoft.Web.WebView2.WinForms.WebView2>().Single();
            var text = await control.ExecuteScriptAsync("document.getElementById('engine-name').textContent");
            if (text == "\"\"")
            {
                reading = false;
                return;
            }

            shown = text;
            window.Close();
        };
        try
        {
            System.Windows.Forms.Application.Run(window);
        }
        finally
        {
            parts.Shutdown();
        }

        Assert.Null(failed);
        return shown;
    }
}
