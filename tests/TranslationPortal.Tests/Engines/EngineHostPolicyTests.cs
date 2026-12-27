using System.Diagnostics;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.EngineHostModules;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// This PC's processing preference, the last load, and one new graphics-card attempt, through the real local engine and
/// its host with CUDA devices hidden (G2, Composition Engines, R6, S10).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostPolicyTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Processor_only_loads_no_cuda_build_says_so_for_its_steps_and_automatic_then_tries_the_card()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        Assert.True(local.Engine.SetProcessing(LocalProcessing.ProcessorOnly));

        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var chosen = RealLocalEngine.OneHost();
        AssertUntried(chosen);
        Assert.Equal(new LocalComputePolicy(LocalProcessing.ProcessorOnly, LocalModelsHardware.ProcessorByChoice, false, false, false), local.Engine.ComputePolicy);
        var heard = await local.Engine.Recognize(RealLocalEngine.Noise(2), Language.English, CancellationToken.None).WaitAsync(Generous);
        Assert.True(heard.Failure is null || heard.Failure.Cause == FailureCause.NoSpeech, heard.Failure?.Sentence);
        if (heard.Failure is null)
        {
            Assert.Equal(LocalModelsHardware.ProcessorByChoice, heard.ServedOn);
        }

        // Automatic applies at the next load; nothing failed on the card, so no attempt is offered and the card is allowed.
        Assert.True(local.Engine.SetProcessing(LocalProcessing.Automatic));
        Assert.True(local.Engine.ComputePolicy.ReloadPending);
        Assert.False(local.Engine.ComputePolicy.CanRetryCard);
        Assert.True(local.Engine.HostBuilds.CardAllowed);
        Assert.Contains(chosen, RealLocalEngine.Hosts());

        local.Engine.Release();
        Assert.True(RealLocalEngine.Ends(chosen, Generous));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        // No visible CUDA device: the card was tried and the processor serves; one new attempt is offered.
        Assert.Equal(new LocalComputePolicy(LocalProcessing.Automatic, LocalModelsHardware.ProcessorWithoutCard, true, false, false), local.Engine.ComputePolicy);

        Assert.True(local.Engine.SetProcessing(LocalProcessing.ProcessorOnly));
        Assert.False(local.Engine.ComputePolicy.CanRetryCard);
        Assert.True(local.Engine.SetProcessing(LocalProcessing.Automatic));
        Assert.True(local.Engine.ComputePolicy.CanRetryCard);
    }

    [Fact]
    public async Task Every_change_of_the_policy_is_told_and_a_failed_attempt_settles_back_on_the_processor_with_a_new_attempt_offered()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        List<LocalComputePolicy> told = [];
        local.Engine.ComputePolicyChanged += () =>
        {
            lock (told)
            {
                told.Add(local.Engine.ComputePolicy);
            }
        };

        // Nothing failed yet: no attempt to ask for, and nothing told.
        Assert.False(local.Engine.TryCardOnNextLoad());
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        AssertToldLast(local, told);
        Assert.True(local.Engine.ComputePolicy.CanRetryCard);

        Assert.True(local.Engine.TryCardOnNextLoad());
        AssertToldLast(local, told);
        Assert.Equal((false, true, true), (local.Engine.ComputePolicy.CanRetryCard, local.Engine.ComputePolicy.RetryArmed, local.Engine.ComputePolicy.ReloadPending));
        var count = Count(told);
        Assert.False(local.Engine.TryCardOnNextLoad());
        Assert.False(local.Engine.SetProcessing(LocalProcessing.Automatic));
        Assert.Equal(count, Count(told));

        Assert.True(local.Engine.SetProcessing(LocalProcessing.ProcessorOnly));
        AssertToldLast(local, told);
        Assert.False(local.Engine.ComputePolicy.RetryArmed);
        Assert.False(local.Engine.TryCardOnNextLoad());
        Assert.True(local.Engine.SetProcessing(LocalProcessing.Automatic));
        AssertToldLast(local, told);
        Assert.True(local.Engine.TryCardOnNextLoad());

        // The attempt: the next load tries the card, which cannot serve with CUDA devices hidden, and settles back on the processor.
        var serving = RealLocalEngine.OneHost();
        local.Engine.Release();
        Assert.True(RealLocalEngine.Ends(serving, Generous));
        AssertToldLast(local, told);
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        AssertToldLast(local, told);
        Assert.Equal(new LocalComputePolicy(LocalProcessing.Automatic, LocalModelsHardware.ProcessorWithoutCard, true, false, false), local.Engine.ComputePolicy);
        AssertUntried(RealLocalEngine.OneHost(not: serving));
    }

    [Fact]
    public async Task Automatic_fallback_from_a_cardless_host_never_reports_a_reload_pending()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        List<LocalComputePolicy> told = [];
        local.Engine.ComputePolicyChanged += () =>
        {
            lock (told)
            {
                told.Add(local.Engine.ComputePolicy);
            }
        };

        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        AssertToldLast(local, told);
        lock (told)
        {
            Assert.DoesNotContain(told, policy => policy.ReloadPending);
        }

        Assert.Equal(LocalModelsHardware.ProcessorWithoutCard, local.Engine.ComputePolicy.LastLoad);
    }

    [Fact]
    [Trait("Needs", "RuntimeFolders")]
    public async Task An_armed_attempt_ended_before_its_load_answered_stays_armed_for_the_next_load()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var first = RealLocalEngine.OneHost();
        local.Engine.Release();
        Assert.True(RealLocalEngine.Ends(first, Generous));
        Assert.True(local.Engine.TryCardOnNextLoad());

        Task<StepFailure?> preparing;
        using (var held = new HeldModelFile(local.Models.RecognitionModelPath!))
        {
            preparing = local.Engine.Prepare(CancellationToken.None);
            Assert.True(held.Opened(Generous));
            var attempt = RealLocalEngine.OneHost();
            Assert.Contains(ModulesOf(attempt), module => In(module, WhisperCudaBuild));
            local.Engine.Release();
            Assert.True(RealLocalEngine.Ends(attempt, Generous));
        }

        Assert.NotNull(await preparing.WaitAsync(Generous));
        Assert.True(local.Engine.ComputePolicy.RetryArmed);
        Assert.True(local.Engine.HostBuilds.CardAllowed);

        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.False(local.Engine.ComputePolicy.RetryArmed);
        Assert.True(local.Engine.ComputePolicy.CanRetryCard);
        AssertUntried(RealLocalEngine.OneHost());
    }

    [Fact]
    public async Task A_release_after_a_card_loading_host_died_still_settles_on_the_processor()
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine();
        Task<StepFailure?> preparing;
        using (var held = new HeldModelFile(local.Models.RecognitionModelPath!))
        {
            preparing = local.Engine.Prepare(CancellationToken.None);
            Assert.True(held.Opened(Generous));
            var tried = RealLocalEngine.OneHost();
            using (new HeldHostOutput(tried))
            {
                using (var process = Process.GetProcessById(tried))
                {
                    process.Kill();
                    process.WaitForExit();
                }

                // The process is gone, its output's end not yet read here: this release did not end it (S10).
                local.Engine.Release();
                Assert.False(preparing.IsCompleted);
            }
        }

        await preparing.WaitAsync(Generous);
        Assert.False(local.Engine.HostBuilds.CardAllowed);
        Assert.True(local.Engine.ComputePolicy.CanRetryCard);
        Assert.True(SpinWait.SpinUntil(() => RealLocalEngine.Hosts().Count == 0, Generous));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        AssertUntried(RealLocalEngine.OneHost());
    }

    [Fact]
    public async Task A_preference_change_leaves_the_steps_in_flight_to_the_host_serving_them()
    {
        using var steps = new HeldHostStep();
        using var local = new RealLocalEngine();
        Assert.True(local.Engine.SetProcessing(LocalProcessing.ProcessorOnly));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        var serving = RealLocalEngine.OneHost();
        steps.HoldNextRecognition();

        var heard = local.Engine.Recognize(RealLocalEngine.Noise(1), Language.English, CancellationToken.None);
        steps.WaitUntilRunning();
        var translated = local.Engine.Translate("こんにちは", Language.Japanese, Language.English, "", [], CancellationToken.None);
        steps.WaitUntilQueued();
        Assert.True(local.Engine.SetProcessing(LocalProcessing.Automatic));
        Assert.True(local.Engine.ComputePolicy.ReloadPending);

        steps.Release();
        // Both answered by the host they were sent to (stories260K's reply never ends, which the host says), none stopped.
        Assert.Equal(FailureCause.NoSpeech, (await heard.WaitAsync(Generous)).Failure?.Cause);
        Assert.Equal(LocalEngineHost.ReplyUnended, (await translated.WaitAsync(Generous)).Failure);
        Assert.Equal(LocalModelsHardware.ProcessorByChoice, local.Engine.ComputePolicy.LastLoad);
        Assert.Equal([serving], RealLocalEngine.Hosts());
    }

    [Fact]
    public async Task A_model_set_switch_is_told_though_a_processing_change_had_already_made_a_reload_pending()
    {
        using var folder = new ScratchFolder();
        var other = folder.File("other.gguf");
        File.Copy(RealEngineHost.TestTranslationModel, other);
        var host = new LocalEngineHost(RealLocalEngine.HostPath, RealEngineHost.TestModel, RealEngineHost.TestTranslationModel, () => { }, exitWait: Generous);
        try
        {
            Assert.True(host.Prefer(LocalProcessing.ProcessorOnly));
            Assert.Null(await host.Prepare(CancellationToken.None).WaitAsync(Generous));
            Assert.True(host.Prefer(LocalProcessing.Automatic));
            Assert.True(host.Policy.ReloadPending);
            var told = 0;
            host.PolicyChanged += () => Interlocked.Increment(ref told);

            host.Retarget(new(RealEngineHost.TestModel, other, null));

            // Directions reloads a set switch between utterances, unlike a processing change, so it must hear of it.
            Assert.True(host.SetSwitchPending);
            Assert.Equal(1, Volatile.Read(ref told));
        }
        finally
        {
            host.Shutdown();
        }
    }

    // The last notice told the policy as it stands now.
    private static void AssertToldLast(RealLocalEngine local, List<LocalComputePolicy> told) =>
        Assert.True(SpinWait.SpinUntil(() =>
        {
            lock (told)
            {
                return told.Count > 0 && told[^1] == local.Engine.ComputePolicy;
            }
        }, Generous), $"The last notice did not tell {local.Engine.ComputePolicy}.");

    private static int Count(List<LocalComputePolicy> told)
    {
        lock (told)
        {
            return told.Count;
        }
    }
}
