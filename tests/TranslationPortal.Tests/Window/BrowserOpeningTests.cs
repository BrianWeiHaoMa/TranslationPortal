using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A web address the page offers reaches the user's browser through the start that leaves the engine host's job (S5),
/// as the address admitted, and a failure to start throws nothing into the control's event handler.
/// </summary>
public sealed class BrowserOpeningTests
{
    [Fact]
    public void The_main_window_opens_an_address_through_the_start_outside_the_job_and_not_by_shell_execution()
    {
        var window = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "MainWindow.cs"));

        Assert.Contains("BrowserOpening.Open(address)", window, StringComparison.Ordinal);
        Assert.DoesNotContain("UseShellExecute", window, StringComparison.Ordinal);
        Assert.DoesNotContain("Process.Start", window, StringComparison.Ordinal);

        // Opening itself starts a browser, so no check runs it: its two halves are run below and in
        // EngineHostContainmentTests, and this pins that it joins them.
        var opening = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "BrowserOpening.cs"));
        Assert.Contains("_ = StartOutsideTheJob(opener, OpenerCommandLine(opener, address));", opening, StringComparison.Ordinal);
    }

    [Fact]
    public void A_start_that_fails_returns_no_process_and_throws_nothing()
    {
        var missing = Path.Combine(Environment.SystemDirectory, "no-such-opener.exe");

        Assert.Null(BrowserOpening.StartOutsideTheJob(missing, $"\"{missing}\""));
    }

    [Fact]
    public void The_opener_is_given_the_address_admitted_with_a_quote_and_a_space_escaped()
    {
        const string opener = @"C:\Windows\System32\rundll32.exe";

        Assert.Equal(
            "\"C:\\Windows\\System32\\rundll32.exe\" url.dll,FileProtocolHandler https://vb-audio.com/Cable/%22%20-x",
            BrowserOpening.OpenerCommandLine(opener, "https://vb-audio.com/Cable/\" -x"));
    }
}
