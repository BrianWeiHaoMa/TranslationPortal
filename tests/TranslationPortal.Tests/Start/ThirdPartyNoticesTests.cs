using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using TranslationPortal.EngineHost;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// The app folder, as built or as published, carries beside every third-party component its licence and notices, and one
/// index naming each component and each model the app downloads (F4, R9, S12).
/// </summary>
public sealed class ThirdPartyNoticesTests
{
    private static string PackageRoot =>
        Environment.GetEnvironmentVariable("NUGET_PACKAGES")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void Every_file_not_compiled_from_this_repository_belongs_to_a_component_the_index_names_with_its_licence_beside_it(string folder)
    {
        var index = ThirdPartyNoticesIndex.Read(folder);

        Assert.Empty(index.Account(folder));
        // What is built from third-party code or data into this repository's own files is named too: MisakiSharp's
        // Japanese tagger and jieba's segmentation are in the app for transcript readings as well as in the host.
        Assert.Contains(index.Components, component => component.Name == "MisakiSharp" && component.Files.SequenceEqual(["TranslationPortal.dll", "TranslationPortal.EngineHost.dll"]));
        Assert.Contains(index.Components, component => component.Name == "jieba" && component.Files.SequenceEqual(["TranslationPortal.dll", "TranslationPortal.EngineHost.dll"]));
        Assert.Contains(index.Components, component => component.Name == ".NET application host" && component.Files.Contains("TranslationPortal.exe"));
        Assert.Contains(index.Components, component => component.Files.Contains("SpeechDetector/silero_vad.onnx"));
    }

