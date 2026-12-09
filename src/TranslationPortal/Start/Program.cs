using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Window;

namespace TranslationPortal.Start;

/// <summary>The executable's start: one copy, then every part, then the window until the user closes it.</summary>
public static class Program
{
    /// <summary>The run ended normally, or a second start asked the running copy to show its window.</summary>
    public const int Ended = 0;

    /// <summary>The saved settings could not be read; they were left as they were.</summary>
    public const int SettingsUnreadable = 2;

    /// <summary>A part, or the window, could not start.</summary>
    public const int CouldNotStart = 3;

    [STAThread]
    public static int Main()
    {
        // The G22 entry: the first act, before any device, file, or engine is opened.
        using var oneCopy = OneCopy.TryTake();
        if (oneCopy is null)
        {
            OneCopy.AskRunningCopyToShow();
            return Ended;
        }

        var folder = AppDataFolder();
        SettingsStore settings;
        try
        {
            settings = SettingsStore.Open(folder);
        }
        catch (Exception e) when (e is SettingsUnreadableException or IOException or UnauthorizedAccessException)
        {
            Tell($"TranslationPortal did not start, and changed nothing: {Path.Combine(folder, SettingsStore.FileName)} could not be read. {e.Message}");
            return SettingsUnreadable;
        }

        try
        {
            // S13: before any part that captures or holds an utterance starts.
            CrashReportExclusion.ExcludeThisExecutable();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Tell($"TranslationPortal did not start: it could not keep Windows Error Reporting from reporting its crashes ({e.Message}).");
            return CouldNotStart;
        }

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        MainWindow? window = null;
        var colourMode = WindowsAppColourMode.Open();
        // Read from the saved document before the window's handle exists: making the handle lays the window out at it.
        using var textSize = new WindowTextSize(settings);
        using var closeToTray = new CloseToTraySetting(settings);
        var host = new WindowHost(action => window!.Post(action), colourMode, new DialogFileNaming(() => window!))
        {
            About = new AboutIntents(AppContext.BaseDirectory, folder),
            TextSize = textSize,
            CloseToTray = closeToTray,
            Startup = new StartupFile(folder),
        };
        window = new MainWindow(host, Path.Combine(AppContext.BaseDirectory, "Page"), Path.Combine(folder, "WebView2"),
            setTitleBarDarkMode: null, placementFolder: folder);
        // Made now, so messages can be queued to the window's thread before it is shown.
        _ = window.Handle;

        RunningParts parts;
        try
        {
            parts = RunningParts.StartWithEngines(
                new SystemClock(), settings, AudioRouter.StartOnWindows, HotkeysPart.StartOnWindows, LocalModels.Open(folder),
                Path.Combine(AppContext.BaseDirectory, EngineHostWire.HostFileName), GeminiKeys.Open(folder), host);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            window.Dispose();
            Tell($"TranslationPortal did not start: {e.Message}");
            return CouldNotStart;
        }

        var exitCode = Ended;
        try
        {
            window.Failed += reason =>
            {
                exitCode = CouldNotStart;
                Tell(reason);
                window.Close();
            };
            window.Shown += (_, _) => oneCopy.OnShowAsked(() => window.Post(window.BringForward));
            Application.Run(window);
        }
        finally
        {
            parts.Shutdown();
            (colourMode as IDisposable)?.Dispose();
        }

        return exitCode;
    }

    /// <summary>Where TranslationPortal keeps its files: <c>%LOCALAPPDATA%\TranslationPortal\</c> (Foundations: Storage).</summary>
    private static string AppDataFolder()
    {
        var localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrEmpty(localAppData))
        {
            localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }

        return Path.Combine(localAppData, "TranslationPortal");
    }

    /// <summary>Words for the user: a dialog where there is a desktop to show it on, otherwise the error output, never a dialog nobody can see.</summary>
    private static void Tell(string words)
    {
        if (Environment.UserInteractive)
        {
            MessageBox.Show(words, "TranslationPortal", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        else
        {
            Console.Error.WriteLine(words);
        }
    }
}
