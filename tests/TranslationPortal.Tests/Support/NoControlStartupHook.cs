using System.Runtime.InteropServices;

// Run by the apphost before Program: this process joins a job allowing it alone, so WebView2 cannot start a process
// and no control can be made, wherever the machine would otherwise make one. Program then runs as the user starts it.
internal static partial class StartupHook
{
    private const int BasicLimitInformation = 2;
    private const uint LimitActiveProcess = 0x8;

    private static bool HoldToThisProcess()
    {
        if (Environment.GetEnvironmentVariable("TRANSLATIONPORTAL_NO_CONTROL_CHECK") is null)
        {
            return false;
        }

        // JOBOBJECT_BASIC_LIMIT_INFORMATION on x64: LimitFlags at 16, ActiveProcessLimit at 40.
        var limits = new byte[64];
        BitConverter.GetBytes(LimitActiveProcess).CopyTo(limits, 16);
        BitConverter.GetBytes(1u).CopyTo(limits, 40);
        var job = CreateJobObject(IntPtr.Zero, null);
        if (job == IntPtr.Zero
            || !SetInformationJobObject(job, BasicLimitInformation, limits, limits.Length)
            || !AssignProcessToJobObject(job, GetCurrentProcess()))
        {
            throw new InvalidOperationException($"No job allowing this process alone: {Marshal.GetLastWin32Error()}");
        }

        return true;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(IntPtr job, int infoClass, byte[] info, int length);
}