    [Fact]
    public void A_third_party_file_the_index_does_not_cover_or_a_cited_text_missing_fails_the_accounting()
    {
        // Beside the build output, on its volume, since a hard link cannot cross volumes.
        using var scratch = new ScratchFolder(Path.GetDirectoryName(EngineHostDeploymentTests.AppFolder)!);
        foreach (var file in ThirdPartyNoticesIndex.FilesOf(EngineHostDeploymentTests.AppFolder))
        {
            var copy = Path.Combine(scratch.Path, file);
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            // A hard link copies the 1.9 GB folder at once; nothing here writes to the copy's files.
            Assert.True(CreateHardLink(copy, Path.Combine(EngineHostDeploymentTests.AppFolder, file), IntPtr.Zero), $"{file} was not linked: {Marshal.GetLastWin32Error()}");
        }

        var index = ThirdPartyNoticesIndex.Read(scratch.Path);
        Assert.Empty(index.Account(scratch.Path));

        File.Copy(Path.Combine(EngineHostDeploymentTests.AppFolder, "NAudio.Core.dll"), scratch.File("Interop.Audio.dll"));
        Assert.Contains("Interop.Audio.dll belongs to no component the index names.", index.Account(scratch.Path));
        File.Delete(scratch.File("Interop.Audio.dll"));

        File.WriteAllText(scratch.File("Extra.LICENSE.txt"), "MIT License");
        Assert.Contains("Extra.LICENSE.txt holds a licence or notices that no component cites.", index.Account(scratch.Path));
        File.Delete(scratch.File("Extra.LICENSE.txt"));

        // The index's link is replaced, never written through, so the build output keeps its own.
        var indexText = File.ReadAllText(scratch.File(ThirdPartyNoticesIndex.FileName));
        File.Delete(scratch.File(ThirdPartyNoticesIndex.FileName));
        File.WriteAllText(scratch.File(ThirdPartyNoticesIndex.FileName), indexText.Replace("Text: NAudio.LICENSE.txt", "Text: ../NAudio.LICENSE.txt", StringComparison.Ordinal));
        Assert.Contains("NAudio cites ../NAudio.LICENSE.txt, which is outside the folder.", ThirdPartyNoticesIndex.Read(scratch.Path).Account(scratch.Path));

        File.Delete(scratch.File("NAudio.LICENSE.txt"));
        Assert.Contains("NAudio cites NAudio.LICENSE.txt, which is not in the folder with text.", index.Account(scratch.Path));
    }

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void The_runtimes_licences_are_in_a_folder_exactly_when_the_runtimes_files_are(string folder)
    {
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "TranslationPortal.runtimeconfig.json")));
        var selfContained = config.RootElement.GetProperty("runtimeOptions").TryGetProperty("includedFrameworks", out _);
        Assert.Equal(selfContained, File.Exists(Path.Combine(folder, "coreclr.dll")));

        foreach (var text in new[] { "dotnet-runtime.LICENSE.txt", "dotnet-runtime.THIRD-PARTY-NOTICES.txt", "windowsdesktop-runtime.LICENSE.txt" })
        {
            Assert.True(selfContained == File.Exists(Path.Combine(folder, text)), $"{text} is {(selfContained ? "not " : "")}in a folder that is {(selfContained ? "" : "not ")}self-contained.");
        }

        var index = ThirdPartyNoticesIndex.Read(folder);
        Assert.Equal(selfContained, index.Components.Any(component => component.Name == ".NET runtime"));
        Assert.Equal(selfContained, index.Components.Any(component => component.Name == "Windows Desktop runtime"));
    }

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void Each_licence_is_the_text_its_package_ships_or_the_one_at_the_commit_its_package_records(string folder)
    {
        (string Shipped, string InPackage)[] fromPackages =
        [
            ("Microsoft.Web.WebView2.LICENSE.txt", Path.Combine("microsoft.web.webview2", "1.0.4314.35", "LICENSE.txt")),
            ("Microsoft.Web.WebView2.NOTICE.txt", Path.Combine("microsoft.web.webview2", "1.0.4314.35", "NOTICE.txt")),
            ("dotnet.THIRD-PARTY-NOTICES.txt", Path.Combine("system.numerics.tensors", "10.0.13", "THIRD-PARTY-NOTICES.TXT")),
            ("CommunityToolkit.ThirdPartyNotices.txt", Path.Combine("communitytoolkit.highperformance", "8.4.2", "ThirdPartyNotices.txt")),
            ("DotNetG2P.Spanish.LICENSE.txt", Path.Combine("dotnetg2p.spanish", "1.10.0", "LICENSE")),
            ("DotNetG2P.Spanish.NOTICE.txt", Path.Combine("dotnetg2p.spanish", "1.10.0", "NOTICE")),
            .. File.Exists(Path.Combine(folder, "coreclr.dll"))
                ?
                [
                    // The runtime packs of the version the SDK resolved for this folder, as its deps.json records.
                    ("dotnet-runtime.LICENSE.txt", Path.Combine("microsoft.netcore.app.runtime.win-x64", RuntimePackVersion(folder, "Microsoft.NETCore.App.Runtime.win-x64"), "LICENSE.TXT")),
                    ("dotnet-runtime.THIRD-PARTY-NOTICES.txt", Path.Combine("microsoft.netcore.app.runtime.win-x64", RuntimePackVersion(folder, "Microsoft.NETCore.App.Runtime.win-x64"), "THIRD-PARTY-NOTICES.TXT")),
                    ("windowsdesktop-runtime.LICENSE.txt", Path.Combine("microsoft.windowsdesktop.app.runtime.win-x64", RuntimePackVersion(folder, "Microsoft.WindowsDesktop.App.Runtime.win-x64"), "LICENSE")),
                ]
                : Array.Empty<(string, string)>(),
        ];
        foreach (var (shipped, inPackage) in fromPackages)
        {
            Assert.Equal(File.ReadAllBytes(Path.Combine(PackageRoot, inPackage)), File.ReadAllBytes(Path.Combine(folder, shipped)));
        }

        // A package that ships no licence: the text at the commit its package records, with that address at its head.
        (string Shipped, string Kept, string Address)[] kept =
        [
            ("NAudio.LICENSE.txt", Path.Combine("src", "TranslationPortal", "Notices", "NAudio.LICENSE.txt"), "https://github.com/naudio/NAudio/blob/4f8889e2bd34c3978a25652c6c172fa1502ccba3/LICENSE"),
            ("dotnet.LICENSE.txt", Path.Combine("src", "TranslationPortal", "Notices", "dotnet.LICENSE.txt"), "https://github.com/dotnet/dotnet/blob/4099f83977f4d29604a9aeb971fb0a7bc1d5f699/src/runtime/LICENSE.TXT"),
            ("Microsoft.Extensions.AI.LICENSE.txt", Path.Combine("src", "TranslationPortal.EngineHost", "Microsoft.Extensions.AI.LICENSE.txt"), "https://github.com/dotnet/extensions/blob/25f07afa51034e37b334210642d7dc5f191c142d/LICENSE"),
        ];
        foreach (var (shipped, keptAt, address) in kept)
        {
            var text = File.ReadAllText(Path.Combine(folder, shipped));
            Assert.Equal(File.ReadAllText(Path.Combine(RepositoryRoot.Path, keptAt)), text);
            Assert.Contains(address, text.ReplaceLineEndings("\n").Split("\n\n")[0], StringComparison.Ordinal);
            Assert.Contains("Permission is hereby granted, free of charge", text, StringComparison.Ordinal);
        }

        // The packages' own records agree: NAudio's and .NET's packages carry no licence file and name those commits.
        Assert.False(File.Exists(Path.Combine(PackageRoot, "naudio.core", "3.3.0", "LICENSE")));
        Assert.Contains("commit=\"4f8889e2bd34c3978a25652c6c172fa1502ccba3\"", File.ReadAllText(Path.Combine(PackageRoot, "naudio.core", "3.3.0", "naudio.core.nuspec")), StringComparison.Ordinal);
        Assert.Contains("commit=\"4099f83977f4d29604a9aeb971fb0a7bc1d5f699\"", File.ReadAllText(Path.Combine(PackageRoot, "system.numerics.tensors", "10.0.13", "system.numerics.tensors.nuspec")), StringComparison.Ordinal);
    }

    [Fact]
    public void The_index_names_exactly_the_files_the_local_engine_downloads_for_either_model_set_once_each_with_its_licence()
    {
        var index = ThirdPartyNoticesIndex.Read(EngineHostDeploymentTests.AppFolder);

        // A file both sets share is one download from one address, noticed once.
        Assert.Equal(
            LocalModelPresets.All.SelectMany(set => set.Manifest.Files).Select(file => file.Address.AbsoluteUri).Distinct().Order(StringComparer.Ordinal),
            index.Models.SelectMany(model => model.Addresses).Order(StringComparer.Ordinal));
        Assert.All(index.Models, model => Assert.False(string.IsNullOrWhiteSpace(model.Licence)));
        var hyMt3 = Assert.Single(index.Models, model => model.Addresses.Contains(LocalModelPresets.Standard.Manifest.TranslationModel!.Address.AbsoluteUri));
        Assert.Equal(("Tencent Hy-MT3-1.8B, Q4_K_M", "Apache-2.0"), (hyMt3.Name, hyMt3.Licence));
    }

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void Only_the_four_voices_trained_on_koniwas_tnc_readings_credit_it_under_cc_by_3_0(string folder)
    {
        string[] trainedOnTnc = ["jf_gongitsune", "jf_nezumi", "jf_tebukuro", "jm_kumo"];
        var index = ThirdPartyNoticesIndex.Read(folder);

        var credited = Assert.Single(index.Models, model => model.Credit?.Contains("Koniwa", StringComparison.Ordinal) == true);
        Assert.Equal(
            LocalModelPresets.All.SelectMany(set => set.Manifest.Files).Select(file => file.Address.AbsoluteUri).Distinct()
                .Where(address => trainedOnTnc.Any(voice => address.EndsWith($"/voices/{voice}.bin", StringComparison.Ordinal)))
                .Order(StringComparer.Ordinal),
            credited.Addresses.Order(StringComparer.Ordinal));
        Assert.Equal(trainedOnTnc.Length, credited.Addresses.Count);
        Assert.Contains("tnc", credited.Credit, StringComparison.Ordinal);
        Assert.Contains("https://github.com/koniwa/koniwa", credited.Credit, StringComparison.Ordinal);
        Assert.Contains("CC BY 3.0", credited.Credit, StringComparison.Ordinal);
        Assert.DoesNotContain(index.Models, model => model != credited && $"{model.Name} {model.Licence} {model.Credit}".Contains("Koniwa", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void Nvidias_three_libraries_are_noticed_in_the_one_folder_that_holds_them(string folder)
    {
        var nvidia = ThirdPartyNoticesIndex.Read(folder).Components.SingleOrDefault(component => component.Name == "NVIDIA CUDA 12 runtime");

        // A build without NVIDIA's files ships and notices none of them.
        Assert.Equal(File.Exists(Path.Combine(folder, "runtimes", "cuda12", "win-x64", "cudart64_12.dll")), nvidia is not null);
        if (nvidia is not null)
        {
            Assert.Equal(
                HostBuilds.CudaRuntimeLibraries.Select(library => $"runtimes/cuda12/win-x64/{library}").Order(StringComparer.Ordinal),
                nvidia.Files.Order(StringComparer.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void Each_package_version_the_index_gives_is_the_one_pinned_and_the_one_in_the_folder(string folder)
    {
        var pins = XDocument.Load(Path.Combine(RepositoryRoot.Path, "Directory.Packages.props")).Descendants("PackageVersion")
            .ToDictionary(pin => (string)pin.Attribute("Include")!, pin => ((string)pin.Attribute("Version")!).Trim('[', ']'));
        var shipped = new Dictionary<string, string>();
        foreach (var deps in Directory.EnumerateFiles(folder, "*.deps.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(deps));
            foreach (var library in document.RootElement.GetProperty("libraries").EnumerateObject())
            {
                var (name, version) = library.Name.Split('/') is [var n, var v] ? (n.Replace("runtimepack.", "", StringComparison.Ordinal), v) : throw new FormatException(library.Name);
                shipped[name] = version;
            }
        }

        var packages = ThirdPartyNoticesIndex.Read(folder).Components.SelectMany(component => component.Packages).ToList();
        Assert.NotEmpty(packages);
        foreach (var (name, version) in packages)
        {
            Assert.True(pins.ContainsKey(name) || shipped.ContainsKey(name), $"Nothing says which version of {name} the folder holds.");
            if (pins.TryGetValue(name, out var pinned))
            {
                Assert.True(pinned == version, $"The index gives {name} {version}; Directory.Packages.props pins {pinned}.");
            }

            if (shipped.TryGetValue(name, out var inFolder))
            {
                Assert.True(inFolder == version, $"The index gives {name} {version}; the folder holds {inFolder}.");
            }
        }
    }

    [PublishedFolderFact]
    public void Every_licence_and_notice_in_the_build_output_is_in_the_published_folder()
    {
        var published = PublishedFolderFactAttribute.Folder!;
        foreach (var notice in ThirdPartyNoticesIndex.FilesOf(EngineHostDeploymentTests.AppFolder).Where(ThirdPartyNoticesIndex.IsNoticeFile))
        {
            Assert.True(File.Exists(Path.Combine(published, notice)), $"{notice} is in the build output and not in the published folder.");
            if (notice == ThirdPartyNoticesIndex.FileName)
            {
                // The index differs by what each folder holds: a published one adds the runtimes.
                continue;
            }

            Assert.Equal(File.ReadAllBytes(Path.Combine(EngineHostDeploymentTests.AppFolder, notice)), File.ReadAllBytes(Path.Combine(published, notice)));
        }
    }

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void The_application_host_version_the_index_gives_is_a_resolved_one_and_in_a_self_contained_folder_the_runtimes(string folder)
    {
        // The build writes the version of the host pack it resolved; a self-contained folder's host comes with its runtime.
        var index = File.ReadAllText(Path.Combine(folder, ThirdPartyNoticesIndex.FileName)).ReplaceLineEndings("\n");
        var version = Regex.Match(index, @"\nComponent: \.NET application host\n[^\n]*\nVersion: \.NET (\d+\.\d+\.\d+)\n");
        Assert.True(version.Success, "The index gives no resolved version of .NET's application host.");
        if (File.Exists(Path.Combine(folder, "coreclr.dll")))
        {
            Assert.Equal(RuntimePackVersion(folder, "Microsoft.NETCore.App.Runtime.win-x64"), version.Groups[1].Value);
        }
    }

    private static string RuntimePackVersion(string folder, string pack)
    {
        using var deps = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "TranslationPortal.deps.json")));
        return deps.RootElement.GetProperty("libraries").EnumerateObject()
            .Select(library => library.Name.Split('/'))
            .Single(name => name[0] == $"runtimepack.{pack}")[1];
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);
}
