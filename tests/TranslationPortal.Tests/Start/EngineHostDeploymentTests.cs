using System.Diagnostics;
using System.Reflection;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// The folder the build makes for the app holds the engine host, Whisper's win-x64 CPU and no-AVX builds and LLamaSharp's
/// win-x64 CPU builds, each with the C++ runtime it imports, and their licences, so the local engine prepares from the
/// app folder alone (Foundations Runtime and Local inference, R9, S12).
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

        foreach (var file in new[] { "LLamaSharp.dll", "CommunityToolkit.HighPerformance.dll", "System.Linq.Async.dll", "System.Numerics.Tensors.dll" })
        {
            Assert.True(File.Exists(Path.Combine(AppFolder, file)), $"{file} is not in the app folder.");
        }

        string[] llamaBuilds = ["avx", "avx2", "avx512", "noavx"];
        foreach (var build in llamaBuilds.Select(build => Path.Combine("runtimes", "win-x64", "native", build)))
        {
            // The files LLamaSharp loads from a CPU build, and what they import.
            foreach (var file in CppRuntimeFiles.Concat(["llama.dll", "ggml.dll", "ggml-base.dll", "ggml-cpu.dll"]))
            {
                Assert.True(File.Exists(Path.Combine(AppFolder, build, file)), $"{file} is not beside the llama.cpp build in {build}.");
            }
        }

        var folders = Directory.EnumerateFiles(Path.Combine(AppFolder, "runtimes"), "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(AppFolder, Path.GetDirectoryName(file)!))
            .Distinct()
            .Order();
        Assert.Equal(
            new[] { Path.Combine("runtimes", "noavx", "win-x64"), Path.Combine("runtimes", "win-x64"), Path.Combine("runtimes", "win-x64", "native") }
                .Concat(llamaBuilds.Select(build => Path.Combine("runtimes", "win-x64", "native", build)))
                .Order(),
            folders);

        Assert.Contains("Copyright (c) 2024 sandrohanea", File.ReadAllText(Path.Combine(AppFolder, "Whisper.net.LICENSE.txt")), StringComparison.Ordinal);
        Assert.Contains("Permission is hereby granted", File.ReadAllText(Path.Combine(AppFolder, "Whisper.net.LICENSE.txt")), StringComparison.Ordinal);
        Assert.Equal(
            File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal.EngineHost", "whisper.cpp.LICENSE.txt")),
            File.ReadAllText(Path.Combine(AppFolder, "whisper.cpp.LICENSE.txt")));
        Assert.Contains("Permission is hereby granted", File.ReadAllText(Path.Combine(AppFolder, "whisper.cpp.LICENSE.txt")), StringComparison.Ordinal);
        Assert.Contains("vcomp140.dll", File.ReadAllText(Path.Combine(AppFolder, "msvc-runtime.NOTICE.txt")), StringComparison.Ordinal);
        foreach (var notice in new[] { "LLamaSharp.LICENSE.txt", "llama.cpp.LICENSE.txt", "CommunityToolkit.LICENSE.txt", "System.Linq.Async.LICENSE.txt" })
        {
            Assert.Equal(
                File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal.EngineHost", notice)),
                File.ReadAllText(Path.Combine(AppFolder, notice)));
            Assert.Contains("Permission is hereby granted", File.ReadAllText(Path.Combine(AppFolder, notice)), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_app_folder_ships_misakisharps_three_front_ends_with_their_notices_and_nothing_r9_excludes()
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
            Assert.Equal(File.ReadAllText(Path.Combine(copied, notice)), File.ReadAllText(Path.Combine(AppFolder, notice)));
            Assert.Contains(says, File.ReadAllText(Path.Combine(AppFolder, notice)), StringComparison.Ordinal);
        }

        Assert.Contains("the Kokoro v1.1 Mandarin front end with its tables (zh_g2p_v2.tsv.gz", File.ReadAllText(Path.Combine(AppFolder, "MisakiSharp.NOTICE.txt")), StringComparison.Ordinal);

        var files = Directory.EnumerateFiles(AppFolder, "*", SearchOption.AllDirectories).ToList();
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
        // The translation model loaded too, through a llama.cpp CPU build in the app folder.
        var llama = Assert.Single(host.Modules.Cast<ProcessModule>(), module => string.Equals(module.ModuleName, "llama.dll", StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith(Path.Combine(AppFolder, "runtimes", "win-x64", "native") + Path.DirectorySeparatorChar, llama.FileName, StringComparison.OrdinalIgnoreCase);
    }
}
