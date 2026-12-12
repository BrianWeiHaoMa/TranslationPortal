using Microsoft.Win32;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Cleanup registered as each resource is acquired runs, last first, whether setup failed midway, the check failed, or
/// an earlier step failed, and the first failure stays first beside every cleanup failure.
/// </summary>
public sealed class CleanupTests
{
    [Fact]
    public void A_constructor_failing_midway_undoes_what_it_had_done_last_first_and_its_failure_comes_first()
    {
        var ran = new List<string>();
        var steps = new CleanupSteps();
        steps.Add(() => ran.Add("first acquired"));
        steps.Add(() => throw new IOException("A cleanup step failed."));
        steps.Add(() => ran.Add("last acquired"));
        var setup = new InvalidOperationException("Setup failed.");

        var failure = Assert.Throws<AggregateException>(() => steps.RollBack(setup));

        Assert.Equal(["last acquired", "first acquired"], ran);
        Assert.Same(setup, failure.InnerExceptions[0]);
        Assert.Equal("A cleanup step failed.", Assert.IsType<IOException>(failure.InnerExceptions[1]).Message);
    }

    [Fact]
    public void Every_step_runs_once_even_after_one_throws()
    {
        var ran = 0;
        var steps = new CleanupSteps();
        steps.Add(() => ran++);
        steps.Add(() => throw new IOException("Disposal failed."));

        Assert.Throws<IOException>(steps.Run);
        steps.Run();

        Assert.Equal(1, ran);
    }

    [Fact]
    public async Task A_waiting_checks_failure_comes_before_its_cleanups()
    {
        var cleaned = false;

        var failure = await Assert.ThrowsAsync<AggregateException>(() => Cleanup.AfterAsync(
            async () =>
            {
                await Task.Yield();
                throw new InvalidOperationException("The check's own failure.");
            },
            () => cleaned = true,
            () => throw new IOException("Cleanup failed.")));

        Assert.True(cleaned);
        Assert.IsType<InvalidOperationException>(failure.InnerExceptions[0]);
        Assert.IsType<IOException>(failure.InnerExceptions[1]);
    }

    [Fact]
    public void An_app_rig_whose_parts_fail_to_start_deletes_its_folders_and_reports_the_start()
    {
        string? data = null;

        var failure = Assert.Throws<InvalidOperationException>(() => new AppRig(openLocalModels: folder =>
        {
            data = folder;
            throw new InvalidOperationException("The models could not be opened.");
        }));

        Assert.Equal("The models could not be opened.", failure.Message);
        Assert.NotNull(data);
        Assert.False(Directory.Exists(data));
    }

    [Fact]
    public void A_run_key_whose_folder_cannot_be_deleted_still_removes_its_registry_key_and_names_the_file()
    {
        var runKey = new ScratchRunKey();
        var held = runKey.Folder.File("held.txt");
        using (new FileStream(held, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var failure = Assert.Throws<IOException>(runKey.Dispose);

            Assert.Contains(held, failure.Message, StringComparison.Ordinal);
            using var key = Registry.CurrentUser.OpenSubKey(runKey.Path);
            Assert.Null(key);
        }

        runKey.Folder.Dispose();
        Assert.False(Directory.Exists(runKey.Folder.Path));
    }
}
