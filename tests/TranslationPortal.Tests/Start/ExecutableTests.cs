using System.Diagnostics;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// The built executable, started as the user starts it, with <c>%LOCALAPPDATA%</c> a scratch folder and a scratch key for
/// its startup entry so no check touches the user's own files or startup entries: a second copy (G22), an unreadable
/// <c>settings.json</c>, and a window that cannot be made, shown or hidden, each end within seconds, never on a dialog
/// nobody can see.
/// </summary>
[Collection(OneCopyPlace.Name)]
public sealed class ExecutableTests
{
    private static readonly TimeSpan Seconds = TimeSpan.FromSeconds(20);

    [Fact]
    public void Started_beside_a_running_copy_it_asks_that_copy_to_show_its_window_and_exits_before_opening_settings()
    {
        using var running = OneCopyTests.TakeOrFail();
        using var shown = new ManualResetEventSlim();
        running.OnShowAsked(shown.Set);
        using var localAppData = new ScratchFolder();
        var folder = Directory.CreateDirectory(Path.Combine(localAppData.Path, "TranslationPortal")).FullName;
        var settingsFile = Path.Combine(folder, "settings.json");
        File.WriteAllText(settingsFile, "{}");

        // Held unreadable by the check: a copy that opened Settings before trying the one-copy place would fail on it.
        int exitCode;
        using (new FileStream(settingsFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            exitCode = RunExecutable(localAppData.Path).ExitCode;
        }

        Assert.Equal(Program.Ended, exitCode);
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5)), "The running copy was not asked to show its window.");
        Assert.Equal([settingsFile], Directory.EnumerateFileSystemEntries(folder));
    }

    // Where there is a desktop the words are a dialog, which would wait for a user.
    [NoDesktopFact]
    public void Over_a_damaged_settings_file_it_ends_with_words_for_the_user_and_leaves_the_file_as_it_was()
    {
        using var localAppData = new ScratchFolder();
        var folder = Directory.CreateDirectory(Path.Combine(localAppData.Path, "TranslationPortal")).FullName;
        var settingsFile = Path.Combine(folder, "settings.json");
        byte[] damaged = "{\"version\":\"0.1.0\",\"profi"u8.ToArray();
        File.WriteAllBytes(settingsFile, damaged);

        var run = RunExecutable(localAppData.Path);

        Assert.Equal(Program.SettingsUnreadable, run.ExitCode);
        Assert.Contains("could not be read", run.Words, StringComparison.Ordinal);
        Assert.Equal(damaged, File.ReadAllBytes(settingsFile));
        Assert.Equal([settingsFile], Directory.EnumerateFileSystemEntries(folder));
    }

    [NoDesktopFact]
    public void Where_no_control_can_be_made_it_ends_with_words_for_the_user_having_started_and_ended_every_part()
    {
        using var localAppData = new ScratchFolder();
        var appData = Directory.CreateDirectory(localAppData.File("TranslationPortal")).FullName;
        var interruptedKey = Path.Combine(appData, "gemini.key.new");
        var placement = Path.Combine(appData, "window.json");
        const string savedPlacement = """{"x":4000,"y":100,"width":1280,"height":900,"maximized":true}""";
        File.WriteAllText(placement, savedPlacement);
        File.WriteAllBytes(interruptedKey, [1, 2, 3]);

        // Held to its own process from before Main, so WebView2 cannot start: a desktop-less start no longer refuses
        // the control on every machine.
        var run = RunExecutable(localAppData.Path, noControl: true);
        var wroteSettings = File.Exists(Path.Combine(appData, "settings.json"));
        var leftInterruptedKey = File.Exists(interruptedKey);
        var placementAfterFailure = File.ReadAllText(placement);

        // Nothing the executable opened holds its data folder once it has gone.
        Assert.True(
            SpinWait.SpinUntil(() => TryDelete(localAppData), TimeSpan.FromSeconds(15)),
            "The data folder was still held 15 seconds after the executable exited.");

        Assert.Equal(Program.CouldNotStart, run.ExitCode);
        Assert.Contains("could not show its window", run.Words, StringComparison.Ordinal);
        Assert.False(wroteSettings, "The start wrote settings.json.");
        Assert.False(leftInterruptedKey, "The executable did not open the Gemini key owner.");
        Assert.Equal(savedPlacement, placementAfterFailure);
    }

    [NoDesktopFact]
    public void Started_hidden_by_windows_where_no_control_can_be_made_it_ends_with_words_for_the_user()
    {
        using var localAppData = new ScratchFolder();

        var run = RunExecutable(localAppData.Path, noControl: true, arguments: WindowsStartup.TrayArgument);

        Assert.True(
            SpinWait.SpinUntil(() => TryDelete(localAppData), TimeSpan.FromSeconds(15)),
            "The data folder was still held 15 seconds after the executable exited.");
        Assert.Equal(Program.CouldNotStart, run.ExitCode);
        Assert.Contains("could not show its window", run.Words, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_start_leaves_the_startup_entry_alone_even_for_a_folder_that_is_gone()
    {
        using var running = OneCopyTests.TakeOrFail();
        using var localAppData = new ScratchFolder();
        using var runKey = new ScratchRunKey();
        var stale = $"\"{runKey.Folder.File(@"gone\TranslationPortal.exe")}\" --tray";
        runKey.Write(stale);

        var exitCode = RunExecutable(localAppData.Path, runKey: runKey, arguments: WindowsStartup.TrayArgument).ExitCode;

        Assert.Equal(Program.Ended, exitCode);
        Assert.Equal(stale, runKey.Value);
    }

    // Only where the process has a desktop: without one, Windows refuses the executable its control.
    [DesktopFact]
    [Trait("Needs", "Browser")]
    public void Started_hidden_by_windows_it_shows_no_window_until_a_second_start_asks_for_it()
    {
        using var localAppData = new ScratchFolder();
        using var runKey = new ScratchRunKey();
        var child = new ChildProcess(StartOf(localAppData.Path, runKey, WindowsStartup.TrayArgument), TemporaryFolderIn(localAppData.Path));
        var hidden = child.Process;
        _ = hidden.StandardError.ReadToEndAsync();
        _ = hidden.StandardOutput.ReadToEndAsync();
        Cleanup.After(
            () =>
            {
                Assert.True(SpinWait.SpinUntil(HoldsTheOneCopyPlace, Seconds), "The hidden start did not take the one copy's place.");
                // Neither the window nor its taskbar button appears while the parts and the page start.
                Assert.False(
                    SpinWait.SpinUntil(() => HasExitedOrShowsAWindow(hidden), TimeSpan.FromSeconds(5)),
                    hidden.HasExited ? $"The hidden start exited with {hidden.ExitCode}." : "The hidden start showed a window.");

                Assert.Equal(Program.Ended, RunExecutable(localAppData.Path, runKey: runKey).ExitCode);

                Assert.True(SpinWait.SpinUntil(() => HasExitedOrShowsAWindow(hidden), Seconds), "Asked by a second start, it showed no window.");
                Assert.False(hidden.HasExited, "Asked by a second start, it exited.");
            },
            child.Dispose,
            () => WebView2Teardown.EndBrowsersOver(localAppData.Path));

        Assert.True(
            SpinWait.SpinUntil(() => TryDelete(localAppData), TimeSpan.FromSeconds(15)),
            "The data folder was still held 15 seconds after the executable was ended.");
    }

    private static bool HoldsTheOneCopyPlace()
    {
        if (!Mutex.TryOpenExisting(OneCopy.PlaceName, out var place))
        {
            return false;
        }

        place.Dispose();
        return true;
    }

    // A visible top-level window is what Windows shows on screen and the taskbar.
    private static bool HasExitedOrShowsAWindow(Process process)
    {
        process.Refresh();
        return process.HasExited || process.MainWindowHandle != IntPtr.Zero;
    }

    private static bool TryDelete(ScratchFolder folder)
    {
        try
        {
            // Even where it cannot make its control, the executable starts a WebView2 browser over its data folder,
            // which runs on after it exits.
            WebView2Teardown.EndBrowsersOver(folder.Path);
            folder.Dispose();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The executable the build made, in the product's own output folder beside the page's files.</summary>
    internal static string Executable
    {
        get
        {
            // tests/…/bin/<configuration>/<framework>/: the product's output is under the same configuration and framework.
            var framework = new DirectoryInfo(AppContext.BaseDirectory);
            var configuration = framework.Parent!;
            var path = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "bin", configuration.Name, framework.Name, "win-x64", "TranslationPortal.exe");
            Assert.True(File.Exists(path), $"The executable was not built at {path}.");
            Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(path)!, "Page", "index.html")), "The page's files are not in the executable's folder.");
            return path;
        }
    }

    private static ProcessStartInfo StartOf(string localAppData, ScratchRunKey runKey, string? arguments)
    {
        var start = new ProcessStartInfo(Executable, arguments ?? "")
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        start.Environment["LOCALAPPDATA"] = localAppData;
        start.Environment[WindowsStartup.RunKeyVariable] = runKey.Path;
        return start;
    }

    private static (int ExitCode, string Words) RunExecutable(
        string localAppData, bool noControl = false, ScratchRunKey? runKey = null, string? arguments = null)
    {
        using var ownRunKey = runKey is null ? new ScratchRunKey() : null;
        var start = StartOf(localAppData, (runKey ?? ownRunKey)!, arguments);
        if (noControl)
        {
            start.Environment["DOTNET_STARTUP_HOOKS"] = typeof(ExecutableTests).Assembly.Location;
            start.Environment["TRANSLATIONPORTAL_NO_CONTROL_CHECK"] = "1";
        }

        var child = new ChildProcess(start, TemporaryFolderIn(localAppData));
        return Cleanup.After(
            () =>
            {
                var words = child.Process.StandardError.ReadToEndAsync();
                _ = child.Process.StandardOutput.ReadToEndAsync();
                child.Exits(Seconds, "The executable");
                return (child.Process.ExitCode, words.GetAwaiter().GetResult());
            },
            child.Dispose);
    }

    // In the data folder, which the check deletes once the browser the executable started over it has ended: that
    // browser can outlive the executable and write temporary files of its own.
    private static string TemporaryFolderIn(string localAppData) => Path.Combine(localAppData, "Temp");
}
