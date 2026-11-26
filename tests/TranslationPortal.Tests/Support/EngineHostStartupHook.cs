using System.Runtime.InteropServices;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;

// Run by the child apphost before Program: the local engine with the app's own containment starts a host, the job this
// process is in is printed, and the process waits until the check kills it.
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
        var local = new RealLocalEngine(contain: EngineHostContainment.Contain, storage: storage);
        var failure = local.Engine.Prepare(CancellationToken.None).GetAwaiter().GetResult();
        Console.WriteLine(failure is null ? $"host {string.Join(" ", RealLocalEngine.Hosts())}" : $"failed {failure.Sentence}");
        Console.WriteLine($"job flags {JobLimitFlags():X} processes {string.Join(" ", JobProcesses().Order())}");
        Console.Out.Flush();
        Thread.Sleep(Timeout.Infinite);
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

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryInformationJobObject(IntPtr job, int infoClass, byte[] info, int length, out int returned);
}
