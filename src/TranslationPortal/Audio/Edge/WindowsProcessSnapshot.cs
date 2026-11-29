using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TranslationPortal.Audio.Edge;

/// <summary>
/// Reads Windows' running process list with creation times (to defeat PID reuse), executable paths, and cached
/// version-information names, and verifies a process's identity across loopback activation (Composition Audio, G13, G14).
/// </summary>
internal sealed class WindowsProcessSnapshot
{
    private const uint SnapProcesses = 0x2;
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint Synchronize = 0x0010_0000;
    private const uint WaitTimeout = 0x00000102;

    private readonly object versionGate = new();
    private readonly Dictionary<(string Path, long LastWriteTicks, long Length), (string Product, string Company)> versionCache = new();

    public IReadOnlyList<RunningProcess>? Capture()
    {
        using var snapshot = CreateToolhelp32Snapshot(SnapProcesses, 0);
        if (snapshot.IsInvalid)
        {
            return null;
        }

        var processes = new List<RunningProcess>();
        var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
        for (var more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
        {
            var pid = (int)entry.ProcessId;
            var parentPid = (int)entry.ParentProcessId;
            if (pid is 0 or 4)
            {
                processes.Add(new RunningProcess(pid, parentPid, 0, null, string.Empty, string.Empty, AncestryKnown: true));
                continue;
            }

            long? createdAt = null;
            string? path = null;
            var product = string.Empty;
            var company = string.Empty;
            var ancestryKnown = false;

            using var handle = OpenProcess(ProcessQueryLimitedInformation, inheritHandle: false, entry.ProcessId);
            if (!handle.IsInvalid)
            {
                if (TryReadCreationTime(handle, out var creationTicks))
                {
                    createdAt = creationTicks;
                    ancestryKnown = true;
                }

                path = TryReadImagePath(handle);
                if (path is not null)
                {
                    (product, company) = ReadVersionNames(path);
                }
            }

            processes.Add(new RunningProcess(pid, parentPid, createdAt, path, product, company, ancestryKnown));
        }

        return processes;
    }

    /// <summary>
    /// Opens a handle to <paramref name="identity"/> only if it is still running and has the same creation time.
    /// Holding the returned handle prevents Windows from recycling its PID until the handle is disposed.
    /// </summary>
    public static SafeProcessHandle? TryOpenVerified(ProcessIdentity identity)
    {
        if (identity.ProcessId <= 0)
        {
            return null;
        }

        // WaitForSingleObject requires SYNCHRONIZE alongside PROCESS_QUERY_LIMITED_INFORMATION.
        var handle = OpenProcess(ProcessQueryLimitedInformation | Synchronize, inheritHandle: false, (uint)identity.ProcessId);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }

        if (!IsStillActive(handle) || !TryReadCreationTime(handle, out var createdAt) || createdAt != identity.CreatedAtTicks)
        {
            handle.Dispose();
            return null;
        }

        return handle;
    }

    public static bool IsStillActive(SafeProcessHandle handle) =>
        WaitForSingleObject(handle, 0) == WaitTimeout;

    private static bool TryReadCreationTime(SafeProcessHandle handle, out long ticks)
    {
        if (GetProcessTimes(handle, out var creation, out _, out _, out _))
        {
            ticks = ((long)creation.High << 32) | creation.Low;
            return true;
        }

        ticks = 0;
        return false;
    }

    private static string? TryReadImagePath(SafeProcessHandle handle)
    {
        var capacity = 512;
        var buffer = new StringBuilder(capacity);
        var length = (uint)capacity;
        while (!QueryFullProcessImageNameW(handle, 0, buffer, ref length))
        {
            const int errorInsufficientBuffer = 122;
            if (Marshal.GetLastWin32Error() != errorInsufficientBuffer || capacity >= 32_768)
            {
                return null;
            }

            capacity *= 2;
            buffer = new StringBuilder(capacity);
            length = (uint)capacity;
        }

        return length == 0 ? null : buffer.ToString(0, (int)length);
    }

    private (string Product, string Company) ReadVersionNames(string path)
    {
        long lastWriteTicks;
        long length;
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return (string.Empty, string.Empty);
            }

            lastWriteTicks = file.LastWriteTimeUtc.Ticks;
            length = file.Length;
        }
        catch (Exception)
        {
            return (string.Empty, string.Empty);
        }

        var key = (path.ToUpperInvariant(), lastWriteTicks, length);
        lock (versionGate)
        {
            if (versionCache.TryGetValue(key, out var cached))
            {
                return cached;
            }
        }

        (string Product, string Company) names;
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            names = (info.ProductName?.Trim() ?? string.Empty, info.CompanyName?.Trim() ?? string.Empty);
        }
        catch (Exception)
        {
            // Do not cache transient read failures.
            return (string.Empty, string.Empty);
        }

        lock (versionGate)
        {
            if (versionCache.Count > 1024)
            {
                versionCache.Clear();
            }

            versionCache[key] = names;
        }

        return names;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(SafeFileHandle snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(SafeFileHandle snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(
        SafeProcessHandle process, out FileTime creation, out FileTime exit, out FileTime kernel, out FileTime user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(
        SafeProcessHandle process, uint flags, StringBuilder exeName, ref uint size);
}
