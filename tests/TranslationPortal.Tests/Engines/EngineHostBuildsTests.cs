using System.Diagnostics;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// Which native builds the real engine host loads, from the checks' folder with the CUDA 12 builds beside the CPU builds,
/// on this PC, which has no graphics card and no NVIDIA driver (Composition Engines, S10, R6, P5).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostBuildsTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);
    private static readonly string WhisperCudaBuild = Path.Combine(AppContext.BaseDirectory, "runtimes", "cuda12", "win-x64");
    private static readonly string LlamaCudaBuild = Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64", "native", "cuda12");

    [Fact]
    public async Task A_host_allowed_the_card_tries_each_librarys_cuda_build_without_a_toolkit_and_names_the_cpu_builds_that_serve_here()
    {
        // Started with no CUDA_PATH, as on a PC with the display driver and no CUDA toolkit.
        using var host = new RealEngineHost();

        var loaded = await host.Answer(
            host.Send(new EngineHostRequest(0, EngineHostWire.Load, RecognitionModel: RealEngineHost.TestModel, TranslationModel: RealEngineHost.TestTranslationModel)),
            Generous);

        Assert.Null(loaded.Cause);
        Assert.Equal(EngineHostWire.Builds.Cpu, loaded.RecognitionBuild);
        Assert.Equal(EngineHostWire.Builds.Cpu, loaded.TranslationBuild);
        var modules = ModulesOf(Assert.Single(RealLocalEngine.Hosts()));
        // Each library reached into its CUDA 12 build folder before settling on a CPU build.
        Assert.Contains(modules, module => In(module, WhisperCudaBuild));
        Assert.Contains(modules, module => In(module, LlamaCudaBuild));
        Assert.DoesNotContain(modules, module => IsLibrary(module, "whisper.dll") && In(module, WhisperCudaBuild));
        Assert.DoesNotContain(modules, module => IsLibrary(module, "llama.dll") && In(module, LlamaCudaBuild));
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
        using var local = new RealLocalEngine();
        Assert.True(local.Engine.HostBuilds.CardAllowed);

        // The first load tries the card; its answer says the card did not serve, and the same Prepare ends on the CPU builds.
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.False(local.Engine.HostBuilds.CardAllowed);
        var first = RealLocalEngine.OneHost();
        AssertUntried(first);
        await AssertServes(local);

        // A serving host that is killed is replaced by one on the CPU builds, the card untried.
        using (var killed = Process.GetProcessById(first))
        {
            killed.Kill();
        }

        Assert.True(RealLocalEngine.Ends(first, Generous));
        var replacement = RealLocalEngine.OneHost(not: first);
        // Served once it has loaded.
        await AssertServes(local);
        AssertUntried(replacement);

        // So is the host loaded once the removed models are present again.
        Assert.True(await local.Engine.RemoveModelsAsync().WaitAsync(Generous));
        Assert.True(local.Models.StartDownload());
        Assert.True(SpinWait.SpinUntil(() => local.Engine.IsReady, Generous));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        AssertUntried(RealLocalEngine.OneHost(not: replacement));
        await AssertServes(local);
        Assert.False(local.Engine.HostBuilds.CardAllowed);
    }

    [Fact]
    public async Task A_host_ended_from_outside_before_answering_a_card_load_is_followed_by_the_cpu_builds_in_the_same_prepare_for_the_rest_of_the_run()
    {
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
        Assert.Equal(FailureCause.NoSpeech, (await waiting.WaitAsync(Generous)).Failure?.Cause);
        var serving = RealLocalEngine.OneHost(not: tried);
        AssertUntried(serving);

        // Composition Engines: an exit fails every step its host held; the CPU builds that follow rescue none. Silence
        // was answered without computing, so the host is idle here.
        var idle = RealLocalEngine.ComputedBy(serving);
        var holding = local.Engine.Recognize(RealLocalEngine.Noise(600), Language.English, CancellationToken.None);
        RealLocalEngine.WaitUntilComputing(serving, idle);
        using (var process = Process.GetProcessById(serving))
        {
            process.Kill();
        }

        Assert.Equal(StepFailure.EngineStopped, (await holding.WaitAsync(Generous)).Failure);
        var replacement = RealLocalEngine.OneHost(not: serving);
        await AssertServes(local);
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
        using var local = new RealLocalEngine();
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));
        Assert.False(local.Engine.HostBuilds.CardAllowed);
        var first = RealLocalEngine.OneHost();

        local.Engine.Release();
        Assert.True(RealLocalEngine.Ends(first, Generous));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None).WaitAsync(Generous));

        AssertUntried(RealLocalEngine.OneHost(not: first));
        await AssertServes(local);
        Assert.False(local.Engine.HostBuilds.CardAllowed);
    }

    private static async Task AssertServes(RealLocalEngine local)
    {
        var heard = await local.Engine.Recognize(new float[16_000], Language.English, CancellationToken.None).WaitAsync(Generous);
        var translated = await local.Engine.Translate("hello", Language.English, Language.Japanese, "", [], CancellationToken.None).WaitAsync(Generous);

        Assert.Equal(FailureCause.NoSpeech, heard.Failure?.Cause);
        // stories260K's reply is not Japanese, so the host refuses it at translate; what matters is that the host answered.
        Assert.NotEqual(StepFailure.EngineStopped, translated.Failure);
        Assert.NotEqual(LocalEngineHost.CouldNotLoad, translated.Failure);
    }

    // Nothing of a CUDA build or NVIDIA's, and the CPU builds' whisper.cpp and llama.cpp.
    private static void AssertUntried(int host)
    {
        var modules = ModulesOf(host);
        Assert.DoesNotContain(modules, module =>
            In(module, WhisperCudaBuild) || In(module, LlamaCudaBuild)
            || module.ModuleName.StartsWith("cudart", StringComparison.OrdinalIgnoreCase)
            || module.ModuleName.StartsWith("cublas", StringComparison.OrdinalIgnoreCase)
            || IsLibrary(module, NativeImports.DisplayDriverLibrary));
        Assert.Contains(modules, module => IsLibrary(module, "whisper.dll"));
        Assert.Contains(modules, module => IsLibrary(module, "llama.dll"));
    }

    private static ProcessModule[] ModulesOf(int id)
    {
        using var process = Process.GetProcessById(id);
        return [.. process.Modules.Cast<ProcessModule>()];
    }

    private static bool IsLibrary(ProcessModule module, string name) => string.Equals(module.ModuleName, name, StringComparison.OrdinalIgnoreCase);

    private static bool In(ProcessModule module, string folder) =>
        string.Equals(Path.GetDirectoryName(module.FileName), folder, StringComparison.OrdinalIgnoreCase);
}
