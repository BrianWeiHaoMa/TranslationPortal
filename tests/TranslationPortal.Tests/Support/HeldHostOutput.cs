using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Holds open a copy of a running host's standard output until disposed, so once the host process exits this process
/// does not read its output's end: the moment between a host's death and its reader seeing it, held still.
/// </summary>
internal sealed class HeldHostOutput : IDisposable
{
    private const uint QueryInformation = 0x0400;
    private const uint ReadMemory = 0x0010;
    private const uint DuplicateHandles = 0x0040;
    private const uint SameAccess = 0x2;

    // x64 offsets: PEB.ProcessParameters, and RTL_USER_PROCESS_PARAMETERS.StandardOutput.
    private const int ProcessParametersOffset = 0x20;
    private const int StandardOutputOffset = 0x28;

    private IntPtr copy;

    public HeldHostOutput(int hostId)
    {
        using var host = Process.GetProcessById(hostId);
        var opened = OpenProcess(QueryInformation | ReadMemory | DuplicateHandles, false, hostId);
        Assert.NotEqual(IntPtr.Zero, opened);
        try
        {
            var basic = default(ProcessBasicInformation);
            Assert.Equal(0, NtQueryInformationProcess(opened, 0, ref basic, Marshal.SizeOf<ProcessBasicInformation>(), out _));
            var parameters = ReadPointer(opened, basic.PebBaseAddress + ProcessParametersOffset);
            var output = ReadPointer(opened, parameters + StandardOutputOffset);
            Assert.True(DuplicateHandle(opened, output, GetCurrentProcess(), out copy, 0, false, SameAccess), $"Host {hostId}'s output could not be held.");
        }
        finally
        {
            CloseHandle(opened);
        }
    }

    public void Dispose()
    {
        if (copy != IntPtr.Zero)
        {
            CloseHandle(copy);
            copy = IntPtr.Zero;
        }
    }

    private static IntPtr ReadPointer(IntPtr process, IntPtr at)
    {
        var buffer = new byte[IntPtr.Size];
        Assert.True(ReadProcessMemory(process, at, buffer, buffer.Length, out _), "The host's process parameters could not be read.");
        return (IntPtr)BitConverter.ToInt64(buffer);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessBasicInformation
    {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueProcessId;
        public IntPtr InheritedFromUniqueProcessId;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int informationClass, ref ProcessBasicInformation information, int length, out int returned);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, int size, out IntPtr read);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DuplicateHandle(IntPtr sourceProcess, IntPtr source, IntPtr targetProcess, out IntPtr target, uint access, bool inherit, uint options);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
