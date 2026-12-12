using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Deletes a folder a check owns and everything in it, touching nothing outside it: a junction or symbolic link is
/// removed itself and never followed, and a file is unlinked without clearing its read-only attribute, which a hard link
/// shares with its original. What another process holds open is waited for once; what still cannot be deleted then is
/// named in the failure.
/// </summary>
internal static class ScratchDeletion
{
    private const uint DeleteAccess = 0x00010000;
    private const uint ShareAll = 0x7;
    private const uint OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000;
    private const uint OpenReparsePoint = 0x00200000;
    private const int FileDispositionInfoEx = 21;
    private const uint DispositionDelete = 0x1;
    private const uint DispositionPosixSemantics = 0x2;
    private const uint DispositionIgnoreReadOnly = 0x10;

    public static void Delete(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        // A folder that is itself a link is removed as a link, its target left alone.
        if (File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))
        {
            var unlinked = new List<string>();
            Unlink(folder, unlinked);
            Fail(folder, unlinked, holders: null);
            return;
        }

        var failures = DeleteTree(folder);
        string? holders = null;
        if (failures.Count > 0 && Directory.Exists(folder))
        {
            // A window's WebView2 browser processes end a moment after it closes, holding its data folder's files until
            // then; only another process's hold is waited for, so a file this process left open still fails here.
            try
            {
                FileHolders.WaitUntilEnded(folder, EventWait.Limit);
            }
            catch (IOException e)
            {
                holders = e.Message;
            }

            failures = DeleteTree(folder);
        }

        Fail(folder, failures, holders);
    }

    private static void Fail(string folder, List<string> failures, string? holders)
    {
        if (Path.Exists(folder))
        {
            throw new IOException(
                $"{folder} could not be deleted; still there: {string.Join("; ", failures.Take(10))}{(failures.Count > 10 ? $"; and {failures.Count - 10} more" : "")}"
                + (holders is null ? "" : $". {holders}"));
        }
    }

    // Children first, deepest first; each failure is the path and why, and the rest is still attempted.
    private static List<string> DeleteTree(string directory)
    {
        var failures = new List<string>();
        string[] entries;
        try
        {
            entries = Directory.GetFileSystemEntries(directory);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            failures.Add($"{directory} ({e.Message})");
            entries = [];
        }

        foreach (var entry in entries)
        {
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(entry);
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                // Deleted meanwhile, as by the process that made it.
                continue;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                failures.Add($"{entry} ({e.Message})");
                continue;
            }

            if (attributes.HasFlag(FileAttributes.Directory) && !attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                failures.AddRange(DeleteTree(entry));
            }
            else
            {
                Unlink(entry, failures);
            }
        }

        Unlink(directory, failures);
        return failures;
    }

    // Removes the name itself, as it is: the link, not what it points to, and a read-only file without changing it.
    private static void Unlink(string path, List<string> failures)
    {
        using var handle = CreateFile(LongPath(path), DeleteAccess, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            // Already gone, as a folder emptied by a link's own removal or a file a process deleted on exit.
            if (error is not (2 or 3))
            {
                failures.Add($"{path} ({new Win32Exception(error).Message})");
            }

            return;
        }

        var disposition = DispositionDelete | DispositionPosixSemantics | DispositionIgnoreReadOnly;
        if (!SetFileInformationByHandle(handle, FileDispositionInfoEx, ref disposition, sizeof(uint)))
        {
            failures.Add($"{path} ({new Win32Exception(Marshal.GetLastPInvokeError()).Message})");
        }
    }

    // The long-path form: a check's folders can nest past MAX_PATH, which CreateFileW refuses otherwise.
    private static string LongPath(string path)
    {
        var full = Path.GetFullPath(path);
        return full.StartsWith(@"\\?\", StringComparison.Ordinal) ? full
            : full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..]
            : @"\\?\" + full;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(
        string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int informationClass, ref uint information, uint size);
}
