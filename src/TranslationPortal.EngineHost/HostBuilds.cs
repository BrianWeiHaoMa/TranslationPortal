using System.Diagnostics;
using System.Runtime.InteropServices;
using LLama.Abstractions;
using LLama.Native;
using TranslationPortal.Engines;
using Whisper.net.LibraryLoader;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Which native builds of whisper.cpp and llama.cpp this host loads (Composition Engines): with the card allowed, each
/// library tries its CUDA 12 build before its CPU builds; otherwise only the CPU builds. Each library keeps the build it
/// first loaded for the life of the process, so the choice is made once, before the first native call, and a host that
/// did not serve on the card is replaced rather than switched.
/// </summary>
internal static class HostBuilds
{
    private static readonly string WhisperCudaFolder = Path.Combine(AppContext.BaseDirectory, "runtimes", "cuda12", "win-x64");
    private static readonly string LlamaCudaFolder = Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64", "native", "cuda12");

    internal static void Choose(bool cardAllowed)
    {
        if (!cardAllowed)
        {
            RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
            NativeLibraryConfig.All.WithCuda(false);
            return;
        }

        // Whisper.net 1.9.1 tries its CUDA 12 build only when Windows finds `cudart64_12` by name, which on a PC with the
        // display driver and no CUDA toolkit it does not: the build folder's own copy, loaded by path, is the one found.
        NativeLibrary.TryLoad(Path.Combine(WhisperCudaFolder, "cudart64_12.dll"), out _);
        RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cuda12, RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
        NativeLibraryConfig.All.WithSelectingPolicy(new CudaFirst());
    }

    /// <summary>The build serving recognition, once its model has loaded.</summary>
    internal static string Recognition() =>
        RuntimeOptions.LoadedLibrary == RuntimeLibrary.Cuda12 && LoadedFrom("whisper.dll", WhisperCudaFolder)
            ? EngineHostWire.Builds.Card
            : EngineHostWire.Builds.Cpu;

    /// <summary>The build serving translation, once its model has loaded with every layer asked onto the card.</summary>
    internal static string Translation() =>
        LoadedFrom("llama.dll", LlamaCudaFolder) && NativeApi.llama_supports_gpu_offload()
            ? EngineHostWire.Builds.Card
            : EngineHostWire.Builds.Cpu;

    // Which file Windows loaded under the library's name in this process.
    private static bool LoadedFrom(string library, string folder)
    {
        using var self = Process.GetCurrentProcess();
        return self.Modules.Cast<ProcessModule>().Any(module =>
            string.Equals(module.ModuleName, library, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetDirectoryName(module.FileName), folder, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// llama.cpp's CUDA 12 build first, then LLamaSharp's own CPU candidates. Its default policy offers a CUDA build only
    /// for the toolkit version `CUDA_PATH` names, so a PC with the display driver and no toolkit would never try one.
    /// </summary>
    private sealed class CudaFirst : INativeLibrarySelectingPolicy
    {
        public IEnumerable<INativeLibrary> Apply(
            NativeLibraryConfig.Description description, SystemInfo systemInfo, NativeLogConfig.LLamaLogCallback? logCallback)
        {
            yield return new NativeLibraryWithCuda(12, description.Library, description.AvxLevel, description.SkipCheck);
            foreach (var library in new DefaultNativeLibrarySelectingPolicy().Apply(description with { UseCuda = false }, systemInfo, logCallback))
            {
                yield return library;
            }
        }
    }
}
