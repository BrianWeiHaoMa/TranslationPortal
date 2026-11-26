using System.Runtime.InteropServices;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

// Run by the child apphost before Program: inside a job refusing breakaway, as a launcher's can be, a process is started
// the way the app opens a web address; the local engine with the app's own containment starts a host; another such
// process is started; the job this process is in is printed, and the process waits until the check kills it.
internal static partial class StartupHook
{
    private const int BasicProcessIdList = 3;
    private const int ExtendedLimitInformation = 9;

    private static void RunEngineHostCheck()
    {
        if (Environment.GetEnvironmentVariable("TRANSLATIONPORTAL_ENGINE_HOST_CHECK") is null)
        {
            return;
        }

        // The host inherits this environment: it runs no hook of its own.
        Environment.SetEnvironmentVariable("DOTNET_STARTUP_HOOKS", null);
        Environment.SetEnvironmentVariable("TRANSLATIONPORTAL_ENGINE_HOST_CHECK", null);
        var storage = new ScratchFolder();
        Console.WriteLine($"scratch {storage.Path}");
        var launcher = CreateJobObject(IntPtr.Zero, null);
        if (launcher == IntPtr.Zero || !AssignProcessToJobObject(launcher, GetCurrentProcess()))
        {
            throw new InvalidOperationException($"No job refusing breakaway: {Marshal.GetLastWin32Error()}");
        }

        Console.WriteLine($"before {StartWayAddressesOpen()}");
        var local = new RealLocalEngine(contain: EngineHostContainment.Contain, storage: storage);
        var failure = local.Engine.Prepare(CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine(failure is null ? $"host {string.Join(" ", RealLocalEngine.Hosts())}" : $"failed {failure.Sentence}");
        Console.WriteLine($"opened {StartWayAddressesOpen()}");
        Console.WriteLine($"job flags {JobLimitFlags():X} processes {string.Join(" ", JobProcesses().Order())}");
        Console.Out.Flush();
        Thread.Sleep(Timeout.Infinite);
    }

    // A harmless program that ends on its own, started as the app starts its browser opener; "none" when it did not start.
    private static string StartWayAddressesOpen()
    {
        var ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");
        return BrowserOpening.StartOutsideTheJob(ping, $"\"{ping}\" -n 60 127.0.0.1")?.ToString() ?? "none";
    }

    // The innermost job this process is in.
    private static uint JobLimitFlags()
    {
        var buffer = new byte[144];
        return QueryInformationJobObject(IntPtr.Zero, ExtendedLimitInformation, buffer, buffer.Length, out _)
            ? BitConverter.ToUInt32(buffer, 16)
            : 0;
    }

    private static IEnumerable<ulong> JobProcesses()
    {
        var buffer = new byte[8 + (64 * 8)];
        if (!QueryInformationJobObject(IntPtr.Zero, BasicProcessIdList, buffer, buffer.Length, out _))
        {
            return [];
        }

        var listed = BitConverter.ToInt32(buffer, 4);
        return Enumerable.Range(0, listed).Select(i => BitConverter.ToUInt64(buffer, 8 + (i * 8)));
    }

    // A job with no limits, which refuses breakaway.
    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr securityAttributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(IntPtr job, int infoClass, byte[] info, int length, out int returned);
}
