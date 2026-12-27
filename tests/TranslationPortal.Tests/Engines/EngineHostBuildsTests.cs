using System.Diagnostics;
using TranslationPortal.EngineHost;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.EngineHostModules;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// Which native builds the real engine host loads, from the checks' folder with the CUDA 12 builds beside the CPU builds,
/// with actual hardware and separately with CUDA devices hidden (Composition Engines, S10, R6, P5).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostBuildsTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    [Fact]
    [Trait("Needs", "RuntimeFolders")]
    public async Task A_cardless_host_tries_cuda_without_a_toolkit_and_loads_the_bundled_runtime()
    {
        // Hiding devices leaves the installed driver and its CUDA DLLs loadable. Only a driverless PC exercises
        // the raw libraries' missing-driver fallback. On a driver PC exercise the app's required-card probe.
        using var environment = EngineHostEnvironment.WithoutCard();
        var installed = File.Exists(Path.Combine(Environment.SystemDirectory, NativeImports.DisplayDriverLibrary));
        using var host = new RealEngineHost();
        var loaded = await host.Answer(
            host.Send(new EngineHostRequest(0, EngineHostWire.Load, RecognitionModel: RealEngineHost.TestModel,
                TranslationModel: RealEngineHost.TestTranslationModel, RequireCard: installed)),
            Generous);

        Assert.False(loaded.CardFound);
        var modules = ModulesOf(Assert.Single(RealLocalEngine.Hosts()));
        if (installed)
        {
            Assert.Equal(EngineHostWire.Causes.LoadFailed, loaded.Cause);
        }
        else
        {
            Assert.Null(loaded.Cause);
            Assert.Equal(EngineHostWire.Builds.Cpu, loaded.RecognitionBuild);
            Assert.Equal(EngineHostWire.Builds.Cpu, loaded.TranslationBuild);
            Assert.Contains(modules, module => In(module, LlamaCudaBuild));
            Assert.DoesNotContain(modules, module => IsLibrary(module, "whisper.dll") && In(module, WhisperCudaBuild));
            Assert.DoesNotContain(modules, module => IsLibrary(module, "llama.dll") && In(module, LlamaCudaBuild));
        }

        // NVIDIA's three libraries, shipped once beside whisper.cpp's CUDA 12 build, loaded from there for both builds.
        Assert.All(HostBuilds.CudaRuntimeLibraries, library => Assert.Contains(modules, module => IsLibrary(module, library) && In(module, WhisperCudaBuild)));
    }

    [Fact]
    public async Task A_card_required_load_on_a_cardless_pc_skips_loading_model_weights_and_reports_no_card()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var host = new RealEngineHost();

        var loaded = await host.Answer(
            host.Send(new EngineHostRequest(
                0, EngineHostWire.Load, RecognitionModel: RealEngineHost.TestModel, TranslationModel: RealEngineHost.TestTranslationModel,
                RequireCard: true)),
            Generous);

        Assert.Equal(EngineHostWire.Causes.LoadFailed, loaded.Cause);
        Assert.False(loaded.CardFound);
        Assert.Null(loaded.RecognitionBuild);
        Assert.Null(loaded.TranslationBuild);
        var modules = ModulesOf(host.ProcessId);
        Assert.DoesNotContain(modules, module => IsLibrary(module, "whisper.dll"));
        Assert.DoesNotContain(modules, module => IsLibrary(module, "llama.dll"));
        Assert.DoesNotContain(modules, module => IsLibrary(module, "onnxruntime.dll"));
        Assert.DoesNotContain(modules, module => In(module, LlamaCudaBuild));
        var recognized = await host.Answer(host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]), Generous);
        Assert.Equal(EngineHostWire.Causes.StepFailed, recognized.Cause);
    }

    [Fact]
    public async Task Automatic_prepare_on_a_cardless_pc_skips_weight_loads_in_the_card_attempt_host_and_loads_once_in_the_cpu_host()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        Task<StepFailure?> preparing;
        int serving;
        using (var held = new HeldModelFile(local.Models.TranslationModelPath!))
        {
            preparing = local.Engine.Prepare(CancellationToken.None);
            // The first open of the translation model happens only once the card-attempt host has settled on CPU and
            // been replaced by the clean CPU-only serving host.
            Assert.True(held.Opened(Generous));
            Assert.False(local.Engine.HostBuilds.CardAllowed);
            serving = RealLocalEngine.OneHost();
            AssertUntried(serving);
        }

        Assert.Null(await preparing.WaitAsync(Generous));
        Assert.Equal(LocalModelsHardware.ProcessorWithoutCard, local.Engine.ComputePolicy.LastLoad);
        Assert.Equal([serving], RealLocalEngine.Hosts());
        await local.AssertServes();
    }

    [Fact]
    public async Task A_host_kept_on_the_cpu_builds_loads_nothing_of_a_cuda_build_and_says_so_for_each_model()
    {
        using var host = new RealEngineHost(EngineHostWire.CpuBuildsOnly);

        var loaded = await host.Answer(
            host.Send(new EngineHostRequest(0, EngineHostWire.Load, RecognitionModel: RealEngineHost.TestModel, TranslationModel: RealEngineHost.TestTranslationModel)),
            Generous);
        var heard = await host.Answer(host.Send(EngineHostWire.Recognize, language: "en", samples: new float[16_000]), Generous);

        Assert.Null(loaded.Cause);
        Assert.Equal(EngineHostWire.Builds.Cpu, loaded.RecognitionBuild);
        Assert.Equal(EngineHostWire.Builds.Cpu, loaded.TranslationBuild);
        Assert.Equal(EngineHostWire.Causes.NoSpeech, heard.Cause);
        AssertUntried(Assert.Single(RealLocalEngine.Hosts()));
    }

    [Fact]
    public async Task Once_the_card_did_not_serve_the_cpu_builds_serve_and_stay_across_a_killed_host_and_a_removal()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        Assert.True(local.Engine.HostBuilds.CardAllowed);
        Assert.Null(local.Engine.ComputePolicy.LastLoad);

        // The first load tries the card; its answer says the card did not serve, and the same Prepare ends on the CPU builds.
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.False(local.Engine.HostBuilds.CardAllowed);
        // With no CUDA device found there was no card to fail: no restart would help.
        Assert.Equal(LocalModelsHardware.ProcessorWithoutCard, local.Engine.ComputePolicy.LastLoad);
        var first = RealLocalEngine.OneHost();
        AssertUntried(first);
        await local.AssertServes();

        // A serving host that is killed is replaced by one on the CPU builds, the card untried.
        using (var killed = Process.GetProcessById(first))
        {
            killed.Kill();
        }

        Assert.True(RealLocalEngine.Ends(first, Generous));
        var replacement = RealLocalEngine.OneHost(not: first);
        // Served once it has loaded.
        await local.AssertServes();
        AssertUntried(replacement);

        // So is the host loaded once the removed models are present again.
        Assert.True(await local.Engine.RemoveModelsAsync().WaitAsync(Generous));
        Assert.True(local.Models.StartDownload());
        Assert.True(SpinWait.SpinUntil(() => local.Engine.IsReady, Generous));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        AssertUntried(RealLocalEngine.OneHost(not: replacement));
        await local.AssertServes();
        Assert.False(local.Engine.HostBuilds.CardAllowed);
    }

    [Fact]
    [Trait("Needs", "RuntimeFolders")]
    public async Task A_host_ended_from_outside_before_answering_a_card_load_is_followed_by_the_cpu_builds_in_the_same_prepare_for_the_rest_of_the_run()
    {
        using var steps = new HeldHostStep();
        using var local = new RealLocalEngine();
        Task<StepFailure?> preparing;
        Task<StepResult<string>> waiting;
        int tried;
        using (var held = new HeldModelFile(local.Models.RecognitionModelPath!))
        {
            preparing = local.Engine.Prepare(CancellationToken.None);
            // The host allowed the card waits inside its open of the model, so its load cannot be answered.
            Assert.True(held.Opened(Generous));
            tried = RealLocalEngine.OneHost();
            Assert.Contains(ModulesOf(tried), module => In(module, WhisperCudaBuild));
            // A step arriving during the load waits for it.
            waiting = local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None);
            using (var process = Process.GetProcessById(tried))
            {
                process.Kill();
            }

            Assert.True(RealLocalEngine.Ends(tried, Generous));
            Assert.False(preparing.IsCompleted);
        }

        // S10: its end is the card failing; the CPU builds load inside the same Prepare, and no step fails for it.
        Assert.Null(await preparing.WaitAsync(Generous));
        Assert.False(local.Engine.HostBuilds.CardAllowed);
        Assert.Equal(LocalModelsHardware.ProcessorAfterCardFailed, local.Engine.ComputePolicy.LastLoad);
        Assert.Equal(FailureCause.NoSpeech, (await waiting.WaitAsync(Generous)).Failure?.Cause);
        var serving = RealLocalEngine.OneHost(not: tried);
        AssertUntried(serving);

        // Composition Engines: an exit fails every step its host held; the CPU builds that follow rescue none. Silence
        // was answered without computing, so the host is idle here.
        steps.HoldNextRecognition();
        var holding = local.Engine.Recognize(RealLocalEngine.Noise(1), Language.English, CancellationToken.None);
        steps.WaitUntilRunning();
        using (var process = Process.GetProcessById(serving))
        {
            process.Kill();
        }

        Assert.Equal(StepFailure.EngineStopped, (await holding.WaitAsync(Generous)).Failure);
        var replacement = RealLocalEngine.OneHost(not: serving);
        await local.AssertServes();
        AssertUntried(replacement);

        // For the rest of the run: the host loaded once removed models are present again stays on the CPU builds too.
        Assert.True(await local.Engine.RemoveModelsAsync().WaitAsync(Generous));
        Assert.True(local.Models.StartDownload());
        Assert.True(SpinWait.SpinUntil(() => local.Engine.IsReady, Generous));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        AssertUntried(RealLocalEngine.OneHost(not: replacement));
        Assert.False(local.Engine.HostBuilds.CardAllowed);
    }

    [Fact]
    public async Task A_removal_that_ends_a_held_card_load_settles_nothing_and_the_next_load_tries_the_card_again()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        Task<StepFailure?> preparing;
        Task<bool> removing;
        using (var held = new HeldModelFile(local.Models.RecognitionModelPath!))
        {
            preparing = local.Engine.Prepare(CancellationToken.None);
            Assert.True(held.Opened(Generous));
            var tried = RealLocalEngine.OneHost();
            removing = local.Engine.RemoveModelsAsync();
            Assert.True(RealLocalEngine.Ends(tried, Generous));
        }

        Assert.True(await removing.WaitAsync(Generous));
        Assert.NotNull(await preparing.WaitAsync(Generous));
        Assert.True(local.Engine.HostBuilds.CardAllowed);

        Assert.True(local.Models.StartDownload());
        Assert.True(SpinWait.SpinUntil(() => local.Engine.IsReady, Generous));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        // Only a load that tried the card settles the CPU builds, by its answer here.
        Assert.False(local.Engine.HostBuilds.CardAllowed);
        AssertUntried(RealLocalEngine.OneHost());
    }

    [Fact]
    public async Task A_shutdown_that_ends_a_held_card_load_settles_nothing()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        using var held = new HeldModelFile(local.Models.RecognitionModelPath!);
        var preparing = local.Engine.Prepare(CancellationToken.None);
        Assert.True(held.Opened(Generous));
        var tried = RealLocalEngine.OneHost();

        local.Engine.Shutdown();

        Assert.True(RealLocalEngine.Ends(tried, Generous));
        Assert.Equal(StepFailure.EngineStopped, await preparing.WaitAsync(Generous));
        Assert.True(local.Engine.HostBuilds.CardAllowed);
        Assert.Empty(RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task A_release_that_ends_a_held_card_load_settles_nothing_and_starts_no_host()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        Task<StepFailure?> preparing;
        using (var held = new HeldModelFile(local.Models.RecognitionModelPath!))
        {
            preparing = local.Engine.Prepare(CancellationToken.None);
            Assert.True(held.Opened(Generous));
            var tried = RealLocalEngine.OneHost();

            local.Engine.Release();

            Assert.True(RealLocalEngine.Ends(tried, Generous));
        }

        Assert.NotNull(await preparing.WaitAsync(Generous));
        Assert.True(local.Engine.HostBuilds.CardAllowed);
        // Neither the CPU builds' load nor a replacement follows the release.
        Assert.Empty(RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task A_host_loaded_after_a_release_is_told_the_cpu_builds_the_run_committed_to()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.False(local.Engine.HostBuilds.CardAllowed);
        var first = RealLocalEngine.OneHost();

        local.Engine.Release();
        Assert.True(RealLocalEngine.Ends(first, Generous));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));

        AssertUntried(RealLocalEngine.OneHost(not: first));
        await local.AssertServes();
        Assert.False(local.Engine.HostBuilds.CardAllowed);
    }

    [Theory]
    [InlineData(null, LocalModelsHardware.ProcessorAfterCardFailed)]
    [InlineData(true, LocalModelsHardware.ProcessorAfterCardFailed)]
    [InlineData(false, LocalModelsHardware.ProcessorWithoutCard)]
    public void The_last_load_is_unsaid_until_a_load_serves_and_a_card_load_that_did_not_serve_says_whether_a_card_was_found(
        bool? cardFound, LocalModelsHardware expected)
    {
        var onCard = new EngineHostBuilds();
        Assert.Null(Snapshot(onCard).LastLoad);
        Assert.Equal(LocalModelsHardware.GraphicsCard, onCard.Served(onCard.Launch(), onCard: true));
        Assert.Equal(LocalModelsHardware.GraphicsCard, Snapshot(onCard).LastLoad);

        // A host that exited before answering (null) is taken as the card failing (S10).
        var settled = new EngineHostBuilds();
        settled.SettleOnCpu(settled.Launch(), cardFound is null ? null : new EngineHostAnswer(0, Cause: EngineHostWire.Causes.LoadFailed, CardFound: cardFound));
        Assert.Null(Snapshot(settled).LastLoad);
        Assert.Equal(expected, settled.Served(settled.Launch(), onCard: false));
        Assert.Equal(expected, Snapshot(settled).LastLoad);
    }

    [Fact]
    public void Processor_only_launches_the_cpu_builds_by_choice_and_never_counts_as_a_failed_card()
    {
        var builds = new EngineHostBuilds();
        Assert.True(builds.Prefer(LocalProcessing.ProcessorOnly));
        Assert.False(builds.Prefer(LocalProcessing.ProcessorOnly));

        var launch = builds.Launch();
        Assert.False(launch.CardAllowed);
        Assert.Equal([EngineHostWire.CpuBuildsOnly], launch.HostArguments);
        Assert.Equal(LocalModelsHardware.ProcessorByChoice, builds.Served(launch, onCard: false));
        // A crash of a host on the processor says nothing of the card.
        builds.HostExitedUnexpectedly(launch);
        builds.HostExitedUnexpectedly(launch);
        Assert.Equal(new LocalComputePolicy(LocalProcessing.ProcessorOnly, LocalModelsHardware.ProcessorByChoice, false, false, false), Snapshot(builds));

        Assert.True(builds.Prefer(LocalProcessing.Automatic));
        Assert.True(builds.Launch().CardAllowed);
        Assert.Empty(builds.Launch().HostArguments);
        Assert.False(Snapshot(builds).CanRetryCard);
    }

    [Fact]
    public void After_the_card_failed_one_new_attempt_is_offered_under_automatic_even_after_a_spell_of_processor_only()
    {
        var builds = new EngineHostBuilds();
        builds.SettleOnCpu(builds.Launch(), new EngineHostAnswer(0, Cause: EngineHostWire.Causes.LoadFailed, CardFound: true));
        Assert.Equal(LocalModelsHardware.ProcessorAfterCardFailed, builds.Served(builds.Launch(), onCard: false));
        Assert.True(Snapshot(builds).CanRetryCard);
        Assert.False(builds.Launch().CardAllowed);

        Assert.True(builds.Prefer(LocalProcessing.ProcessorOnly));
        Assert.False(Snapshot(builds).CanRetryCard);
        Assert.False(builds.TryCardOnNextLoad());
        Assert.Equal(LocalModelsHardware.ProcessorByChoice, builds.Launch().ExpectedPlacement);
        Assert.True(builds.Prefer(LocalProcessing.Automatic));
        Assert.True(Snapshot(builds).CanRetryCard);
        Assert.Equal(LocalModelsHardware.ProcessorAfterCardFailed, builds.Launch().ExpectedPlacement);
    }

    [Fact]
    public void An_armed_attempt_is_taken_once_by_the_next_card_load_and_its_failure_offers_it_again()
    {
        var builds = new EngineHostBuilds();
        builds.SettleOnCpu(builds.Launch(), null);

        Assert.True(builds.TryCardOnNextLoad());
        Assert.False(builds.TryCardOnNextLoad());
        Assert.Equal((false, true), (Snapshot(builds).CanRetryCard, Snapshot(builds).RetryArmed));
        var attempt = builds.Launch();
        Assert.True(attempt.CardAllowed);
        Assert.True(attempt.ConsumedRetry);
        Assert.Empty(attempt.HostArguments);
        // An attempt ended before it answered leaves the retry armed for the next load.
        Assert.True(builds.Launch().ConsumedRetry);

        builds.SettleOnCpu(attempt, new EngineHostAnswer(0, Cause: EngineHostWire.Causes.LoadFailed, CardFound: true));
        Assert.Equal((true, false), (Snapshot(builds).CanRetryCard, Snapshot(builds).RetryArmed));
        Assert.False(builds.Launch().CardAllowed);
        Assert.Equal([EngineHostWire.CpuBuildsOnly], builds.Launch().HostArguments);
    }

    [Fact]
    public void An_earlier_attempt_settling_late_leaves_an_attempt_asked_for_since_still_asked_for()
    {
        var builds = new EngineHostBuilds();
        builds.SettleOnCpu(builds.Launch(), null);
        Assert.True(builds.TryCardOnNextLoad());
        var earlier = builds.Launch();
        Assert.True(builds.Prefer(LocalProcessing.ProcessorOnly));
        Assert.True(builds.Prefer(LocalProcessing.Automatic));
        Assert.True(builds.TryCardOnNextLoad());

        builds.SettleOnCpu(earlier, null);

        Assert.True(Snapshot(builds).RetryArmed);
        Assert.True(builds.Launch().CardAllowed);
    }

    [Fact]
    public void Processor_only_cancels_an_armed_attempt_and_a_successful_one_ends_the_fallback()
    {
        var builds = new EngineHostBuilds();
        builds.SettleOnCpu(builds.Launch(), null);
        Assert.True(builds.TryCardOnNextLoad());
        Assert.True(builds.Prefer(LocalProcessing.ProcessorOnly));
        Assert.False(Snapshot(builds).RetryArmed);
        Assert.False(builds.Launch().CardAllowed);
        Assert.True(builds.Prefer(LocalProcessing.Automatic));
        Assert.False(builds.Launch().CardAllowed);

        Assert.True(builds.TryCardOnNextLoad());
        var attempt = builds.Launch();
        Assert.Equal(LocalModelsHardware.GraphicsCard, builds.Served(attempt, onCard: true));
        Assert.Equal(new LocalComputePolicy(LocalProcessing.Automatic, LocalModelsHardware.GraphicsCard, false, false, false), Snapshot(builds));
        Assert.True(builds.Launch().CardAllowed);
        Assert.False(builds.Launch().ConsumedRetry);
    }

    [Fact]
    public void A_second_unexpected_exit_of_a_serving_card_host_sends_the_next_host_to_the_cpu_builds_until_a_new_attempt()
    {
        var builds = new EngineHostBuilds();
        var first = builds.Launch();
        builds.Served(first, onCard: true);
        builds.HostExitedUnexpectedly(first);
        var second = builds.Launch();
        Assert.True(second.CardAllowed);
        builds.Served(second, onCard: true);
        builds.HostExitedUnexpectedly(second);

        var replacement = builds.Launch();
        Assert.False(replacement.CardAllowed);
        Assert.Equal([EngineHostWire.CpuBuildsOnly], replacement.HostArguments);
        Assert.Equal(LocalModelsHardware.ProcessorAfterCardFailed, replacement.ExpectedPlacement);
        Assert.True(Snapshot(builds).CanRetryCard);

        // A new attempt starts the count again.
        Assert.True(builds.TryCardOnNextLoad());
        var attempt = builds.Launch();
        builds.Served(attempt, onCard: true);
        builds.HostExitedUnexpectedly(attempt);
        Assert.True(builds.Launch().CardAllowed);
    }

    [Fact]
    public void A_reload_is_pending_while_a_host_runs_on_other_files_or_on_other_builds_than_the_next_launch_takes()
    {
        var builds = new EngineHostBuilds();
        var card = builds.Launch();
        Assert.False(builds.Snapshot(null, otherFiles: false).ReloadPending);
        Assert.False(builds.Snapshot(card, otherFiles: false).ReloadPending);
        Assert.True(builds.Snapshot(card, otherFiles: true).ReloadPending);

        Assert.True(builds.Prefer(LocalProcessing.ProcessorOnly));
        Assert.True(builds.Snapshot(card, otherFiles: false).ReloadPending);
        Assert.False(builds.Snapshot(null, otherFiles: false).ReloadPending);
        var cpu = builds.Launch();
        Assert.False(builds.Snapshot(cpu, otherFiles: false).ReloadPending);

        // Under Automatic after a failed card, the processor host is what the next launch takes, until an attempt is armed.
        Assert.True(builds.Prefer(LocalProcessing.Automatic));
        builds.SettleOnCpu(builds.Launch(), null);
        var fallback = builds.Launch();
        Assert.False(builds.Snapshot(fallback, otherFiles: false).ReloadPending);
        Assert.True(builds.TryCardOnNextLoad());
        Assert.True(builds.Snapshot(fallback, otherFiles: false).ReloadPending);
    }

    private static LocalComputePolicy Snapshot(EngineHostBuilds builds) => builds.Snapshot(null, otherFiles: false);
}
