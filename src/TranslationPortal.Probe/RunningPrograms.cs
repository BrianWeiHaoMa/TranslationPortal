using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TranslationPortal.Probe;

/// <summary>One running process: its identifier, its parent's, and its executable's file name.</summary>
public readonly record struct RunningProcess(int Id, int ParentId, string FileName);

/// <summary>Finds the program the user named among the running processes.</summary>
public static class RunningPrograms
{
    private const uint SnapProcesses = 0x2;

    /// <summary>
    /// The processes of the program named <paramref name="name"/> (its executable's file name, with or without
    /// <c>.exe</c>, ignoring case) descended from no other process of it, through processes of any name: a program such
    /// as a browser or a call app runs as one such process and the processes it started, and include-tree capture of
    /// that one covers them all.
    /// </summary>
    public static IReadOnlyList<RunningProcess> Roots(IReadOnlyList<RunningProcess> processes, string name)
    {
        var fileName = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : name + ".exe";
        var byId = processes.GroupBy(p => p.Id).ToDictionary(group => group.Key, group => group.First());
        bool Named(RunningProcess p) => string.Equals(p.FileName, fileName, StringComparison.OrdinalIgnoreCase);
        bool HasNamedAncestor(RunningProcess p)
        {
            // A parent's number can since have been reused by a younger process: the walk stops at any repeat.
            var seen = new HashSet<int> { p.Id };
            for (var at = p; byId.TryGetValue(at.ParentId, out var parent) && seen.Add(parent.Id); at = parent)
            {
                if (Named(parent))
                {
                    return true;
                }
            }

            return false;
        }

        return processes.Where(p => Named(p) && !HasNamedAncestor(p)).ToList();
    }

    /// <summary>
    /// The one process to capture for the program the user named, by file name or by process number; null, with
    /// <paramref name="words"/> saying why, when none or several fit.
    /// </summary>
    public static RunningProcess? Find(string name, out string words)
    {
        var processes = Now();
        if (int.TryParse(name, out var id))
        {
            var byId = processes.Where(p => p.Id == id).ToList();
            words = byId.Count == 1 ? $"process {id} ({byId[0].FileName})" : $"Found no running process numbered {id}.";
            return byId.Count == 1 ? byId[0] : null;
        }

        var roots = Roots(processes, name);
        words = roots.Count switch
        {
            0 => $"Found no running program named \"{name}\": start it first, or give its executable's file name as Task Manager's Details tab shows it.",
            1 => $"{roots[0].FileName}, process {roots[0].Id}, and the processes it started",
            _ => $"Found {roots.Count} separate programs named \"{name}\" (processes {string.Join(", ", roots.Select(p => p.Id))}): run again with each number in turn.",
        };
        return roots.Count == 1 ? roots[0] : null;
    }

    /// <summary>Every process running now, as Windows' process snapshot lists it.</summary>
    public static IReadOnlyList<RunningProcess> Now()
    {
        var processes = new List<RunningProcess>();
        using var snapshot = CreateToolhelp32Snapshot(SnapProcesses, 0);
        if (snapshot.IsInvalid)
        {
            return processes;
        }

        var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
        for (var more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry))
        {
            processes.Add(new RunningProcess((int)entry.ProcessId, (int)entry.ParentProcessId, entry.ExeFile));
        }

        return processes;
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
}
