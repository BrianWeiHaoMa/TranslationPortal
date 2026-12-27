using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// What the installed copy does for the per-user installer (T4, Uninstalling): refuses while any copy runs, saying to quit
/// it when there is an interface; on an uninstall, removes a Start with Windows entry naming this copy but not another
/// copy's, removes the crash-report exclusions, and deletes the data folder only when a person is asked and says yes.
/// </summary>
[Collection(OneCopyPlace.Name)]
public sealed class InstallerRequestsTests : IDisposable
{
    private const string ExcludedList = @"Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications";
    private const string WithInterface = "5";
    private const string NoInterface = "2";

    private readonly ScratchRunKey run = new();
    private readonly ScratchFolder data = new();
    private readonly string[] exclusions = [$"TranslationPortal.Tests.{Guid.NewGuid():N}.exe", $"TranslationPortal.Tests.{Guid.NewGuid():N}.exe"];
    private readonly List<string> asked = [];
    private readonly List<string> told = [];
    private Action whileAsked = () => { };

    public void Dispose()
    {
        try
        {
            foreach (var name in exclusions)
            {
                _ = WerRemoveExcludedApplication(name, bAllUsers: false);
            }

            data.Dispose();
        }
        finally
        {
            run.Dispose();
        }
    }

    [Theory]
    [InlineData(WithInterface, true)]
    [InlineData(NoInterface, false)]
    public void The_check_refuses_while_a_copy_runs_saying_to_quit_it_only_with_an_interface(string uiLevel, bool tells)
    {
        using (var running = OneCopy.TryTake())
        {
            Assert.NotNull(running);

            Assert.Equal(InstallerRequests.CopyRunning, Request(InstallerRequests.CheckArgument, uiLevel));
            Assert.Equal(tells ? [InstallerRequests.QuitFirst] : [], told);
        }

        told.Clear();
        Assert.Equal(Program.Ended, Request(InstallerRequests.CheckArgument, uiLevel));
        Assert.Empty(told);
        Assert.Empty(asked);
    }

    [Fact]
    public void The_check_takes_no_place_of_its_own()
    {
        Assert.Equal(Program.Ended, Request(InstallerRequests.CheckArgument, WithInterface));

        using var after = OneCopy.TryTake();
        Assert.NotNull(after);
    }

