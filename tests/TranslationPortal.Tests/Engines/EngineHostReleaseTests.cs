using System.Diagnostics;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The local engine's release with the real engine host (T2 until measured, the G5 entry): the host process ends and none
/// replaces it, the next preparation loads the models in a new host, and a release after <see cref="LocalEngine.Shutdown"/>
/// does nothing; and the reload onto another model set's files, which lets the step in flight answer and starts the next
/// host only once the old one has exited (R6, S10).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostReleaseTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);
    // A replaced host is started from the exit handler at once; this long without one shows none was.
    private static readonly TimeSpan NoReplacementWithin = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task A_release_ends_the_serving_host_none_replaces_it_and_the_next_prepare_loads_a_new_one_that_serves()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = RealLocalEngine.OneHost();

        local.Engine.Release();

        Assert.True(RealLocalEngine.Ends(first, Generous));
        Assert.False(SpinWait.SpinUntil(() => RealLocalEngine.Hosts().Count > 0, NoReplacementWithin), "A host started after the release.");

        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var second = RealLocalEngine.OneHost(not: first);
        var heard = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);
        Assert.Equal(FailureCause.NoSpeech, heard.Failure?.Cause);
        Assert.Equal([second], RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task A_step_after_a_release_loads_a_new_host_for_itself()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = RealLocalEngine.OneHost();
        local.Engine.Release();
        Assert.True(RealLocalEngine.Ends(first, Generous));

        // An utterance that began with the earlier stamp after the release is served by the local engine.
        var heard = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);

        Assert.Equal(FailureCause.NoSpeech, heard.Failure?.Cause);
        RealLocalEngine.OneHost(not: first);
    }

    [Fact]
    public async Task An_abandoned_preparation_reaching_the_load_after_its_release_starts_no_host()
    {
        var host = new LocalEngineHost(RealLocalEngine.HostPath, RealEngineHost.TestModel, null, () => { });
        try
        {
            using var abandon = new CancellationTokenSource();
            await abandon.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Prepare(abandon.Token));

            Assert.Empty(RealLocalEngine.Hosts());
        }
        finally
        {
            host.Shutdown();
        }
    }

    [Fact]
    public async Task A_reload_lets_the_step_in_flight_answer_and_starts_the_next_host_only_after_the_old_one_has_exited()
    {
        using var steps = new HeldHostStep();
        using var folder = new ScratchFolder();
        var other = folder.File("other.gguf");
        File.Copy(RealEngineHost.TestTranslationModel, other);
        var host = new LocalEngineHost(
            RealLocalEngine.HostPath, RealEngineHost.TestModel, RealEngineHost.TestTranslationModel, () => { }, exitWait: Generous);
        try
        {
            Assert.Null(await host.Prepare(CancellationToken.None).WaitAsync(Generous));
            var first = RealLocalEngine.OneHost();
            using var old = Process.GetProcessById(first);
            // Its handle opened now, so its times stay readable once it has exited.
            _ = old.Handle;
            steps.HoldNextRecognition();
            var heard = host.Recognize(RealLocalEngine.Noise(1), Language.English, CancellationToken.None);
            steps.WaitUntilRunning();
            var queued = host.Recognize(new float[16_000], Language.English, CancellationToken.None);
            steps.WaitUntilQueued();

            host.Retarget(new(RealEngineHost.TestModel, other, null));
            Assert.True(host.SetSwitchPending);
            Assert.True(host.Reload());
            Assert.False(queued.IsCompleted);
            var prepared = host.Prepare(CancellationToken.None);

            steps.Release();
            var result = await heard.WaitAsync(Generous);
            Assert.Equal(FailureCause.NoSpeech, (await queued.WaitAsync(Generous)).Failure?.Cause);
            Assert.True(result.Failure is null or { Cause: FailureCause.NoSpeech }, $"The step in flight was stopped: {result.Failure}.");
            Assert.Null(await prepared.WaitAsync(Generous));
            using var next = Process.GetProcessById(RealLocalEngine.OneHost(not: first));
            Assert.True(old.HasExited);
            var (started, _) = RealLocalEngine.TimesOf(next);
            var (_, exited) = RealLocalEngine.TimesOf(old);
            Assert.True(started >= exited, $"The next host started at {started:O}, before the old one exited at {exited:O}.");
            Assert.False(host.SetSwitchPending);
        }
        finally
        {
            host.Shutdown();
        }
    }

    [Fact]
    public async Task A_reload_is_pending_only_while_a_serving_host_holds_other_files_than_the_next_one_will_load()
    {
        using var folder = new ScratchFolder();
        var other = folder.File("other.gguf");
        File.Copy(RealEngineHost.TestTranslationModel, other);
        HostModels original = new(RealEngineHost.TestModel, RealEngineHost.TestTranslationModel, null);
        HostModels switched = new(RealEngineHost.TestModel, other, null);
        var host = new LocalEngineHost(
            RealLocalEngine.HostPath, RealEngineHost.TestModel, RealEngineHost.TestTranslationModel, () => { }, exitWait: Generous);
        try
        {
            Assert.Null(await host.Prepare(CancellationToken.None).WaitAsync(Generous));
            host.Retarget(switched);
            Assert.True(host.SetSwitchPending);
            host.Retarget(original);
            Assert.False(host.SetSwitchPending, "Switching back to the serving host's files left a reload pending.");

            host.Retarget(switched);
            host.Release();
            Assert.False(host.SetSwitchPending, "A release left a reload pending with no host serving.");

            Assert.Null(await host.Prepare(CancellationToken.None).WaitAsync(Generous));
            host.Retarget(original);
            Assert.True(host.SetSwitchPending);
            Assert.True(await host.EndForRemoval().WaitAsync(Generous));
            Assert.False(host.SetSwitchPending, "A removal left a reload pending with no host serving.");
            host.AllowStarts();

            Assert.Null(await host.Prepare(CancellationToken.None).WaitAsync(Generous));
            host.Retarget(switched);
            Assert.True(host.SetSwitchPending);
            host.Shutdown();
            Assert.False(host.SetSwitchPending, "A shutdown left a reload pending with no host serving.");
        }
        finally
        {
            host.Shutdown();
        }
    }

    [Fact]
    public async Task A_shutdown_during_a_reloads_drain_ends_the_draining_host_and_fails_its_step()
    {
        using var steps = new HeldHostStep();
        using var folder = new ScratchFolder();
        var other = folder.File("other.gguf");
        File.Copy(RealEngineHost.TestTranslationModel, other);
        var host = new LocalEngineHost(
            RealLocalEngine.HostPath, RealEngineHost.TestModel, RealEngineHost.TestTranslationModel, () => { }, exitWait: Generous);
        try
        {
            Assert.Null(await host.Prepare(CancellationToken.None).WaitAsync(Generous));
            var first = RealLocalEngine.OneHost();
            using var draining = Process.GetProcessById(first);
            steps.HoldNextRecognition();
            var heard = host.Recognize(RealLocalEngine.Noise(1), Language.English, CancellationToken.None);
            steps.WaitUntilRunning();
            var queued = host.Recognize(new float[16_000], Language.English, CancellationToken.None);
            steps.WaitUntilQueued();
            host.Retarget(new(RealEngineHost.TestModel, other, null));
            Assert.True(host.Reload());
            Assert.False(queued.IsCompleted);

            host.Shutdown();

            Assert.True(draining.HasExited, "The host draining the reload's step still runs after the shutdown.");
            Assert.Equal(StepFailure.EngineStopped, (await heard.WaitAsync(Generous)).Failure);
            Assert.Equal(StepFailure.EngineStopped, (await queued.WaitAsync(Generous)).Failure);
            Assert.Empty(RealLocalEngine.Hosts());
        }
        finally
        {
            host.Shutdown();
        }
    }

    [Fact]
    public async Task A_load_waiting_on_a_host_that_has_not_exited_in_time_fails_and_starts_no_second_host()
    {
        using var steps = new HeldHostStep();
        var host = new LocalEngineHost(
            RealLocalEngine.HostPath, RealEngineHost.TestModel, RealEngineHost.TestTranslationModel, () => { }, exitWait: TimeSpan.FromMilliseconds(200));
        try
        {
            Assert.Null(await host.Prepare(CancellationToken.None).WaitAsync(Generous));
            var first = RealLocalEngine.OneHost();
            steps.HoldNextRecognition();
            var heard = host.Recognize(RealLocalEngine.Noise(1), Language.English, CancellationToken.None);
            steps.WaitUntilRunning();
            var queued = host.Recognize(new float[16_000], Language.English, CancellationToken.None);
            steps.WaitUntilQueued();
            host.Retarget(new(RealEngineHost.TestModel, RealEngineHost.TestTranslationModel + ".unused", null));
            Assert.True(host.Reload());
            Assert.False(queued.IsCompleted);

            // The old host is still answering its step, far past the wait.
            Assert.Equal(StepFailure.EngineStopped, await host.Prepare(CancellationToken.None).WaitAsync(Generous));

            Assert.Equal([first], RealLocalEngine.Hosts());
            steps.Release();
            var result = await heard.WaitAsync(Generous);
            Assert.Equal(FailureCause.NoSpeech, (await queued.WaitAsync(Generous)).Failure?.Cause);
            Assert.True(result.Failure is null or { Cause: FailureCause.NoSpeech }, $"The step in flight was stopped: {result.Failure}.");
            Assert.True(RealLocalEngine.Ends(first, Generous));
        }
        finally
        {
            host.Shutdown();
        }
    }

    [Fact]
    public async Task After_a_reload_the_next_host_loads_the_new_files()
    {
        using var folder = new ScratchFolder();
        var notAModel = folder.File("not-a-model.gguf");
        await File.WriteAllBytesAsync(notAModel, Enumerable.Range(0, 4096).Select(i => (byte)(i * 31)).ToArray());
        var host = new LocalEngineHost(RealLocalEngine.HostPath, RealEngineHost.TestModel, RealEngineHost.TestTranslationModel, () => { });
        try
        {
            Assert.Null(await host.Prepare(CancellationToken.None).WaitAsync(Generous));
            var first = RealLocalEngine.OneHost();

            host.Retarget(new(RealEngineHost.TestModel, notAModel, null));
            // Until the reload, the serving host serves.
            Assert.Null(await host.Prepare(CancellationToken.None).WaitAsync(Generous));
            Assert.Equal([first], RealLocalEngine.Hosts());
            host.Reload();

            Assert.Equal(LocalEngineHost.CouldNotLoad, await host.Prepare(CancellationToken.None).WaitAsync(Generous));
            Assert.True(RealLocalEngine.Ends(first, Generous));
        }
        finally
        {
            host.Shutdown();
        }
    }

    [Fact]
    public async Task Removing_the_earlier_set_while_its_host_still_serves_ends_that_host_first_and_keeps_the_active_sets_files()
    {
        using var data = new ScratchFolder();
        var recognition = Stored(data, "recognition.bin", File.ReadAllBytes(RealEngineHost.TestModel));
        var earlier = Stored(data, "earlier.gguf", File.ReadAllBytes(RealEngineHost.TestTranslationModel));
        var otherModel = data.File("other.gguf");
        GgufMetadata.Write(RealEngineHost.TestTranslationModel, otherModel, new Dictionary<string, string> { ["general.name"] = "other" });
        var active = Stored(data, "active.gguf", File.ReadAllBytes(otherModel));
        File.Delete(otherModel);
        LocalModelSet Set(string id, LocalModelFile translation) =>
            new(id, id, id, new LocalModelManifest([recognition.File, translation], recognition.File.Name, translation.Name));
        var earlierSet = Set("earlier", earlier.File);
        var activeSet = Set("active", active.File);
        using var models = LocalModels.Open(data.Path, [earlierSet, activeSet], earlierSet, send: null);
        var engine = new LocalEngine(models, RealLocalEngine.HostPath, contain: () => { });
        try
        {
            Assert.Null(await engine.Prepare(CancellationToken.None).WaitAsync(Generous));
            var serving = RealLocalEngine.OneHost();
            engine.UseSet(activeSet);
            Assert.True(engine.ReloadPending);

            Assert.True(await engine.RemoveModelsAsync(earlierSet).WaitAsync(Generous));

            Assert.True(RealLocalEngine.Ends(serving, Generous));
            Assert.False(File.Exists(earlier.Path));
            Assert.True(File.Exists(active.Path) && File.Exists(recognition.Path));
            Assert.True(engine.IsReady);
            await AssertServes(engine);
        }
        finally
        {
            engine.Shutdown();
        }

        static async Task AssertServes(LocalEngine engine) =>
            Assert.Equal(FailureCause.NoSpeech, (await engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous)).Failure?.Cause);
    }

    // A model file written into the folder's models under its stored name, as a verified download leaves it.
    private static (LocalModelFile File, string Path) Stored(ScratchFolder data, string name, byte[] bytes)
    {
        var file = new LocalModelFile(name, new($"https://huggingface.co/example/resolve/0/{name}"), bytes.Length, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)));
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(data.Path, "models")).FullName, file.StoredName);
        File.WriteAllBytes(path, bytes);
        return (file, path);
    }

    [Fact]
    public async Task A_release_after_shutdown_starts_and_ends_nothing()
    {
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = RealLocalEngine.OneHost();
        local.Engine.Shutdown();
        Assert.True(RealLocalEngine.Ends(first, Generous));

        local.Engine.Release();

        Assert.Equal(StepFailure.EngineStopped, await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.Empty(RealLocalEngine.Hosts());
    }
}
