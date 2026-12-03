using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Starts headless Microsoft Edge and returns once every process of that start has ended. Each start is fifteen or so
/// processes, and a full run's parallel checks would otherwise start a dozen at once, a load (Edge's own, and Windows
/// Defender scanning each new profile) that outlasts the other checks' waits (R8); so only a quarter as many starts as
/// processors run at a time, all below normal priority, and waiting for a turn does not count against a start's own
/// limit. Edge's helper processes can outlive its browser process and hold the scratch profile's files open, so they
/// are ended with it before the profile is deleted.
/// </summary>
internal static class HeadlessEdge
{
    internal const string EdgePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe";
    private const int ExtendedLimitInformation = 9;
    private const uint LimitPriorityClass = 0x20;
    private const uint KillOnJobClose = 0x2000;
    private const uint BelowNormalPriorityClass = 0x4000;
    private static readonly SemaphoreSlim Turns = new(Math.Max(1, Environment.ProcessorCount / 4));

    // An expected end: a start that is running alone finishes in a few seconds, and a page that never does still fails.
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    /// <summary>Runs Edge with <paramref name="arguments"/> and gives back what it wrote to standard output and error.</summary>
    public static (string Output, string Errors) Run(IEnumerable<string> arguments, string notFinished)
    {
        Assert.True(File.Exists(EdgePath), $"Microsoft Edge is not at {EdgePath}.");
        var start = new ProcessStartInfo(EdgePath)
        {
            RedirectStandardOutput = true,
            // Edge prints the document as UTF-8, whatever the console's code page.
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Turns.Wait();
        var job = CreateJobObject(IntPtr.Zero, null);
        try
        {
            var limits = new ExtendedLimits
            {
                Basic = new BasicLimits { LimitFlags = LimitPriorityClass | KillOnJobClose, PriorityClass = BelowNormalPriorityClass },
            };
            if (job == IntPtr.Zero || !SetInformationJobObject(job, ExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>()))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            using var edge = Process.Start(start)!;
            // The browser starts its helpers only after loading, well after this: each helper joins the job with it.
            // One that has already ended, as at a failed start, cannot join, and leaves nothing behind to end.
            if (!AssignProcessToJobObject(job, edge.Handle))
            {
                var error = Marshal.GetLastWin32Error();
                if (!edge.HasExited)
                {
                    edge.Kill(entireProcessTree: true);
                    throw new Win32Exception(error);
                }
            }

            var output = edge.StandardOutput.ReadToEndAsync();
            var errors = edge.StandardError.ReadToEndAsync();
            var finished = edge.WaitForExit(Limit);
            EndEveryProcess(job);
            Assert.True(finished, notFinished);
            edge.WaitForExit();
            return (output.GetAwaiter().GetResult(), errors.GetAwaiter().GetResult());
        }
        finally
        {
            if (job != IntPtr.Zero)
            {
                CloseHandle(job);
            }

            Turns.Release();
        }
    }

    // Each process is held before the job is ended, so the wait is on that process even after it leaves the job's list,
    // and its handles, the profile's files among them, are closed once it is signaled.
    private static void EndEveryProcess(IntPtr job)
    {
        const uint synchronize = 0x00100000;
        var held = ProcessIds(job).Select(id => (Id: id, Handle: OpenProcess(synchronize, false, id))).Where(process => process.Handle != IntPtr.Zero).ToArray();
        try
        {
            if (!TerminateJobObject(job, 1))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            foreach (var (id, handle) in held)
            {
                Assert.True(WaitForSingleObject(handle, (uint)Limit.TotalMilliseconds) == 0, $"An ended headless Edge process {id} is still running.");
            }
        }
        finally
        {
            foreach (var (_, handle) in held)
            {
                CloseHandle(handle);
            }
        }
    }

    // JOBOBJECT_BASIC_PROCESS_ID_LIST: two counts, then one pointer-sized process id per process in the job or its
    // nested jobs (Edge's sandbox nests its own).
    private static IEnumerable<int> ProcessIds(IntPtr job)
    {
        const int basicProcessIdList = 3;
        const int capacity = 256;
        var buffer = new byte[8 + (capacity * 8)];
        if (!QueryInformationJobObject(job, basicProcessIdList, buffer, buffer.Length, out _))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var listed = BitConverter.ToInt32(buffer, 4);
        return Enumerable.Range(0, listed).Select(i => (int)BitConverter.ToUInt64(buffer, 8 + (i * 8))).ToArray();
    }

    // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, whose first member is JOBOBJECT_BASIC_LIMIT_INFORMATION.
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

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr securityAttributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateJobObject(IntPtr job, uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(IntPtr job, int infoClass, byte[] info, int length, out int returned);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