    [Fact]
    public void Removal_deletes_the_startup_entry_naming_this_copy_and_the_crash_report_exclusions()
    {
        File.WriteAllText(run.Executable, "");
        run.Write($"\"{run.Executable}\" --tray");
        foreach (var name in exclusions)
        {
            CrashReportExclusion.Exclude(name);
        }

        Assert.Equal(Program.Ended, Request(InstallerRequests.RemoveArgument, NoInterface, answer: true));

        Assert.Null(run.Value);
        using var list = Registry.CurrentUser.OpenSubKey(ExcludedList);
        Assert.All(exclusions, name => Assert.DoesNotContain(name, list?.GetValueNames() ?? [], StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_executable_answers_the_installers_check_before_it_would_start_a_copy()
    {
        Assert.Equal(Program.Ended, RunExecutable(InstallerRequests.CheckArgument, NoInterface));
        using var running = OneCopy.TryTake();
        Assert.NotNull(running);

        Assert.Equal(InstallerRequests.CopyRunning, RunExecutable(InstallerRequests.CheckArgument, NoInterface));
    }

    [Fact]
    public void Removal_while_a_copy_started_after_the_check_runs_fails_and_leaves_everything()
    {
        File.WriteAllText(run.Executable, "");
        run.Write($"\"{run.Executable}\" --tray");
        CrashReportExclusion.Exclude(exclusions[0]);
        using var running = OneCopy.TryTake();
        Assert.NotNull(running);

        Assert.Equal(InstallerRequests.CopyRunning, Request(InstallerRequests.RemoveArgument, WithInterface, answer: true));

        Assert.Equal([InstallerRequests.QuitFirst], told);
        Assert.Empty(asked);
        Assert.NotNull(run.Value);
        Assert.True(Directory.Exists(data.Path));
        using var list = Registry.CurrentUser.OpenSubKey(ExcludedList);
        Assert.Contains(exclusions[0], list!.GetValueNames(), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_copy_started_while_the_data_question_waits_finds_the_place_taken_until_the_removal_ends()
    {
        bool? started = null;
        whileAsked = () => started = OneCopyTests.OnAnotherThread(() =>
        {
            using var copy = OneCopy.TryTake();
            return copy is not null;
        });

        Assert.Equal(Program.Ended, Request(InstallerRequests.RemoveArgument, WithInterface, answer: true));

        Assert.False(started);
        Assert.False(Directory.Exists(data.Path));
        OneCopyTests.TakeOrFail().Dispose();
    }

    [Fact]
    public void Removal_leaves_the_startup_entry_of_a_portable_copy_that_is_not_there_now()
    {
        // Moved or renamed for now, or on a share that is offline: never this copy's, and never looked at.
        var portable = run.Folder.File(@"elsewhere\TranslationPortal.exe");
        run.Write($"\"{portable}\" --tray");

        Assert.Equal(Program.Ended, Request(InstallerRequests.RemoveArgument, NoInterface));

        Assert.Equal($"\"{portable}\" --tray", run.Value);
    }

    [Fact]
    public void Removal_leaves_the_startup_entry_of_a_portable_copy_elsewhere()
    {
        using var elsewhere = new ScratchFolder();
        var portable = elsewhere.File("TranslationPortal.exe");
        File.WriteAllText(portable, "");
        run.Write($"\"{portable}\" --tray");

        Assert.Equal(Program.Ended, Request(InstallerRequests.RemoveArgument, WithInterface, answer: false));

        Assert.Equal($"\"{portable}\" --tray", run.Value);
    }

    [Fact]
    public void Removal_without_an_interface_keeps_the_data_folder_and_asks_nothing()
    {
        var settings = data.File("settings.json");
        File.WriteAllText(settings, "{}");

        Assert.Equal(Program.Ended, Request(InstallerRequests.RemoveArgument, NoInterface, answer: true));

        Assert.True(File.Exists(settings));
        Assert.Empty(asked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Removal_with_an_interface_asks_once_naming_what_the_folder_holds_and_deletes_it_only_on_yes(bool yes)
    {
        Directory.CreateDirectory(Path.Combine(data.Path, "models"));
        File.WriteAllText(Path.Combine(data.Path, "models", "model.bin"), "model");

        Assert.Equal(Program.Ended, Request(InstallerRequests.RemoveArgument, WithInterface, answer: yes));

        var question = Assert.Single(asked);
        Assert.Contains(data.Path, question, StringComparison.Ordinal);
        Assert.Contains("profiles, settings, cloud key and downloaded models of every copy", question, StringComparison.Ordinal);
        Assert.Contains("immediate and permanent", question, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cancel", question, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("fails later", question, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(!yes, Directory.Exists(data.Path));
        Assert.Empty(told);
    }

    [Theory]
    [InlineData("--installer-remove")]
    [InlineData("--installer-check", "5", "extra")]
    [InlineData("--installer-check", "five")]
    public void A_request_this_version_does_not_know_changes_nothing(params string[] args)
    {
        File.WriteAllText(run.Executable, "");
        run.Write($"\"{run.Executable}\" --tray");

        Assert.Equal(InstallerRequests.UnknownRequest, Run(args, answer: true));

        Assert.NotNull(run.Value);
        Assert.True(Directory.Exists(data.Path));
    }

    [Fact]
    public void A_persons_start_is_not_a_request()
    {
        Assert.False(InstallerRequests.IsRequest([]));
        Assert.False(InstallerRequests.IsRequest([WindowsStartup.TrayArgument]));
        Assert.True(InstallerRequests.IsRequest([InstallerRequests.RemoveArgument, NoInterface]));
    }

    private int Request(string request, string uiLevel, bool answer = false) => Run([request, uiLevel], answer);

    // The built executable, as the installer starts it, on this check's scratch data folder and startup key.
    private int RunExecutable(string request, string uiLevel)
    {
        var start = new ProcessStartInfo(ExecutableTests.Executable) { ArgumentList = { request, uiLevel }, UseShellExecute = false };
        start.Environment["LOCALAPPDATA"] = data.Path;
        start.Environment[WindowsStartup.RunKeyVariable] = run.Path;
        using var child = new ChildProcess(start);
        child.Exits(TimeSpan.FromSeconds(30), "the installer's request");
        return child.Process.ExitCode;
    }

    // The installer's request runs in a process of its own; here on a thread of its own, since a thread that holds the
    // one-copy mutex can take it again.
    private int Run(string[] args, bool answer) =>
        OneCopyTests.OnAnotherThread(() => InstallerRequests.Run(
            args, data.Path, new WindowsStartup(run.Path, run.Executable), exclusions,
            question =>
            {
                asked.Add(question);
                whileAsked();
                return answer;
            },
            told.Add));

    [DllImport("wer.dll", CharSet = CharSet.Unicode)]
    private static extern int WerRemoveExcludedApplication(string pwzExeName, [MarshalAs(UnmanagedType.Bool)] bool bAllUsers);
}
