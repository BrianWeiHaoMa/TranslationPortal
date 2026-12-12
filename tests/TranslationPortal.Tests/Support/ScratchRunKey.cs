using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// A key of its own under <c>HKEY_CURRENT_USER</c> standing in for the current user's <c>Run</c> key, deleted when
/// disposed, so no check reads or changes this PC's own startup entries; with an executable path in a scratch folder.
/// </summary>
public sealed class ScratchRunKey : IDisposable
{
    public const string ValueName = "TranslationPortal";

    private const string Parent = @"Software\TranslationPortal.Tests";
    private readonly CleanupSteps cleanup = new();
    private readonly ScratchFolder folder = null!;

    public ScratchRunKey()
    {
        try
        {
            folder = cleanup.Own(new ScratchFolder());
            Path = $@"{Parent}\{Guid.NewGuid():N}";
            cleanup.Add(DeleteKey);
            Registry.CurrentUser.CreateSubKey(Path).Dispose();
            Executable = folder.File("TranslationPortal.exe");
        }
        catch (Exception e)
        {
            cleanup.RollBack(e);
        }
    }

    /// <summary>The key, under <c>HKEY_CURRENT_USER</c>.</summary>
    public string Path { get; } = null!;

    /// <summary>Where this copy's executable is said to be; no file is there unless a check puts one.</summary>
    public string Executable { get; } = null!;

    /// <summary>The folder <see cref="Executable"/> is in.</summary>
    public ScratchFolder Folder => folder;

    /// <summary>The value as it reads now, or null when there is none.</summary>
    public object? Value
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Path);
            return key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        }
    }

    public RegistryValueKind Kind
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Path)!;
            return key.GetValueKind(ValueName);
        }
    }

    public void Write(object value, RegistryValueKind kind = RegistryValueKind.String)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Path, writable: true)!;
        key.SetValue(ValueName, value, kind);
    }

    /// <summary>Denies the current user reading the key's values until disposed.</summary>
    public IDisposable DenyReading()
    {
        var rule = new RegistryAccessRule(WindowsIdentity.GetCurrent().User!, RegistryRights.QueryValues, AccessControlType.Deny);
        ChangeRules(security => security.AddAccessRule(rule));
        return new Undo(() => ChangeRules(security => security.RemoveAccessRule(rule)));
    }

    /// <summary>Deletes the key, then the folder, attempting both whatever fails.</summary>
    public void Dispose() => cleanup.Run();

    private void DeleteKey()
    {
        Registry.CurrentUser.DeleteSubKeyTree(Path, throwOnMissingSubKey: false);
        try
        {
            // Refused while another check's key is still under it; the last one out removes it.
            Registry.CurrentUser.DeleteSubKey(Parent, throwOnMissingSubKey: false);
        }
        catch (InvalidOperationException)
        {
        }
    }

    // The owner may always change the key's rules, whatever they deny.
    private void ChangeRules(Action<RegistrySecurity> change)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ReadPermissions | RegistryRights.ChangePermissions)!;
        var security = key.GetAccessControl();
        change(security);
        key.SetAccessControl(security);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
