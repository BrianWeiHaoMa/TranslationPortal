using System.Diagnostics;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// The built executable, started as the user starts it, with <c>%LOCALAPPDATA%</c> a scratch folder so no check
/// touches the user's own files: a second copy (G22), an unreadable <c>settings.json</c>, and a window that cannot be
/// made each end within seconds, never on a dialog nobody can see.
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

    private static bool TryDelete(ScratchFolder folder)
    {
        try
        {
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

    private static (int ExitCode, string Words) RunExecutable(string localAppData, bool noControl = false)
    {
        var start = new ProcessStartInfo(Executable)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        start.Environment["LOCALAPPDATA"] = localAppData;
        if (noControl)
        {
            start.Environment["DOTNET_STARTUP_HOOKS"] = typeof(ExecutableTests).Assembly.Location;
            start.Environment["TRANSLATIONPORTAL_NO_CONTROL_CHECK"] = "1";
        }

        using var process = Process.Start(start)!;
        var words = process.StandardError.ReadToEndAsync();
        _ = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(Seconds))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"The executable did not exit within {Seconds.TotalSeconds} seconds.");
        }

        process.WaitForExit();
        return (process.ExitCode, words.GetAwaiter().GetResult());
    }
}
