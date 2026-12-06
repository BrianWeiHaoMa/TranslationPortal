using System.Security.AccessControl;
using System.Security.Principal;

namespace TranslationPortal.Tests.Support;

/// <summary>An empty folder of its own for one check, deleted afterwards.</summary>
public sealed class ScratchFolder : IDisposable
{
    public ScratchFolder()
        : this(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TranslationPortal.Tests"))
    {
    }

    /// <summary>A scratch folder inside <paramref name="parent"/>, as on the volume of files to be hard-linked into it.</summary>
    public ScratchFolder(string parent)
    {
        Path = System.IO.Path.Combine(parent, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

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

    public void Dispose()
    {
        if (!Directory.Exists(Path))
        {
            return;
        }

        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // A window's WebView2 browser processes end a moment after it closes, holding its data folder's files until
            // then; only another process's hold is waited for, so a file this process left open still fails here.
            FileHolders.WaitUntilEnded(Path, TimeSpan.FromSeconds(20));
            Directory.Delete(Path, recursive: true);
        }
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
