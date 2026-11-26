using System.Runtime.InteropServices;

namespace TranslationPortal.Window;

/// <summary>
/// Opens a web address in the user's own browser from a process created outside this process's job, so a browser it
/// starts is not ended with TranslationPortal. The job (<c>Start/EngineHostContainment.cs</c>) lets only a process
/// created asking to break away leave it; the engine host never asks, so it stays in the job from its first instant (S5).
/// </summary>
internal static class BrowserOpening
{
    private const uint BreakawayFromJob = 0x01000000;
    private const uint NoWindow = 0x08000000;

    // What creation asking to break away fails with inside a job that refuses breakaway, observed on Windows 11 build
    // 26300 (undocumented): before containment, inside a launcher's job, the opener then starts in that job.
    private const int AccessDenied = 5;

    /// <summary>Hands <paramref name="address"/>, a web address <see cref="WindowNavigation.OpensInBrowser"/> admitted, to the shell.</summary>
    internal static void Open(string address)
    {
        var opener = Path.Combine(Environment.SystemDirectory, "rundll32.exe");
        _ = StartOutsideTheJob(opener, OpenerCommandLine(opener, address));
    }

    /// <summary>
    /// The opener's command line: the address as <see cref="Uri.AbsoluteUri"/>, in which a quote or a space is escaped,
    /// so nothing in it reaches the shell as another argument.
    /// </summary>
    internal static string OpenerCommandLine(string opener, string address) =>
        $"\"{opener}\" url.dll,FileProtocolHandler {new Uri(address, UriKind.Absolute).AbsoluteUri}";

    /// <summary>
    /// Starts <paramref name="application"/> out of this process's job where the job allows it, and in the job where it
    /// does not; the identifier of the process started, or null when none could be. Throws nothing: a failure here
    /// must not end the app from the control's event handler that opens an address.
    /// </summary>
    internal static int? StartOutsideTheJob(string application, string commandLine) =>
        Start(application, commandLine, BreakawayFromJob | NoWindow, out var error)
        ?? (error == AccessDenied ? Start(application, commandLine, NoWindow, out _) : null);

    private static int? Start(string application, string commandLine, uint flags, out int error)
    {
        var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>() };
        // No handle inherited, and the system folder as the working folder, so the browser holds nothing of the app's.
        if (!CreateProcess(application, (commandLine + '\0').ToCharArray(), IntPtr.Zero, IntPtr.Zero, false, flags,
                IntPtr.Zero, Environment.SystemDirectory, ref startup, out var started))
        {
            error = Marshal.GetLastWin32Error();
            return null;
        }

        CloseHandle(started.Thread);
        CloseHandle(started.Process);
        error = 0;
        return started.ProcessId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved;
        public IntPtr Desktop;
        public IntPtr Title;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int ColumnCount;
        public int RowCount;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2Size;
        public IntPtr Reserved2;
        public IntPtr StandardInput;
        public IntPtr StandardOutput;
        public IntPtr StandardError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process;
        public IntPtr Thread;
        public int ProcessId;
        public int ThreadId;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcess(string application, char[] commandLine, IntPtr processAttributes,
        IntPtr threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, IntPtr environment,
        string currentDirectory, ref StartupInfo startup, out ProcessInformation started);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
