namespace TranslationPortal.Tests.Support;

/// <summary>
/// A shown window's WebView2 browser starts over its data folder even where Windows refuses the control, and runs on
/// for seconds after the window closes, writing its profile; disposing the check's window call ends it and deletes the
/// folder before the scratch folder goes.
/// </summary>
public sealed class WebView2TeardownTests
{
    [Fact]
    public void Disposing_a_shown_windows_call_ends_the_browser_over_its_data_folder_and_deletes_the_folder()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            string data;
            using (var call = WindowCall.Open(folder))
            {
                data = call.BrowserData;
                call.Window.Show();
                // A browser that has started has its exit to be ended; under a loaded run it may not have started yet,
                // and the teardown's own wait for the startup covers that case.
                _ = SpinWait.SpinUntil(() =>
                {
                    System.Windows.Forms.Application.DoEvents();
                    return Started(data) || call.Window.PageStarted.IsCompleted;
                }, EventWait.Limit);
            }

            Assert.False(Started(data));
            Assert.False(Directory.Exists(data));
        });
    }

    [Fact]
    public void Closing_or_disposing_windows_while_their_pages_start_leaves_no_browser_to_write_their_data_folders_afterwards()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            for (var i = 0; i < 8; i++)
            {
                using var call = WindowCall.Open(folder);
                call.Window.Show();
                if (i % 2 == 0)
                {
                    // The check's own close; otherwise the call's disposal ends the window, its page still starting.
                    call.Window.Close();
                }
            }
        });

        // A browser whose start was cut short appears milliseconds after the teardown and writes its profile again, so the
        // folder is watched for a bounded while for what must never appear.
        var reappeared = SpinWait.SpinUntil(
            () => Started(folder.Path) || Directory.EnumerateDirectories(folder.Path, "WebView2-*").Any(), TimeSpan.FromSeconds(1));
        Assert.False(reappeared, $"A WebView2 browser or data folder appeared in {folder.Path} after every window's teardown.");
    }

    [Theory]
    [InlineData(@"msedgewebview2.exe --type=crashpad-handler --user-data-dir=C:\T\a\EBWebView /prefetch:4", @"C:\T\a\EBWebView")]
    [InlineData(@"msedgewebview2.exe ""--user-data-dir=C:\T\a b\EBWebView"" --lang=en", @"C:\T\a b\EBWebView")]
    [InlineData(@"msedgewebview2.exe --user-data-dir=""C:\T\a b\EBWebView"" --lang=en", @"C:\T\a b\EBWebView")]
    [InlineData(@"msedgewebview2.exe --log-file=C:\T\a\log.txt --user-data-dir=C:\Other\EBWebView", @"C:\Other\EBWebView")]
    [InlineData(@"msedgewebview2.exe --type=renderer --log-file=C:\T\a\log.txt", null)]
    public void A_browser_is_told_by_its_user_data_folder_alone(string commandLine, string? expected) =>
        Assert.Equal(expected, WebView2Teardown.UserDataFolder(commandLine));

    private static bool Started(string data)
    {
        var running = WebView2Teardown.BrowsersOver(data);
        running.ForEach(browser => browser.Dispose());
        return running.Count > 0;
    }
}
