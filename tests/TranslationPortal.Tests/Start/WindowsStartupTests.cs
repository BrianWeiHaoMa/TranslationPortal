using Microsoft.Win32;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// Start with Windows as the current user's startup entry alone (State: Startup on this PC, S15), over a scratch key:
/// off until turned on, <c>"&lt;exe&gt;" --tray</c> when on, no command past 260 characters, another copy's entry and one
/// this version did not write left as they are, and a moved folder's entry pointed at this copy only when its old
/// executable is confirmed gone.
/// </summary>
public sealed class WindowsStartupTests : IDisposable
{
    private readonly ScratchRunKey run = new();

    public void Dispose() => run.Dispose();

    [Fact]
    public void Off_until_turned_on_then_the_entry_starts_this_copy_hidden_and_turning_off_removes_it()
    {
        var startup = new WindowsStartup(run.Path, run.Executable);
        Assert.Equal(WindowsStartupState.Off, startup.Read().State);

        var on = startup.Set(true);

        Assert.Null(on.Refusal);
        Assert.Equal(WindowsStartupState.On, on.Status.State);
        Assert.Equal($"\"{run.Executable}\" --tray", run.Value);
        Assert.Equal(RegistryValueKind.String, run.Kind);

        var off = startup.Set(false);
        Assert.Null(off.Refusal);
        Assert.Equal(WindowsStartupState.Off, off.Status.State);
        Assert.Null(run.Value);
    }

    [Theory]
    [InlineData(260, true)]
    [InlineData(261, false)]
    public void A_command_of_260_characters_is_written_and_one_of_261_refused_with_the_reason(int length, bool written)
    {
        // The command is the quoted path and " --tray": nine characters beside the path.
        var folderLength = length - 9 - @"C:\".Length - @"\TranslationPortal.exe".Length;
        var executable = $@"C:\{new string('f', folderLength)}\TranslationPortal.exe";
        var startup = new WindowsStartup(run.Path, executable);
        Assert.Equal(length, startup.Command.Length);

        var change = startup.Set(true);

        if (written)
        {
            Assert.Null(change.Refusal);
            Assert.Equal(startup.Command, run.Value);
        }
        else
        {
            Assert.Contains("261 characters", change.Refusal, StringComparison.Ordinal);
            Assert.Contains("260", change.Refusal, StringComparison.Ordinal);
            Assert.Null(run.Value);
            Assert.Equal(WindowsStartupState.Off, change.Status.State);
        }
    }

    [Fact]
    public void Another_copy_still_there_keeps_its_entry_through_a_turn_off_and_the_start_of_this_copy()
    {
        using var other = new ScratchFolder();
        var otherExecutable = other.File("TranslationPortal.exe");
        File.WriteAllText(otherExecutable, "");
        var command = $"\"{otherExecutable}\" --tray";
        run.Write(command);
        var startup = new WindowsStartup(run.Path, run.Executable);

        var status = startup.Read();
        Assert.Equal(WindowsStartupState.OtherInstallation, status.State);
        Assert.Contains(other.Path, status.Note, StringComparison.OrdinalIgnoreCase);

        startup.RepairMovedFolder();
        Assert.Equal(command, run.Value);
        Assert.Null(startup.Set(false).Refusal);
        Assert.Equal(command, run.Value);

        // Turned on here, the user's choice replaces it.
        Assert.Equal(WindowsStartupState.On, startup.Set(true).Status.State);
        Assert.Equal(startup.Command, run.Value);
    }

    [Fact]
    public void An_entry_for_a_folder_that_is_gone_is_pointed_at_this_copy_when_it_starts()
    {
        using var moved = new ScratchFolder();
        run.Write($"\"{moved.File(@"old\TranslationPortal.exe")}\" --tray");
        var startup = new WindowsStartup(run.Path, run.Executable);
        Assert.Equal(WindowsStartupState.Moved, startup.Read().State);

        startup.RepairMovedFolder();

        Assert.Equal(startup.Command, run.Value);
        Assert.Equal(WindowsStartupState.On, startup.Read().State);
    }

    [Fact]
    public void An_entry_on_a_drive_that_is_not_there_now_is_another_copy_and_left_as_it_is()
    {
        // An unplugged disk: a drive letter this PC has no volume for.
        var assigned = DriveInfo.GetDrives().Select(drive => char.ToUpperInvariant(drive.Name[0])).ToHashSet();
        var letter = Enumerable.Range('D', 'Z' - 'D' + 1).Select(c => (char)c).Last(c => !assigned.Contains(c));
        var command = $"\"{letter}:\\Portable\\TranslationPortal\\TranslationPortal.exe\" --tray";
        run.Write(command);
        var startup = new WindowsStartup(run.Path, run.Executable);
        Assert.Equal(WindowsStartupState.OtherInstallation, startup.Read().State);

        startup.RepairMovedFolder();

        Assert.Equal(command, run.Value);
    }

    [Theory]
    [InlineData(@"C:\Apps\TranslationPortal\TranslationPortal.exe --tray")]
    [InlineData("\"C:\\Gone\\TranslationPortal.exe\"")]
    [InlineData("\"C:\\Gone\\TranslationPortal.exe\" --tray --other")]
    [InlineData("\"C:\\Gone\\Other.exe\" --tray")]
    [InlineData("\"Gone\\TranslationPortal.exe\" --tray")]
    [InlineData("")]
    public void An_entry_this_version_did_not_write_is_said_and_left_as_it_is(string command)
    {
        run.Write(command);
        var startup = new WindowsStartup(run.Path, run.Executable);

        var status = startup.Read();
        Assert.Equal(WindowsStartupState.Unrecognized, status.State);
        Assert.NotNull(status.Note);

        startup.RepairMovedFolder();
        Assert.Null(startup.Set(false).Refusal);
        Assert.Equal(command, run.Value);
    }

    [Fact]
    public void An_entry_that_is_no_text_is_not_recognized_and_left_as_it_is()
    {
        run.Write(1, RegistryValueKind.DWord);
        var startup = new WindowsStartup(run.Path, run.Executable);

        Assert.Equal(WindowsStartupState.Unrecognized, startup.Read().State);
        startup.RepairMovedFolder();
        Assert.Equal(1, run.Value);
    }

    [Fact]
    public void A_key_that_cannot_be_read_is_said_and_neither_changed_nor_repaired()
    {
        using var moved = new ScratchFolder();
        var command = $"\"{moved.File(@"old\TranslationPortal.exe")}\" --tray";
        run.Write(command);
        var startup = new WindowsStartup(run.Path, run.Executable);

        using (run.DenyReading())
        {
            var status = startup.Read();
            Assert.Equal(WindowsStartupState.Unreadable, status.State);
            Assert.NotNull(status.Note);
            startup.RepairMovedFolder();
            var change = startup.Set(true);
            Assert.NotNull(change.Refusal);
            Assert.Equal(WindowsStartupState.Unreadable, change.Status.State);
        }

        Assert.Equal(command, run.Value);
    }
}
