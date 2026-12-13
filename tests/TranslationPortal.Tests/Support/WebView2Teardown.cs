using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// What a check that made a <see cref="MainWindow"/> does around its disposal, on the window's thread: every startup of
/// its control settles before the window goes, the WebView2 browser processes started over its data folder end, and the
/// folder is deleted. A startup cut short by the window's closing leaves its browser launching unseen: it appears
/// milliseconds after the teardown and writes its profile there again, even where Windows refused the control, as
/// Session 0 does. Only processes whose command line names this data folder are ended.
/// </summary>
internal static class WebView2Teardown
{
    private const string BrowserName = "msedgewebview2";
    private const uint QueryLimitedInformation = 0x1000;
    private const int ProcessCommandLineInformation = 60;
    private const int InfoLengthMismatch = unchecked((int)0xC0000004);

    /// <summary>
    /// Holds each close of <paramref name="window"/> until its startup settles (see <see cref="SettleOnClosing"/>);
    /// disposing it settles the startup, disposes the window, then does <see cref="AfterDispose"/>. Made before the window
    /// is shown, and declared after the window's own <c>using</c>, it runs before that one, which then finds the window
    /// already disposed.
    /// </summary>
    public static IDisposable Ending(MainWindow window, string dataFolder)
    {
        SettleOnClosing(window);
        return new Ends(() => Cleanup.All(() => BeforeDispose(window), window.Dispose, () => AfterDispose(window, dataFolder)));
    }

    /// <summary>
    /// A close the check makes (<see cref="Form.Close"/>, <c>WM_CLOSE</c>) disposes the window at once; until then its
    /// startup is run to the end, so the browser it launched has started and answered, and the teardown can end it.
    /// Never throws: <see cref="AfterDispose"/> fails the check if the startup never settles.
    /// </summary>
    public static void SettleOnClosing(MainWindow window) => window.FormClosed += (_, _) => Settle(window);

    /// <summary>Lets the window's startup finish before disposal could cut it short; nothing once disposed.</summary>
    public static void BeforeDispose(MainWindow window)
    {
        if (!window.IsDisposed)
        {
            _ = Settle(window);
        }
    }

    public static void AfterDispose(MainWindow window, string dataFolder)
    {
        var settled = Settle(window);
        if (!settled)
        {
            // A startup still waiting on its browser fails once that browser is ended.
            EndBrowsersOver(dataFolder);
            settled = Settle(window);
        }

        Cleanup.After(
            () => Assert.True(settled, $"The window's page startup over {dataFolder} did not settle after disposal."),
            () => EndBrowsersOver(dataFolder),
            () => ScratchDeletion.Delete(dataFolder));
    }

    /// <summary>
    /// The running WebView2 processes whose user-data folder (WebView2 keeps it in <c>EBWebView</c> inside the folder a
    /// window is given) lies inside <paramref name="folder"/>. Each holds its process open, so the id cannot name a
    /// later process.
    /// </summary>
    public static List<Process> BrowsersOver(string folder)
    {
        var inside = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        var found = new List<Process>();
        foreach (var process in Process.GetProcessesByName(BrowserName))
        {
            try
            {
                _ = process.SafeHandle;
                if (CommandLine(process.Id) is { } line && UserDataFolder(line) is { } data && data.StartsWith(inside, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(process);
                    continue;
                }
            }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception)
            {
                // Ended meanwhile, or not this user's: not this check's.
            }

            process.Dispose();
        }

        return found;
    }

    // The value of --user-data-dir, quoted or not; null without one.
    internal static string? UserDataFolder(string commandLine)
    {
        const string Flag = "--user-data-dir=";
        var start = commandLine.IndexOf(Flag, StringComparison.OrdinalIgnoreCase);
        if (start < 0)
        {
            return null;
        }

        var quoted = start > 0 && commandLine[start - 1] == '"';
        start += Flag.Length;
        if (start < commandLine.Length && commandLine[start] == '"')
        {
            quoted = true;
            start++;
        }

        var end = commandLine.IndexOf(quoted ? '"' : ' ', start);
        return commandLine[start..(end < 0 ? commandLine.Length : end)];
    }

    /// <summary>
    /// Ends the WebView2 processes over <paramref name="folder"/> or a folder inside it, and waits for them to end, until
    /// none is left: one may start while others end. Ended, not waited for: where Windows refused the control its browser
    /// runs on for seconds, writing its profile.
    /// </summary>
    public static void EndBrowsersOver(string folder)
    {
        var started = Stopwatch.GetTimestamp();
        while (EndRunningBrowsersOver(folder))
        {
            if (Stopwatch.GetElapsedTime(started) > EventWait.Limit)
            {
                throw new TimeoutException($"{BrowserName} kept starting over {folder} while being ended.");
            }
        }
    }

    // False when none was running.
    private static bool EndRunningBrowsersOver(string folder)
    {
        var browsers = BrowsersOver(folder);
        if (browsers.Count == 0)
        {
            return false;
        }

        try
        {
            foreach (var browser in browsers)
            {
                try
                {
                    browser.Kill(entireProcessTree: true);
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException)
                {
                    // Already ending, or a process of its tree was: the waits below and the folder's deletion, which waits
                    // for any process still holding its files, tell whether they ended.
                }
            }

            var running = browsers.Where(browser => !browser.WaitForExit(EventWait.Limit)).Select(browser => browser.Id).ToList();
            if (running.Count > 0)
            {
                throw new TimeoutException($"{BrowserName} {string.Join(", ", running)} over {folder} did not end when ended.");
            }

            return true;
        }
        finally
        {
            foreach (var browser in browsers)
            {
                browser.Dispose();
            }
        }
    }

    private static bool Settle(MainWindow window)
    {
        var started = Stopwatch.GetTimestamp();
        while (!window.PageStarted.IsCompleted)
        {
            if (Stopwatch.GetElapsedTime(started) > EventWait.Limit)
            {
                return false;
            }

            Application.DoEvents();
        }

        return true;
    }

    // Null when the process has ended or is not this user's to read.
    private static string? CommandLine(int processId)
    {
        using var handle = OpenProcess(QueryLimitedInformation, false, processId);
        if (handle.IsInvalid)
        {
            return null;
        }

        var status = NtQueryInformationProcess(handle, ProcessCommandLineInformation, IntPtr.Zero, 0, out var needed);
        if (status != InfoLengthMismatch || needed <= 0)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal(needed);
        try
        {
            if (NtQueryInformationProcess(handle, ProcessCommandLineInformation, buffer, needed, out _) != 0)
            {
                return null;
            }

            // A UNICODE_STRING whose characters follow it in the same buffer.
            var length = Marshal.ReadInt16(buffer);
            var characters = Marshal.ReadIntPtr(buffer, IntPtr.Size);
            return Marshal.PtrToStringUni(characters, (ushort)length / 2);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int processId);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(SafeProcessHandle process, int informationClass, IntPtr information, int length, out int returned);

    private sealed class Ends(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}
