using System.Diagnostics;
using Xunit.Sdk;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// A check's child process writes its temporary files only in a folder the check owns, and is ended, with what it
/// started, and waited for before that folder is deleted, however the check ends.
/// </summary>
public sealed class ChildProcessTests
{
    private static string Ping => Path.Combine(Environment.SystemDirectory, "PING.EXE");

    [Fact]
    public void A_childs_temporary_and_scratch_folders_lie_in_its_own_folder_which_disposing_deletes()
    {
        var start = Command("echo %TEMP%& echo %TMP%& echo %TRANSLATIONPORTAL_TESTS_SCRATCH%& echo left> \"%TEMP%\\left.txt\"");
        string folder;
        using (var child = new ChildProcess(start))
        {
            folder = child.TemporaryFolder;
            var said = child.Process.StandardOutput.ReadToEnd();
            child.Exits(EventWait.Limit, "The command");

            Assert.Equal([folder, folder, folder], said.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            Assert.True(File.Exists(Path.Combine(folder, "left.txt")));
            Assert.Equal(ScratchFolder.RunFolder, Path.GetDirectoryName(folder));
        }

        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void A_child_running_past_its_limit_has_exited_when_the_check_fails()
    {
        using var child = new ChildProcess(new ProcessStartInfo(Ping, "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });

        Assert.Throws<FailException>(() => child.Exits(TimeSpan.FromMilliseconds(100), "PING"));

        Assert.True(child.Process.HasExited, "The child was killed but not waited for.");
    }

    [Fact]
    public void Disposing_a_running_child_ends_what_it_started_before_deleting_its_folder()
    {
        // PING, started by the command, holds a file in the child's folder open until it ends.
        using var child = new ChildProcess(Command($"\"{Ping}\" -n 60 127.0.0.1 > \"%TEMP%\\held.txt\""));
        var held = Path.Combine(child.TemporaryFolder, "held.txt");
        // PING has written its first line.
        Assert.True(SpinWait.SpinUntil(() => File.Exists(held) && new FileInfo(held).Length > 0, EventWait.Limit), "PING did not start.");

        // Deletion fails, naming the file, while a process the child started still holds it.
        child.Dispose();

        Assert.False(Directory.Exists(child.TemporaryFolder));
    }

    private static ProcessStartInfo Command(string command) => new("cmd.exe", $"/d /s /c \"{command}\"")
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
    };
}
