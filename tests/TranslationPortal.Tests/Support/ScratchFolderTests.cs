using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Where a check's scratch folder lies and what deleting it touches: only this run's own folder under the temporary
/// root, never what a link in it points to, and never another run's folder; what cannot be deleted is named.
/// </summary>
public sealed class ScratchFolderTests
{
    [Fact]
    public void A_default_scratch_folder_lies_in_this_runs_own_folder_which_its_children_inherit()
    {
        using var folder = new ScratchFolder();

        Assert.Equal(ScratchFolder.RunFolder, Path.GetDirectoryName(folder.Path));
        Assert.Equal(ScratchFolder.EveryRunsFolder, Path.GetDirectoryName(ScratchFolder.RunFolder));
        Assert.StartsWith("run-", Path.GetFileName(ScratchFolder.RunFolder), StringComparison.Ordinal);
        Assert.Equal(ScratchFolder.RunFolder, Environment.GetEnvironmentVariable(ScratchFolder.RootVariable));
    }

    [Fact]
    public void A_child_process_puts_its_scratch_in_the_inherited_folder_and_leaves_deleting_it_to_the_parent()
    {
        using var parent = new ScratchFolder();
        var inherited = parent.File("inherited");

        var (folder, owned) = ScratchFolder.OpenRunFolder(inherited, parent.File("every-run"));

        Assert.Equal(inherited, folder);
        Assert.False(owned);
        Assert.True(Directory.Exists(inherited));
        Assert.False(Directory.Exists(parent.File("every-run")));
    }

    [Fact]
    public void Ending_a_run_deletes_its_own_folder_and_leaves_another_runs_folder_and_their_parent()
    {
        using var temporary = new ScratchFolder();
        var everyRuns = temporary.File("TranslationPortal.Tests");
        var (run, owned) = ScratchFolder.OpenRunFolder(null, everyRuns);
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(run, "left-by-a-check")).FullName, "file.txt"), "left");
        var other = Directory.CreateDirectory(Path.Combine(everyRuns, "another-run")).FullName;
        File.WriteAllText(Path.Combine(other, "keep.txt"), "kept");

        ScratchFolder.EndRun(run, everyRuns);

        Assert.True(owned);
        Assert.False(Directory.Exists(run));
        Assert.Equal("kept", File.ReadAllText(Path.Combine(other, "keep.txt")));

        Directory.Delete(other, recursive: true);
        var (alone, _) = ScratchFolder.OpenRunFolder(null, everyRuns);
        ScratchFolder.EndRun(alone, everyRuns);
        Assert.False(Directory.Exists(everyRuns));
    }

    [Fact]
    public void Deleting_removes_a_junction_and_a_hard_link_without_touching_their_targets_or_the_targets_attributes_and_access()
    {
        using var outside = new ScratchFolder();
        var targetFolder = Directory.CreateDirectory(outside.File("target-folder")).FullName;
        File.WriteAllText(Path.Combine(targetFolder, "inside.txt"), "inside");
        var original = outside.File("original.txt");
        File.WriteAllText(original, "original");
        File.SetAttributes(original, FileAttributes.ReadOnly);
        // Windows requires WriteAttributes on a non-elevated user to create a hard link or unlink a read-only file
        // with FILE_DISPOSITION_IGNORE_READONLY_ATTRIBUTE; denying data/permission writes still guards the target
        // while the attribute and ACL checks below catch any deletion that clears ReadOnly or alters access.
        var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.WriteData | FileSystemRights.ChangePermissions, AccessControlType.Deny);
        var security = new FileInfo(original).GetAccessControl();
        security.AddAccessRule(rule);
        new FileInfo(original).SetAccessControl(security);
        try
        {
            var scratch = new ScratchFolder(outside.Path);
            MakeJunction(scratch.File("junction"), targetFolder);

            Assert.True(CreateHardLink(scratch.File("linked.txt"), original, IntPtr.Zero), $"The hard link was not made: {Marshal.GetLastPInvokeError()}");
            // As linking left them: making the link itself marks the file for archiving.
            var attributes = File.GetAttributes(original);
            var access = new FileInfo(original).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);

            scratch.Dispose();

            Assert.False(Directory.Exists(scratch.Path));
            Assert.Equal("inside", File.ReadAllText(Path.Combine(targetFolder, "inside.txt")));
            Assert.Equal("original", File.ReadAllText(original));
            Assert.True(attributes.HasFlag(FileAttributes.ReadOnly));
            Assert.Equal(attributes, File.GetAttributes(original));
            Assert.Equal(access, new FileInfo(original).GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access));
        }
        finally
        {
            var restored = new FileInfo(original).GetAccessControl();
            restored.RemoveAccessRule(rule);
            new FileInfo(original).SetAccessControl(restored);
        }
    }

    [Fact]
    public void A_scratch_folder_replaced_by_a_junction_is_removed_as_the_junction_leaving_its_target()
    {
        using var outside = new ScratchFolder();
        var target = Directory.CreateDirectory(outside.File("target")).FullName;
        File.WriteAllText(Path.Combine(target, "outside.txt"), "outside");
        var scratch = new ScratchFolder(outside.Path);
        Directory.Delete(scratch.Path);
        MakeJunction(scratch.Path, target);

        scratch.Dispose();

        Assert.False(Path.Exists(scratch.Path));
        Assert.Equal("outside", File.ReadAllText(Path.Combine(target, "outside.txt")));
    }

    [Fact]
    public void Deleting_removes_files_nested_past_the_classic_path_limit()
    {
        var scratch = new ScratchFolder();
        var deep = scratch.Path;
        while (deep.Length < 320)
        {
            deep = Path.Combine(deep, new string('d', 40));
        }

        Directory.CreateDirectory(deep);
        File.WriteAllText(Path.Combine(deep, "deep.txt"), "deep");

        scratch.Dispose();

        Assert.False(Directory.Exists(scratch.Path));
    }

    [Fact]
    public void Deleting_removes_a_read_only_file_and_a_folder_still_denying_file_creation()
    {
        var scratch = new ScratchFolder();
        var file = scratch.File("read-only.txt");
        File.WriteAllText(file, "read only");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        // As a check that failed before restoring its fault leaves it.
        _ = scratch.DenyCreatingFiles("denied");

        scratch.Dispose();

        Assert.False(Directory.Exists(scratch.Path));
    }

    [Fact]
    public void A_file_this_process_holds_open_fails_deletion_naming_it_after_the_checks_own_failure()
    {
        var scratch = new ScratchFolder();
        var held = scratch.File("held.txt");
        using (new FileStream(held, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var failure = Assert.Throws<AggregateException>(() => Cleanup.After(
                () => throw new InvalidOperationException("The check's own failure."), scratch.Dispose));

            Assert.Equal("The check's own failure.", Assert.IsType<InvalidOperationException>(failure.InnerExceptions[0]).Message);
            Assert.Contains(held, Assert.IsType<IOException>(failure.InnerExceptions[1]).Message, StringComparison.Ordinal);
            Assert.True(File.Exists(held));
        }

        scratch.Dispose();
        Assert.False(Directory.Exists(scratch.Path));
    }

    private static void MakeJunction(string junction, string target)
    {
        using var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{target}\"") { CreateNoWindow = true, UseShellExecute = false })!;
        Assert.True(mklink.WaitForExit(EventWait.Limit) && mklink.ExitCode == 0, "The junction was not made.");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);
}
