using System.Diagnostics;
using System.Reflection;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// The folder the build makes for the app holds the engine host, Whisper's win-x64 CPU and no-AVX builds with the C++
/// runtime they import, and their licences, so the local engine prepares from the app folder alone (Foundations
/// Runtime and Local inference, R9, S12).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostDeploymentTests
{
    private static readonly string[] CppRuntimeFiles =
        ["msvcp140.dll", "msvcp140_1.dll", "vcruntime140.dll", "vcruntime140_1.dll", "vcomp140.dll"];

    // The app project's own output for this configuration, where Program starts the host from AppContext.BaseDirectory.
    private static string AppFolder => Path.Combine(
        RepositoryRoot.Path, "src", "TranslationPortal", "bin",
        typeof(EngineHostDeploymentTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration,
        "net10.0-windows", "win-x64");

    [Fact]
    public void The_app_folder_holds_the_host_both_whisper_cpu_builds_with_their_runtime_and_licences_and_no_other_platforms_builds()
    {
        foreach (var file in new[] { EngineHostWire.HostFileName, "TranslationPortal.EngineHost.dll", "TranslationPortal.EngineHost.deps.json", "TranslationPortal.EngineHost.runtimeconfig.json", "Whisper.net.dll" })
        {
            Assert.True(File.Exists(Path.Combine(AppFolder, file)), $"{file} is not in the app folder.");
        }

        foreach (var build in new[] { Path.Combine("runtimes", "win-x64"), Path.Combine("runtimes", "noavx", "win-x64") })
        {
            // The four files Whisper.net loads from a CPU build, and what they import.
            foreach (var file in CppRuntimeFiles.Concat(["whisper.dll", "ggml-whisper.dll", "ggml-base-whisper.dll", "ggml-cpu-whisper.dll"]))
            {
                Assert.True(File.Exists(Path.Combine(AppFolder, build, file)), $"{file} is not beside the Whisper build in {build}.");
            }
        }

        var folders = Directory.EnumerateFiles(Path.Combine(AppFolder, "runtimes"), "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(AppFolder, Path.GetDirectoryName(file)!))
            .Distinct()
            .Order();
        Assert.Equal(
            new[] { Path.Combine("runtimes", "noavx", "win-x64"), Path.Combine("runtimes", "win-x64"), Path.Combine("runtimes", "win-x64", "native") },
            folders);

        Assert.Contains("Copyright (c) 2024 sandrohanea", File.ReadAllText(Path.Combine(AppFolder, "Whisper.net.LICENSE.txt")), StringComparison.Ordinal);
        Assert.Contains("Permission is hereby granted", File.ReadAllText(Path.Combine(AppFolder, "Whisper.net.LICENSE.txt")), StringComparison.Ordinal);
        Assert.Equal(
            File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal.EngineHost", "whisper.cpp.LICENSE.txt")),
            File.ReadAllText(Path.Combine(AppFolder, "whisper.cpp.LICENSE.txt")));
        Assert.Contains("Permission is hereby granted", File.ReadAllText(Path.Combine(AppFolder, "whisper.cpp.LICENSE.txt")), StringComparison.Ordinal);
        Assert.Contains("vcomp140.dll", File.ReadAllText(Path.Combine(AppFolder, "msvc-runtime.NOTICE.txt")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_host_started_from_the_app_folder_prepares_with_its_cpp_runtime_from_that_folder()
    {
        using var local = new RealLocalEngine(hostPath: Path.Combine(AppFolder, EngineHostWire.HostFileName));

        Assert.Null(await local.Engine.Prepare(CancellationToken.None));

        // A Whisper build's imports are looked for in its own folder, then System32: a copy missing there loads Windows'
        // own here and fails on a PC without the runtime installed.
        using var host = Process.GetProcessById(RealLocalEngine.Hosts().Single());
        var runtime = host.Modules.Cast<ProcessModule>()
            .Where(module => CppRuntimeFiles.Contains(module.ModuleName, StringComparer.OrdinalIgnoreCase))
            .ToArray();
        Assert.Contains(runtime, module => string.Equals(module.ModuleName, "vcomp140.dll", StringComparison.OrdinalIgnoreCase));
        Assert.All(runtime, module => Assert.StartsWith(AppFolder + Path.DirectorySeparatorChar, module.FileName, StringComparison.OrdinalIgnoreCase));
    }
}
