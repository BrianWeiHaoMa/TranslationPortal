using System.Security;
using Microsoft.Win32;
using TranslationPortal.Window;

namespace TranslationPortal.Start;

/// <summary>
/// Start with Windows (State: Startup on this PC, S15): the value <c>TranslationPortal</c> under the current user's
/// <c>Run</c> key, holding <c>"&lt;executable&gt;" --tray</c>, and nothing else records the choice. Windows runs the
/// command at each sign-in except in Safe Mode and where a policy or the user's own Startup apps setting turned it off.
/// </summary>
internal sealed class WindowsStartup : IWindowsStartup
{
    /// <summary>The current user's <c>Run</c> key, under <c>HKEY_CURRENT_USER</c>.</summary>
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>
    /// Names another key under <c>HKEY_CURRENT_USER</c> to use instead of <see cref="RunKey"/>: checks point it at a
    /// scratch key, so no check that starts the executable reads or changes this PC's own startup entries.
    /// </summary>
    public const string RunKeyVariable = "TRANSLATIONPORTAL_RUN_KEY";

    public const string ValueName = "TranslationPortal";

    /// <summary>The argument the entry adds: a start at sign-in stays in the notification area.</summary>
    public const string TrayArgument = "--tray";

    /// <summary>The longest command line a <c>Run</c> value holds (S15).</summary>
    public const int LongestCommand = 260;

    private readonly string keyPath;
    private readonly string executable;

    /// <param name="keyPath">The key under <c>HKEY_CURRENT_USER</c> holding the value.</param>
    /// <param name="executable">The full path of this copy's <c>TranslationPortal.exe</c>.</param>
    public WindowsStartup(string keyPath, string executable)
    {
        ArgumentException.ThrowIfNullOrEmpty(keyPath);
        ArgumentException.ThrowIfNullOrEmpty(executable);
        this.keyPath = keyPath;
        this.executable = Path.GetFullPath(executable);
    }

    /// <summary>For the running executable, on the key <see cref="RunKeyVariable"/> names or else the <c>Run</c> key.</summary>
    public static WindowsStartup ForThisExecutable()
    {
        var keyPath = Environment.GetEnvironmentVariable(RunKeyVariable);
        return new WindowsStartup(
            string.IsNullOrEmpty(keyPath) ? RunKey : keyPath,
            Environment.ProcessPath ?? throw new InvalidOperationException("The executable's path is unknown."));
    }

    /// <summary>The command this copy writes: its own path quoted, then <c>--tray</c>.</summary>
    public string Command => $"\"{executable}\" {TrayArgument}";

    public WindowsStartupStatus Read()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
            return Judge(key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames));
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return Unreadable(e);
        }
    }

    public WindowsStartupChange Set(bool on)
    {
        var before = Read();
        if (before.State == WindowsStartupState.Unreadable)
        {
            return new(before, before.Note);
        }

        if (on && Command.Length > LongestCommand)
        {
            return new(before, TooLong());
        }

        // Turning off removes only an entry for this copy, or one for a folder that is gone; another copy's stays its own.
        if (!on && before.State is not (WindowsStartupState.On or WindowsStartupState.Moved))
        {
            return new(before, null);
        }

        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
            if (on)
            {
                key.SetValue(ValueName, Command, RegistryValueKind.String);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return new(Read(), $"Windows did not let TranslationPortal change its startup entry: {e.Message}");
        }

        var after = Read();
        return new(after, after.On == on ? null : "Windows did not keep the change to TranslationPortal's startup entry.");
    }

    /// <summary>
    /// Uninstalling this copy: removes the entry only when it names this copy's executable. Unlike turning off, it leaves
    /// an entry for a copy whose folder is gone, which may be a portable copy moved or renamed for now, and never looks
    /// at the path the entry names, which may be on a network share. Never throws.
    /// </summary>
    public void RemoveIfThisCopy()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            if (key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string command
                && ExecutableIn(command) is { } named
                && string.Equals(Path.GetFullPath(named), executable, StringComparison.OrdinalIgnoreCase))
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            // The entry stays; Windows' own startup settings can still turn it off.
        }
    }

    /// <summary>
    /// At this copy's start, after it took the one-copy mutex (G22): an entry naming a <c>TranslationPortal.exe</c> that is
    /// confirmed gone (the folder was moved or renamed) is pointed at this copy. An entry for a copy still there, one
    /// this version does not recognize, or a file whose presence cannot be told is left as it is. Never throws.
    /// </summary>
    public void RepairMovedFolder()
    {
        if (Read().State != WindowsStartupState.Moved || Command.Length > LongestCommand)
        {
            return;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            // Judged again on the key about to be written: another copy may have set it since.
            if (key is null || Judge(key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames)).State != WindowsStartupState.Moved)
            {
                return;
            }

            key.SetValue(ValueName, Command, RegistryValueKind.String);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            // The entry stays as it was, and the card says what it names.
        }
    }

    private WindowsStartupStatus Judge(object? value)
    {
        if (value is null)
        {
            return new(WindowsStartupState.Off);
        }

        if (value is not string command || ExecutableIn(command) is not { } named)
        {
            return new(WindowsStartupState.Unrecognized,
                "Windows has a TranslationPortal startup entry this version does not recognize. Turning this on replaces it.");
        }

        if (string.Equals(Path.GetFullPath(named), executable, StringComparison.OrdinalIgnoreCase))
        {
            return new(WindowsStartupState.On);
        }

        return ConfirmedAbsent(named)
            ? new(WindowsStartupState.Moved,
                $"Windows is set to start TranslationPortal from {Path.GetDirectoryName(named)}, which is no longer there. Turning this on starts this copy.")
            : new(WindowsStartupState.OtherInstallation,
                $"Windows starts the copy of TranslationPortal in {Path.GetDirectoryName(named)}. Turning this on starts this copy instead.");
    }

    // A command this version would have written, for any folder: a quoted full path to TranslationPortal.exe and --tray.
    private static string? ExecutableIn(string command)
    {
        if (command.Length < 2 || command[0] != '"')
        {
            return null;
        }

        var closing = command.IndexOf('"', 1);
        if (closing < 0 || command[(closing + 1)..] != " " + TrayArgument)
        {
            return null;
        }

        var named = command[1..closing];
        return named.IndexOfAny(Path.GetInvalidPathChars()) < 0
            && Path.IsPathFullyQualified(named)
            && string.Equals(Path.GetFileName(named), "TranslationPortal.exe", StringComparison.OrdinalIgnoreCase)
                ? named
                : null;
    }

    // Absent only when Windows says so on a volume it can reach: a file it cannot inspect, or one on a drive that is not
    // there now (an unplugged disk, a share offline), may be another live copy.
    private static bool ConfirmedAbsent(string path)
    {
        try
        {
            File.GetAttributes(Path.GetPathRoot(path)!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }

        try
        {
            File.GetAttributes(path);
            return false;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    private string TooLong() =>
        $"Windows cannot start TranslationPortal from this folder: its startup command would be {Command.Length} characters, and Windows takes "
        + $"at most {LongestCommand}. Move the TranslationPortal folder to a shorter path, then turn this on.";

    private static WindowsStartupStatus Unreadable(Exception e) =>
        new(WindowsStartupState.Unreadable, $"TranslationPortal could not read Windows' startup entries: {e.Message}");
}
