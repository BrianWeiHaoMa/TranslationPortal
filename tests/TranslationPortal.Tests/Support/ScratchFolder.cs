using System.Security.AccessControl;
using System.Security.Principal;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// An empty folder of its own for one check, deleted afterwards. Unless a parent is named, it lies in this run's own
/// folder, <c>TranslationPortal.Tests\&lt;run&gt;</c> under the temporary root, which the run's end deletes, or in the folder
/// <see cref="RootVariable"/> names when a check's child process inherits it.
/// </summary>
public sealed class ScratchFolder : IDisposable
{
    /// <summary>Names the folder a process's default scratch folders go in; set for this run's children once it has one.</summary>
    public const string RootVariable = "TRANSLATIONPORTAL_TESTS_SCRATCH";

    private static readonly Lock Opening = new();
    private static string? runFolder;
    private static bool ownsRunFolder;

    public ScratchFolder()
        : this(RunFolder)
    {
    }

    /// <summary>A scratch folder inside <paramref name="parent"/>, as on the volume of files to be hard-linked into it.</summary>
    public ScratchFolder(string parent)
    {
        // Short, so a child's scratch folder inside a check's, and a model file inside that, stay within the 260 characters
        // native libraries accept even under a deep temporary root.
        Path = System.IO.Path.Combine(parent, Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(Path);
    }

    /// <summary>Where every run's own folder lies; only the run's end removes it, and only once no run's folder is left in it.</summary>
    public static string EveryRunsFolder => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TranslationPortal.Tests");

    /// <summary>This process's folder for default scratch folders, made at first use.</summary>
    public static string RunFolder
    {
        get
        {
            lock (Opening)
            {
                if (runFolder is null)
                {
                    (runFolder, ownsRunFolder) = OpenRunFolder(Environment.GetEnvironmentVariable(RootVariable), EveryRunsFolder);
                    if (ownsRunFolder)
                    {
                        // Child processes this run starts inherit it, so their scratch folders are this run's too.
                        Environment.SetEnvironmentVariable(RootVariable, runFolder);
                    }
                }

                return runFolder;
            }
        }
    }

    /// <summary>This run's own folder, once made; null before, and in a child process using its parent run's.</summary>
    public static string? OwnedRunFolder
    {
        get
        {
            lock (Opening)
            {
                return ownsRunFolder ? runFolder : null;
            }
        }
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    /// <summary>
    /// Once every check has run: deletes this run's own folder, failing naming what could not be deleted, then
    /// <see cref="EveryRunsFolder"/> only if no other run's folder is in it. A folder inherited from a parent run is the
    /// parent's to delete.
    /// </summary>
    public static void EndRun()
    {
        if (OwnedRunFolder is { } folder)
        {
            EndRun(folder, EveryRunsFolder);
        }
    }

    /// <summary>Deletes <paramref name="runFolder"/>, then <paramref name="everyRunsFolder"/> only if that left it empty.</summary>
    internal static void EndRun(string runFolder, string everyRunsFolder)
    {
        ScratchDeletion.Delete(runFolder);
        try
        {
            // Not recursive: another run's folder, or what an earlier run left, is never this run's to delete.
            Directory.Delete(everyRunsFolder);
        }
        catch (IOException)
        {
            // Not empty: another run's folder is in it.
        }
    }

    /// <summary>
    /// The folder a process's default scratch folders go in, made now, and whether the process owns it: the one
    /// <paramref name="inherited"/> names, a parent run's, or else a new one of its own in <paramref name="everyRunsFolder"/>.
    /// </summary>
    internal static (string Folder, bool Owned) OpenRunFolder(string? inherited, string everyRunsFolder)
    {
        if (inherited is { Length: > 0 })
        {
            return (Directory.CreateDirectory(inherited).FullName, false);
        }

        var folder = System.IO.Path.Combine(everyRunsFolder, $"run-{Guid.NewGuid():N}");
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Directory.CreateDirectory(folder);
                return (folder, true);
            }
            catch (DirectoryNotFoundException) when (attempt < 10)
            {
                // Another run's end removed the shared parent between its creation and this folder's: make both again.
            }
        }
    }

    /// <summary>
    /// Denies the current user creating files in the folder, or in its subfolder <paramref name="within"/>, created if
    /// absent, until the result is disposed: a real file-system fault.
    /// </summary>
    public IDisposable DenyCreatingFiles(string? within = null)
    {
        var directory = Directory.CreateDirectory(within is null ? Path : System.IO.Path.Combine(Path, within));
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles, AccessControlType.Deny);
        var security = directory.GetAccessControl();
        security.AddAccessRule(rule);
        directory.SetAccessControl(security);
        return new Restore(() =>
        {
            var restored = directory.GetAccessControl();
            restored.RemoveAccessRule(rule);
            directory.SetAccessControl(restored);
        });
    }

    public void Dispose() => ScratchDeletion.Delete(Path);

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
