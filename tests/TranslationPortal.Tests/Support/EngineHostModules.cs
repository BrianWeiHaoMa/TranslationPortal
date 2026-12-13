using System.Diagnostics;
using TranslationPortal.EngineHost;

namespace TranslationPortal.Tests.Support;

/// <summary>Which native builds a running engine host has loaded, read from its modules: the CUDA 12 builds' folders, NVIDIA's libraries, the CPU builds.</summary>
internal static class EngineHostModules
{
    public static readonly string WhisperCudaBuild = Path.Combine(AppContext.BaseDirectory, "runtimes", "cuda12", "win-x64");
    public static readonly string LlamaCudaBuild = Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64", "native", "cuda12");

    // Nothing of a CUDA build or NVIDIA's, and the CPU builds' whisper.cpp and llama.cpp.
    public static void AssertUntried(int host)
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

    public static ProcessModule[] ModulesOf(int id)
    {
        using var process = Process.GetProcessById(id);
        return [.. process.Modules.Cast<ProcessModule>()];
    }

    public static bool IsLibrary(ProcessModule module, string name) => string.Equals(module.ModuleName, name, StringComparison.OrdinalIgnoreCase);

    public static bool In(ProcessModule module, string folder) =>
        string.Equals(Path.GetDirectoryName(module.FileName), folder, StringComparison.OrdinalIgnoreCase);
}
