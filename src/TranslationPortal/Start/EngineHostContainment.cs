using System.ComponentModel;
using System.Runtime.InteropServices;
using TranslationPortal.Engines;

namespace TranslationPortal.Start;

/// <summary>
/// What is done once, before the first engine host starts: the host's executable is excluded from Windows Error
/// Reporting (the G2, N3 entry, S13), and this process is placed in a job that ends its processes when its last handle
/// closes. This process holds the only handle, so the host is in the job from its first instant and dies with it (S5).
/// </summary>
internal static class EngineHostContainment
{
    private const uint KillOnJobClose = 0x2000;

    // Lets only a process created asking to break away leave the job: the browser opener (Window/BrowserOpening.cs).
    // Never silent breakaway, which would let every child leave, the host included.
    private const uint BreakawayOk = 0x800;
    private const int ExtendedLimitInformation = 9;
    private static readonly object Gate = new();

    // Never closed and never inheritable: closing the last handle ends every process in the job, this one included.
    private static IntPtr job;

    internal static void Contain()
    {
        lock (Gate)
        {
            if (job != IntPtr.Zero)
            {
                return;
            }

            CrashReportExclusion.Exclude(EngineHostWire.HostFileName);
            var created = CreateJobObject(IntPtr.Zero, null);
            if (created == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            var limits = new ExtendedLimits { Basic = new BasicLimits { LimitFlags = KillOnJobClose | BreakawayOk } };
            if (!SetInformationJobObject(created, ExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>()) ||
                !AssignProcessToJobObject(created, GetCurrentProcess()))
            {
                var error = Marshal.GetLastWin32Error();
                CloseHandle(created);
                throw new Win32Exception(error);
            }

            job = created;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public IoCounters Io;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr securityAttributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
