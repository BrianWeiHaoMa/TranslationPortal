using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using FileTime = System.Runtime.InteropServices.ComTypes.FILETIME;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The other processes holding files open in a folder, as Windows' Restart Manager reports them, and a wait for them to
/// end. WebView2's browser processes end a moment after their window closes, and hold its data folder's files until then.
/// </summary>
internal static class FileHolders
{
    private const int MoreData = 234;

    /// <summary>
    /// Returns once no other process holds a file in <paramref name="folder"/>; throws naming them if some still do
    /// after <paramref name="limit"/>. This process's own open files are not waited for.
    /// </summary>
    public static void WaitUntilEnded(string folder, TimeSpan limit)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var holders = Find(folder);
            if (holders.Count == 0)
            {
                return;
            }

            try
            {
                foreach (var holder in holders)
                {
                    var remaining = limit - waited.Elapsed;
                    if (remaining <= TimeSpan.Zero || !holder.WaitForExit(remaining))
                    {
                        throw new IOException(
                            $"After {limit.TotalSeconds:0} s, {string.Join(", ", holders.Select(Describe))} still held files in {folder}.");
                    }
                }
            }
            finally
            {
                foreach (var holder in holders)
                {
                    holder.Dispose();
                }
            }
        }
    }

    // A holder can end while the failure is put in words, after which its name cannot be read.
    private static string Describe(Process process)
    {
        try
        {
            return $"{process.ProcessName} ({process.Id})";
        }
        catch (InvalidOperationException)
        {
            return $"an ended process ({process.Id})";
        }
    }

    private static List<Process> Find(string folder)
    {
        var files = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).ToArray();
        if (files.Length == 0)
        {
            return [];
        }

        var key = new char[33];
        Check(RmStartSession(out var session, 0, key));
        try
        {
            Check(RmRegisterResources(session, (uint)files.Length, files, 0, IntPtr.Zero, 0, null));
            ProcessInfo[] listed = [];
            uint count = 0;
            int result;
            while ((result = RmGetList(session, out var needed, ref count, listed, out _)) == MoreData)
            {
                listed = new ProcessInfo[needed];
                count = needed;
            }

            Check(result);
            return listed.Take((int)count).Where(info => info.Process.ProcessId != Environment.ProcessId).Select(Open).OfType<Process>().ToList();
        }
        finally
        {
            _ = RmEndSession(session);
        }
    }

    // Null when the process has ended, or its id now names another process started since.
    private static Process? Open(ProcessInfo info)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(info.Process.ProcessId);
        }
        catch (ArgumentException)
        {
            return null;
        }

        var started = ((long)info.Process.StartTime.dwHighDateTime << 32) | (uint)info.Process.StartTime.dwLowDateTime;
        try
        {
            if (process.StartTime.ToFileTimeUtc() == started)
            {
                return process;
            }
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // Ended meanwhile, or its start time is not readable: it cannot be told from a reuse of the id, so it is not waited for.
        }

        process.Dispose();
        return null;
    }

    private static void Check(int result)
    {
        if (result != 0)
        {
            throw new Win32Exception(result);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UniqueProcess
    {
        public int ProcessId;
        public FileTime StartTime;
    }

    // RM_PROCESS_INFO.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessInfo
    {
        public UniqueProcess Process;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string AppName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string ServiceShortName;
        public int ApplicationType;
        public uint AppStatus;
        public uint SessionId;
        [MarshalAs(UnmanagedType.Bool)]
        public bool Restartable;
    }

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmStartSession(out uint session, int flags, [Out] char[] key);

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
    private static extern int RmRegisterResources(uint session, uint fileCount, string[] files, uint applicationCount, IntPtr applications, uint serviceCount, string[]? services);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] ProcessInfo[] info, out uint rebootReasons);

    [DllImport("rstrtmgr.dll")]
    private static extern int RmEndSession(uint session);
}
