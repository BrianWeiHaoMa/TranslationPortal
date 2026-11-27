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
