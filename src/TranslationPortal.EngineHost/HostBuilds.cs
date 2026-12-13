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
public static class HostBuilds
{
    /// <summary>
    /// NVIDIA's CUDA 12 runtime libraries, which both CUDA 12 builds import, in the order each follows those it imports
    /// (cuBLAS imports cuBLASLt). The app folder holds them once, beside whisper.cpp's CUDA 12 build.
    /// </summary>
    public static readonly IReadOnlyList<string> CudaRuntimeLibraries = ["cudart64_12.dll", "cublasLt64_12.dll", "cublas64_12.dll"];

    private static readonly string WhisperCudaFolder = Path.Combine(AppContext.BaseDirectory, "runtimes", "cuda12", "win-x64");
    private static readonly string LlamaCudaFolder = Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64", "native", "cuda12");

    /// <summary>
    /// Whether NVIDIA's display driver answered with at least one CUDA device when the card was allowed, so a load that
    /// did not serve on the card can tell a card that failed from a PC with none to try.
    /// </summary>
    internal static bool CardFound { get; private set; }

    internal static void Choose(bool cardAllowed)
    {
        if (!cardAllowed)
        {
            RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
            NativeLibraryConfig.All.WithCuda(false);
            return;
        }

        // On a PC with the display driver and no CUDA toolkit, Windows finds NVIDIA's libraries by name only once loaded:
        // Whisper.net 1.9.1 tries its CUDA 12 build only when it finds `cudart64_12`, and llama.cpp's CUDA 12 build, loaded
        // from its own folder, which holds no copy, imports all three. Windows resolves an import to a library already
        // loaded under that name, so each is loaded here by path, after those it imports.
        CardFound = CudaDevices.Found();
        foreach (var library in CudaRuntimeLibraries)
        {
            NativeLibrary.TryLoad(Path.Combine(WhisperCudaFolder, library), out _);
        }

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
    /// The driver's own count of CUDA devices, through `nvcuda.dll`, which only NVIDIA's display driver installs in
    /// System32: none without that driver, or when it initializes no device.
    /// </summary>
    private static class CudaDevices
    {
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int CuInit(uint flags);

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int CuDeviceGetCount(out int count);

        internal static bool Found()
        {
            if (!NativeLibrary.TryLoad("nvcuda.dll", typeof(HostBuilds).Assembly, DllImportSearchPath.System32, out var driver)
                || !NativeLibrary.TryGetExport(driver, "cuInit", out var init)
                || !NativeLibrary.TryGetExport(driver, "cuDeviceGetCount", out var getCount))
            {
                return false;
            }

            // CUDA_SUCCESS is 0.
            return Marshal.GetDelegateForFunctionPointer<CuInit>(init)(0) == 0
                && Marshal.GetDelegateForFunctionPointer<CuDeviceGetCount>(getCount)(out var count) == 0
                && count > 0;
        }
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
