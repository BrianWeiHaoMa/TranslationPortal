using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using TranslationPortal.EngineHost;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// The folder the build makes for the app holds the engine host, Whisper's win-x64 CPU, no-AVX and CUDA 12 builds and
/// LLamaSharp's win-x64 CPU and CUDA 12 builds, each with the C++ runtime it imports, NVIDIA's CUDA 12 runtime libraries
/// once, beside whisper.cpp's CUDA 12 build, and their licences, so the local engine prepares from the app folder alone
/// (Foundations Runtime and Local inference, R9, S12).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class EngineHostDeploymentTests(Xunit.Abstractions.ITestOutputHelper output)
{
    /// <summary>Names a published app folder for these checks to read and start the host from as well.</summary>
    internal const string PublishedFolderVariable = "TRANSLATIONPORTAL_PUBLISHED_FOLDER";

    private static readonly string[] CppRuntimeFiles =
        ["msvcp140.dll", "msvcp140_1.dll", "vcruntime140.dll", "vcruntime140_1.dll", "vcomp140.dll"];

    private static readonly string WhisperCudaBuild = Path.Combine("runtimes", "cuda12", "win-x64");
    private static readonly string LlamaCudaBuild = Path.Combine("runtimes", "win-x64", "native", "cuda12");
    private static readonly string[] WhisperCudaFiles = ["whisper.dll", "ggml-whisper.dll", "ggml-base-whisper.dll", "ggml-cpu-whisper.dll", "ggml-cuda-whisper.dll"];
    private static readonly string[] LlamaCudaFiles = ["llama.dll", "ggml.dll", "ggml-base.dll", "ggml-cpu.dll", "ggml-cuda.dll"];

    // Each folder of a native build the app ships: Whisper's CPU, no-AVX and CUDA 12 builds, llama.cpp's four CPU builds
    // and its CUDA 12 build.
    private static readonly string[] ShippedBuildFolders =
    [
        Path.Combine("runtimes", "win-x64"), Path.Combine("runtimes", "noavx", "win-x64"), Path.Combine("runtimes", "cuda12", "win-x64"),
        .. new[] { "avx", "avx2", "avx512", "noavx", "cuda12" }.Select(build => Path.Combine("runtimes", "win-x64", "native", build)),
    ];

    // The app project's own output for this configuration, where Program starts the host from AppContext.BaseDirectory.
    internal static string AppFolder => Path.Combine(
        RepositoryRoot.Path, "src", "TranslationPortal", "bin",
        typeof(EngineHostDeploymentTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration,
        "net10.0-windows", "win-x64");

    [Theory]
    [MemberData(nameof(ShippedFolders))]
    [Trait("Needs", "RuntimeFolders")]
    public void The_app_folder_holds_the_host_both_whisper_cpu_builds_with_their_runtime_and_licences_and_no_other_platforms_builds(string folder)
    {
        foreach (var file in new[] { EngineHostWire.HostFileName, "TranslationPortal.EngineHost.dll", "TranslationPortal.EngineHost.deps.json", "TranslationPortal.EngineHost.runtimeconfig.json", "Whisper.net.dll" })
        {
            Assert.True(File.Exists(Path.Combine(folder, file)), $"{file} is not in the app folder.");
        }

        foreach (var build in new[] { Path.Combine("runtimes", "win-x64"), Path.Combine("runtimes", "noavx", "win-x64") })
        {
            // The four files Whisper.net loads from a CPU build, and what they import.
            foreach (var file in CppRuntimeFiles.Concat(["whisper.dll", "ggml-whisper.dll", "ggml-base-whisper.dll", "ggml-cpu-whisper.dll"]))
            {
                Assert.True(File.Exists(Path.Combine(folder, build, file)), $"{file} is not beside the Whisper build in {build}.");
            }
        }

        foreach (var file in new[] { "LLamaSharp.dll", "CommunityToolkit.HighPerformance.dll", "System.Linq.Async.dll", "System.Numerics.Tensors.dll" })
        {
            Assert.True(File.Exists(Path.Combine(folder, file)), $"{file} is not in the app folder.");
        }

        string[] llamaBuilds = ["avx", "avx2", "avx512", "noavx"];
        foreach (var build in llamaBuilds.Select(build => Path.Combine("runtimes", "win-x64", "native", build)))
        {
            // The files LLamaSharp loads from a CPU build, and what they import.
            foreach (var file in CppRuntimeFiles.Concat(["llama.dll", "ggml.dll", "ggml-base.dll", "ggml-cpu.dll"]))
            {
                Assert.True(File.Exists(Path.Combine(folder, build, file)), $"{file} is not beside the llama.cpp build in {build}.");
            }
        }

        AssertOnlyWinX64Builds(folder);

        Assert.Contains("Copyright (c) 2024 sandrohanea", File.ReadAllText(Path.Combine(folder, "Whisper.net.LICENSE.txt")), StringComparison.Ordinal);
        Assert.Contains("Permission is hereby granted", File.ReadAllText(Path.Combine(folder, "Whisper.net.LICENSE.txt")), StringComparison.Ordinal);
        Assert.Equal(
            File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal.EngineHost", "whisper.cpp.LICENSE.txt")),
            File.ReadAllText(Path.Combine(folder, "whisper.cpp.LICENSE.txt")));
        Assert.Contains("Permission is hereby granted", File.ReadAllText(Path.Combine(folder, "whisper.cpp.LICENSE.txt")), StringComparison.Ordinal);
        Assert.Contains("vcomp140.dll", File.ReadAllText(Path.Combine(folder, "msvc-runtime.NOTICE.txt")), StringComparison.Ordinal);
        foreach (var notice in new[] { "LLamaSharp.LICENSE.txt", "llama.cpp.LICENSE.txt", "CommunityToolkit.LICENSE.txt", "System.Linq.Async.LICENSE.txt" })
        {
            Assert.Equal(
                File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal.EngineHost", notice)),
                File.ReadAllText(Path.Combine(folder, notice)));
            Assert.Contains("Permission is hereby granted", File.ReadAllText(Path.Combine(folder, notice)), StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(ShippedFolders))]
    public void The_app_folder_ships_misakisharps_three_front_ends_with_their_notices_and_nothing_r9_excludes(string folder)
    {
        var copied = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal.EngineHost", "Misaki");
        // Each licence as its publisher words it, beside the host: MisakiSharp's, and those of the sources its Japanese and
        // Mandarin code and tables derive from.
        (string File, string Says)[] notices =
        [
            ("MisakiSharp.LICENSE.txt", "Apache License"), ("MisakiSharp.NOTICE.txt", "removed are the English number verbalization"),
            ("UniDic.LICENSE.txt", "The UniDic Consortium"), ("cutlet.LICENSE.txt", "MIT License"),
            ("Convert-Numbers-to-Japanese.LICENSE.txt", "The MIT License"), ("jieba.LICENSE.txt", "The MIT License"),
            ("pypinyin.LICENSE.txt", "The MIT License"), ("pinyin-data.LICENSE.txt", "The MIT License"), ("phrase-pinyin-data.LICENSE.txt", "MIT License"),
            ("Unicode.LICENSE.txt", "UNICODE LICENSE V3"),
        ];
        foreach (var (notice, says) in notices)
        {
            Assert.Equal(File.ReadAllText(Path.Combine(copied, notice)), File.ReadAllText(Path.Combine(folder, notice)));
            Assert.Contains(says, File.ReadAllText(Path.Combine(folder, notice)), StringComparison.Ordinal);
        }

        Assert.Contains("the Kokoro v1.1 Mandarin front end with its tables (zh_g2p_v2.tsv.gz", File.ReadAllText(Path.Combine(folder, "MisakiSharp.NOTICE.txt")), StringComparison.Ordinal);

        var files = FilesOf(folder).ToList();
        Assert.DoesNotContain(files, file => Path.GetFileName(file).Contains("espeak", StringComparison.OrdinalIgnoreCase));
        // Nor, loose in the folder, a table MisakiSharp's front ends would otherwise read: the v1.1 Mandarin one, its
        // segmentation tables, or the ja_words list.
        Assert.DoesNotContain(files, file => new[] { "zh_", "ja_", "posseg", "finalseg" }.Any(Path.GetFileName(file).Contains));
        Assert.DoesNotContain(files, file => Path.GetFileName(file).StartsWith("MisakiSharp", StringComparison.OrdinalIgnoreCase) && !file.EndsWith(".txt", StringComparison.Ordinal));

        // Every assembly in the folder: of MisakiSharp's resources only the English tables with the lexicons' GOLD sections,
        // UniDic's tables, and the Kokoro v1.0 Mandarin table, never the v1.1 one built from CC-CEDICT nor the ja_words list;
        // of its code only the three front ends, with neither the espeak fallback, the number verbalization, nor the v1.1
        // Mandarin front end.
        string[] tables =
        [
            "MisakiSharp.en_lexicon_gb_gold.tsv.gz", "MisakiSharp.en_lexicon_us_gold.tsv.gz", "MisakiSharp.en_tagger.bin.gz", "MisakiSharp.en_tokenizer.tsv.gz",
            "MisakiSharp.ja_char_unk.tsv.gz", "MisakiSharp.ja_lexicon.tsv.gz", "MisakiSharp.ja_matrix_compact.bin.gz", "MisakiSharp.zh_g2p.tsv.gz",
        ];
        List<string> misakiResources = [];
        List<string> misakiTypes = [];
        foreach (var file in files.Where(file => file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
        {
            var assembly = ShippedAssembly.Read(file);
            Assert.DoesNotContain(assembly.Resources, name => name.Contains("espeak", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(assembly.Types, type => type.Contains("espeak", StringComparison.OrdinalIgnoreCase) || type.Contains("Num2Words", StringComparison.Ordinal));
            misakiResources.AddRange(assembly.Resources.Where(name => name.StartsWith("MisakiSharp.", StringComparison.Ordinal)));
            misakiTypes.AddRange(assembly.Types.Where(type => type.StartsWith("MisakiSharp.", StringComparison.Ordinal)));
            Assert.DoesNotContain(assembly.Methods, method => method is "MisakiSharp.EnglishG2P/Lexicon.GetNumber" or "MisakiSharp.EnglishG2P/Lexicon.IsNumber");
            foreach (var lexicon in assembly.Resources.Where(name => name.StartsWith("MisakiSharp.en_lexicon_", StringComparison.Ordinal)))
            {
                var lines = assembly.GzipLines(lexicon).ToList();
                Assert.Equal(["##GOLD"], lines.Where(line => line.StartsWith("##", StringComparison.Ordinal)));
                // The GOLD section's own entries at beb91a9 and nothing beside them, with the line saying it was cut.
                Assert.Equal(lexicon.Contains("_us_", StringComparison.Ordinal) ? 178_649 : 172_935, lines.Count);
                Assert.StartsWith("# Changed by TranslationPortal", lines[1], StringComparison.Ordinal);
            }

            if (assembly.Resources.Contains("MisakiSharp.zh_g2p.tsv.gz"))
            {
                // The v1.0 table at beb91a9: pypinyin's own phrases (47,111), not the v1.1 table's, with its pinyin-to-IPA
                // lines and jieba's word frequencies.
                var lines = assembly.GzipLines("MisakiSharp.zh_g2p.tsv.gz").ToList();
                Assert.Equal(418_430, lines.Count);
                Assert.Equal(47_111, lines.Count(line => line[0] is not ('#' or '@') && line.IndexOf('\t', StringComparison.Ordinal) > 1));
            }

            if (Path.GetFileName(file) == "TranslationPortal.EngineHost.dll")
            {
                // The host holds no data but the three front ends', whatever it is named.
                Assert.Equal(tables, assembly.Resources.Order(StringComparer.Ordinal));
            }
        }

        Assert.Equal(tables, misakiResources.Order(StringComparer.Ordinal));
        Assert.All(misakiTypes, type => Assert.Matches(@"^MisakiSharp\.(English(G2P|Tokenizer|Tagger)|JapaneseG2P|JapaneseTagger|ChineseG2P)(/|$)", type));
        Assert.Contains("MisakiSharp.EnglishG2P", misakiTypes);
        Assert.Contains("MisakiSharp.JapaneseG2P", misakiTypes);
        Assert.Contains("MisakiSharp.ChineseG2P", misakiTypes);
    }

    [Theory]
    [MemberData(nameof(ShippedFolders))]
    public void The_app_folder_ships_the_spanish_front_end_with_its_licence_and_notice_and_only_its_curated_exceptions(string folder)
    {
        var library = Path.Combine(folder, "DotNetG2P.Spanish.dll");

        Assert.True(File.Exists(library), "DotNetG2P.Spanish.dll is not in the app folder.");
        Assert.Contains("Apache License", File.ReadAllText(Path.Combine(folder, "DotNetG2P.Spanish.LICENSE.txt")), StringComparison.Ordinal);
        Assert.Contains("This product includes software and data", File.ReadAllText(Path.Combine(folder, "DotNetG2P.Spanish.NOTICE.txt")), StringComparison.Ordinal);
        // Its one table holds rows its author curated, none taken from eSpeak or another copyleft source (R9).
        var assembly = ShippedAssembly.Read(library);
        var table = Assert.Single(assembly.Resources);
        var rows = assembly.Lines(table).Skip(1).Where(line => line.Length > 0).Select(line => line.Split('\t')).ToList();
        Assert.Equal(25, rows.Count);
        Assert.All(rows, row => Assert.Equal("curated", row[5]));
        Assert.DoesNotContain(assembly.Types, type => type.Contains("espeak", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Each folder the host runs from: the app's build output, the checks' own folder, from which the rigs start the host
    /// (<see cref="RealLocalEngine.HostPath"/>), when <see cref="PublishedFolderVariable"/> names one, a published folder,
    /// and when <see cref="PublishedArchiveTests.ExtractedArchiveVariable"/> names one, the archive extracted. All but the
    /// checks' own folder are shipped as they are.
    /// </summary>
    public static TheoryData<string, bool> HostFolders()
    {
        var folders = new TheoryData<string, bool> { { AppFolder, true }, { AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar), false } };
        if (PublishedFolderFactAttribute.Folder is { } published)
        {
            folders.Add(published, true);
        }

        if (ExtractedArchiveFactAttribute.Folder is { } extracted)
        {
            folders.Add(extracted, true);
        }

        return folders;
    }

    [Theory]
    [MemberData(nameof(HostFolders))]
    [Trait("Needs", "RuntimeFolders")]
    public void The_folder_holds_both_cuda_12_builds_and_nvidias_three_libraries_once_with_every_import_resolving_without_a_toolkit(string folder, bool shipped)
    {
        // whisper.cpp's CUDA 12 build where Whisper.net looks for it, and llama.cpp's where LLamaSharp does, each with the
        // files its library loads and the C++ runtime beside it.
        foreach (var (build, files) in new[] { (WhisperCudaBuild, WhisperCudaFiles), (LlamaCudaBuild, LlamaCudaFiles) })
        {
            foreach (var file in files.Concat(CppRuntimeFiles))
            {
                Assert.True(File.Exists(Path.Combine(folder, build, file)), $"{file} is not beside the CUDA 12 build in {build}.");
            }

            // CUDA 12's libraries, not CUDA 13's: Whisper.net's other CUDA package imports cublas64_13.dll.
            var cuda = NativeImports.Of(Path.Combine(folder, build, files.Single(file => file.StartsWith("ggml-cuda", StringComparison.Ordinal))));
            Assert.Contains("cudart64_12.dll", cuda, StringComparer.OrdinalIgnoreCase);
            Assert.Contains("cublas64_12.dll", cuda, StringComparer.OrdinalIgnoreCase);
        }

        // NVIDIA's three libraries once, beside whisper.cpp's build, where the host loads each by path before either build,
        // after those it imports: cuBLAS imports cuBLASLt.
        string[] nvidia = ["cudart64_12.dll", "cublas64_12.dll", "cublasLt64_12.dll"];
        var preloaded = HostBuilds.CudaRuntimeLibraries;
        Assert.Equal(nvidia.Order(StringComparer.OrdinalIgnoreCase), preloaded.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Contains("cublasLt64_12.dll", NativeImports.Of(Path.Combine(folder, WhisperCudaBuild, "cublas64_12.dll")), StringComparer.OrdinalIgnoreCase);
        for (var at = 0; at < preloaded.Count; at++)
        {
            var before = preloaded.Take(at).ToList();
            Assert.All(
                NativeImports.Of(Path.Combine(folder, WhisperCudaBuild, preloaded[at])).Where(import => preloaded.Contains(import, StringComparer.OrdinalIgnoreCase)),
                import => Assert.True(before.Contains(import, StringComparer.OrdinalIgnoreCase), $"{preloaded[at]} is loaded before {import}, which it imports."));
        }

        // Every library of every build, CPU and CUDA, is built for x64 and finds each import in its own folder, in Windows,
        // or in the display driver's nvcuda.dll, and a CUDA build's also among NVIDIA's libraries the host loaded before
        // it: never in a CUDA toolkit or a runtime installed beside Windows.
        var unresolved = Directory.EnumerateFiles(Path.Combine(folder, "runtimes"), "*.dll", SearchOption.AllDirectories)
            .Where(library => ShippedBuildFolders.Contains(Path.GetRelativePath(folder, Path.GetDirectoryName(library)!)))
            .SelectMany(library =>
            {
                var build = Path.GetRelativePath(folder, Path.GetDirectoryName(library)!);
                IReadOnlyList<string> loaded = build == WhisperCudaBuild || build == LlamaCudaBuild ? preloaded : [];
                return NativeImports.Of(library)
                    .Where(import => !NativeImports.Resolves(import, Path.GetDirectoryName(library)!, loaded.Select(name => Path.Combine(folder, WhisperCudaBuild, name))))
                    .Select(import => $"{Path.GetRelativePath(folder, library)} imports {import}")
                    .Concat(NativeImports.IsX64(library) ? [] : [$"{Path.GetRelativePath(folder, library)} is not built for x64"]);
            })
            .ToList();
        Assert.Empty(unresolved);
        Assert.DoesNotContain(
            Directory.EnumerateFiles(Path.Combine(folder, "runtimes"), "*.dll", SearchOption.AllDirectories).SelectMany(NativeImports.Of),
            import => import.Contains("_13", StringComparison.Ordinal));

        // Of NVIDIA's files, those three in that one folder and NVIDIA's licence for them, and nothing else: no second copy,
        // no other CUDA library, import library or tool, by name or by maker (S12, R9).
        var fromNvidia = FilesOf(folder)
            .Where(file => Regex.IsMatch(Path.GetFileName(file), @"^(cu(da|blas|dnn|fft|rand|sparse|solver|pti|file)|nv(rtc|blas|jpeg|jitlink|toolsext|ml|cuda|fatbin|ptx)|npp|libcu)", RegexOptions.IgnoreCase)
                || (Path.GetExtension(file) is ".dll" or ".exe" && FileVersionInfo.GetVersionInfo(file).CompanyName?.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) == true))
            .Select(file => Path.GetRelativePath(folder, file))
            .Order(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(
            nvidia.Select(file => Path.Combine(WhisperCudaBuild, file))
                .Concat(["cuda_cudart.LICENSE.txt", "libcublas.LICENSE.txt"])
                .Order(StringComparer.OrdinalIgnoreCase),
            fromNvidia);
        foreach (var licence in new[] { "cuda_cudart.LICENSE.txt", "libcublas.LICENSE.txt" })
        {
            var text = File.ReadAllText(Path.Combine(folder, licence));
            Assert.StartsWith("End User License Agreement", text, StringComparison.Ordinal);
            Assert.Contains("Attachment A", text, StringComparison.Ordinal);
        }

        if (shipped)
        {
            AssertOnlyWinX64Builds(folder);
        }
    }

    public static TheoryData<string> HostFolderPaths() => new(HostFolders().Select(row => (string)row[0]));

    /// <summary>The folders shipped as they are: the app's build output and, when named, a published folder and the archive extracted.</summary>
    public static TheoryData<string> ShippedFolders() => new(HostFolders().Where(row => (bool)row[1]).Select(row => (string)row[0]));

    [Theory]
    [MemberData(nameof(HostFolderPaths))]
    [Trait("Needs", "RuntimeFolders")]
    public async Task Hardware_smoke_automatic_reports_the_builds_serving_on_this_PC(string folder)
    {
        // Run Automatic unmasked, including the real fallback if CUDA ends its process during a load.
        using var environment = new EngineHostEnvironment();
        environment.Set("CUDA_PATH", null);
        environment.Set("CUDA_VISIBLE_DEVICES", null);
        using var local = new RealLocalEngine(hostPath: Path.Combine(folder, EngineHostWire.HostFileName));
        Assert.Null(await local.Engine.Prepare(CancellationToken.None));
        var placement = local.Engine.ComputePolicy.LastLoad;
        var modules = EngineHostModules.ModulesOf(Assert.Single(RealLocalEngine.Hosts()));
        var whisper = Assert.Single(modules, module => EngineHostModules.IsLibrary(module, "whisper.dll"));
        var llama = Assert.Single(modules, module => EngineHostModules.IsLibrary(module, "llama.dll"));
        var recognitionOnCard = EngineHostModules.In(whisper, Path.Combine(folder, WhisperCudaBuild));
        var translationOnCard = EngineHostModules.In(llama, Path.Combine(folder, LlamaCudaBuild));
        output.WriteLine($"Automatic: {placement}, recognition on GPU: {recognitionOnCard}, translation on GPU: {translationOnCard}");
        Assert.True(placement is LocalModelsHardware.GraphicsCard or LocalModelsHardware.ProcessorWithoutCard or LocalModelsHardware.ProcessorAfterCardFailed);
        Assert.Equal(placement == LocalModelsHardware.GraphicsCard, recognitionOnCard);
        Assert.Equal(placement == LocalModelsHardware.GraphicsCard, translationOnCard);
        if (!File.Exists(Path.Combine(Environment.SystemDirectory, NativeImports.DisplayDriverLibrary)))
        {
            Assert.Equal(LocalModelsHardware.ProcessorWithoutCard, placement);
        }

        if (recognitionOnCard)
        {
            Assert.Contains(modules, module => EngineHostModules.IsLibrary(module, NativeImports.DisplayDriverLibrary));
            Assert.All(HostBuilds.CudaRuntimeLibraries, library => Assert.Contains(modules, module =>
                EngineHostModules.IsLibrary(module, library) && EngineHostModules.In(module, Path.Combine(folder, WhisperCudaBuild))));
        }

        var heard = await local.Engine.Recognize(RealLocalEngine.Noise(1), Language.English, CancellationToken.None).WaitAsync(EventWait.Limit);
        Assert.True(heard.Failure is null or { Cause: FailureCause.NoSpeech }, heard.Failure?.Sentence);
        await local.AssertServes();
    }

    [Theory]
    [MemberData(nameof(HostFolderPaths))]
    [Trait("Needs", "RuntimeFolders")]
    public async Task The_host_started_from_the_folder_prepares_and_answers_on_the_cpu_builds_with_its_cpp_runtime_from_that_folder(string folder)
    {
        using var environment = EngineHostEnvironment.WithoutCard();
        using var local = new RealLocalEngine(hostPath: Path.Combine(folder, EngineHostWire.HostFileName));

        Assert.Null(await local.Engine.Prepare(CancellationToken.None));

        // A Whisper build's imports are looked for in its own folder, then System32: a copy missing there loads Windows'
        // own here and fails on a PC without the runtime installed.
        using var host = Process.GetProcessById(RealLocalEngine.Hosts().Single());
        var modules = host.Modules.Cast<ProcessModule>().ToArray();
        var runtime = modules.Where(module => CppRuntimeFiles.Contains(module.ModuleName, StringComparer.OrdinalIgnoreCase)).ToArray();
        Assert.Contains(runtime, module => string.Equals(module.ModuleName, "vcomp140.dll", StringComparison.OrdinalIgnoreCase));
        Assert.All(runtime, module => Assert.StartsWith(folder + Path.DirectorySeparatorChar, module.FileName, StringComparison.OrdinalIgnoreCase));
        // The translation model loaded too, through a llama.cpp CPU build in the folder.
        var llama = Assert.Single(modules, module => string.Equals(module.ModuleName, "llama.dll", StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith(Path.Combine(folder, "runtimes", "win-x64", "native") + Path.DirectorySeparatorChar, llama.FileName, StringComparison.OrdinalIgnoreCase);
        // The first host tried the card, which cannot serve with CUDA devices hidden; the host serving in its place loaded only the CPU
        // builds, nothing of a CUDA build or NVIDIA's, and the run keeps to them.
        Assert.False(local.Engine.HostBuilds.CardAllowed);
        Assert.DoesNotContain(modules, module =>
            module.FileName.StartsWith(Path.Combine(folder, WhisperCudaBuild) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || module.FileName.StartsWith(Path.Combine(folder, LlamaCudaBuild) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || module.ModuleName.StartsWith("cudart", StringComparison.OrdinalIgnoreCase)
            || module.ModuleName.StartsWith("cublas", StringComparison.OrdinalIgnoreCase)
            || string.Equals(module.ModuleName, NativeImports.DisplayDriverLibrary, StringComparison.OrdinalIgnoreCase));
        var whisper = Assert.Single(modules, module => string.Equals(module.ModuleName, "whisper.dll", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(Path.GetRelativePath(folder, Path.GetDirectoryName(whisper.FileName)!), new[] { Path.Combine("runtimes", "win-x64"), Path.Combine("runtimes", "noavx", "win-x64") });
        await local.AssertServes();
    }

    // Every file of the folder. A Release publish lands inside the Release build output, in publish, and is checked as a
    // folder of its own.
    private static IEnumerable<string> FilesOf(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(file => !file.StartsWith(Path.Combine(folder, "publish") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));

    // The folders under runtimes holding a build or its notices, and no other: no Linux, x86, arm64 or CUDA 13 build.
    private static void AssertOnlyWinX64Builds(string folder)
    {
        var folders = Directory.EnumerateFiles(Path.Combine(folder, "runtimes"), "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(folder, Path.GetDirectoryName(file)!))
            .Distinct()
            .Order();
        Assert.Equal(ShippedBuildFolders.Append(Path.Combine("runtimes", "win-x64", "native")).Order(), folders);
    }
}
