using System.Text.RegularExpressions;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// TranslationPortal's own code is under the plain MIT licence of its author, and every folder carries that licence beside
/// the one text of terms that recipients agree to for Microsoft's and NVIDIA's files, whose licences require such terms;
/// the terms govern those files alone (L1, F4, R9, S12).
/// </summary>
public sealed partial class LicenceAndTermsTests
{
    internal const string LicenceName = "LICENSE.txt";

    internal const string TermsName = "MICROSOFT-AND-NVIDIA-TERMS.txt";

    // The MIT licence word for word as the Open Source Initiative publishes it, with its one copyright line: no condition,
    // exception or holder added.
    private const string MitLicence = """
        MIT License

        Copyright (c) 2026 Brian Wei Hao Ma

        Permission is hereby granted, free of charge, to any person obtaining a copy
        of this software and associated documentation files (the "Software"), to deal
        in the Software without restriction, including without limitation the rights
        to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
        copies of the Software, and to permit persons to whom the Software is
        furnished to do so, subject to the following conditions:

        The above copyright notice and this permission notice shall be included in all
        copies or substantial portions of the Software.

        THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
        IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
        FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
        AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
        LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
        OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
        SOFTWARE.

        """;

    // The index's components whose licences let them be passed on only to recipients who agree to protecting terms: the
    // C++ runtime (Visual Studio 2022's Distributable Code) and NVIDIA's libraries (the CUDA licence's 1.1.2). Of the .NET
    // runtime, only the files its licence line names under the .NET Library License.
    private static readonly string[] GovernedComponents = ["Microsoft Visual C++ Runtime", "NVIDIA CUDA 12 runtime"];

    private const string DotnetRuntime = ".NET runtime";

    private static string RepositoryLicence => Read(Path.Combine(RepositoryRoot.Path, "LICENSE"));

    private static string RepositoryTerms => Read(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Notices", TermsName));

    [Fact]
    public void The_repository_licence_is_the_mit_text_unchanged_under_brian_wei_hao_ma()
    {
        // The raw literal takes this file's line ends, which a checkout with core.autocrlf turns into CRLF.
        Assert.Equal(MitLicence.ReplaceLineEndings("\n"), RepositoryLicence);
    }

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void Each_folder_carries_the_repository_licence_and_the_terms_as_written(string folder)
    {
        Assert.True(File.Exists(Path.Combine(folder, LicenceName)), $"{LicenceName} is not in {folder}.");
        Assert.Equal(RepositoryLicence, Read(Path.Combine(folder, LicenceName)));
        Assert.True(File.Exists(Path.Combine(folder, TermsName)), $"{TermsName} is not in {folder}.");
        Assert.Equal(RepositoryTerms, Read(Path.Combine(folder, TermsName)));
    }

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void The_terms_name_every_file_whose_licence_requires_them_and_no_file_of_translationportal_or_of_anyone_else(string folder)
    {
        var terms = Read(Path.Combine(folder, TermsName));
        Assert.Empty(TermsProblems(folder, terms));
    }

    [Fact]
    public void Terms_missing_a_governed_file_or_claiming_another_fail_the_accounting()
    {
        var folder = EngineHostDeploymentTests.AppFolder;
        var terms = RepositoryTerms;

        // A build finds the C++ runtime and NVIDIA's files only where they are on the building PC.
        if (File.Exists(Path.Combine(folder, "runtimes", "win-x64", "vcomp140.dll")))
        {
            Assert.Contains("vcomp140.dll is governed by the index and not named by the terms.", TermsProblems(folder, terms.Replace(" and vcomp140.dll", "", StringComparison.Ordinal)));
        }

        if (File.Exists(Path.Combine(folder, "runtimes", "cuda12", "win-x64", "cublasLt64_12.dll")))
        {
            Assert.Contains("cublasLt64_12.dll is governed by the index and not named by the terms.", TermsProblems(folder, terms.Replace(@" and runtimes\cuda12\win-x64\cublasLt64_12.dll", "", StringComparison.Ordinal)));
        }

        Assert.Contains("The terms name TranslationPortal.dll, which they must not govern.", TermsProblems(folder, terms.Replace("coreclr.dll", "TranslationPortal.dll", StringComparison.Ordinal)));
        Assert.Contains("The terms name onnxruntime.dll, which they must not govern.", TermsProblems(folder, terms.Replace("coreclr.dll", "onnxruntime.dll", StringComparison.Ordinal)));
        Assert.Contains("The terms do not say that they add nothing to TranslationPortal's MIT licence.", TermsProblems(folder, terms.Replace("These terms add nothing to that licence", "These terms add to that licence", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_terms_carry_each_protection_the_owners_licences_ask_recipients_to_agree_to()
    {
        var terms = RepositoryTerms.Replace("\n   ", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);

        // Visual Studio 2022's Distributable Code and the .NET Library License: terms protecting the files at least as much
        // as their own scope of licence. The CUDA licence: the files accessed only by the application, and its limitations.
        string[] protections =
        [
            "By installing, extracting, starting or passing on TranslationPortal with these files",
            "you agree to these terms for them",
            "The files are licensed, not sold.",
            "only TranslationPortal may load or call them",
            "You may not modify the files; reverse engineer, decompile or disassemble them",
            "work around any technical limit in them",
            "bypass, disable or circumvent any encryption, security, digital rights management or authentication mechanism",
            "remove, hide or change any notice of their owners",
            "use them in any way that is against the law",
            "You may not share, publish, rent, lease, lend, sell, sublicense or otherwise distribute the files",
            "you may pass on Microsoft's files unmodified, as part of TranslationPortal, together with these terms, and only to people who agree to these terms for them",
            "you indemnify, defend and hold harmless Microsoft",
            "to pass them on, even as part of TranslationPortal, you need your own licence from NVIDIA",
            "disclosed or distributed in source code form, licensed for making derivative works, or redistributable at no charge",
            "You may not use any owner's trademarks",
            "export law",
            "The files are provided \"as is\".",
            "These terms also protect each owner's files for that owner, who may enforce them.",
        ];
        Assert.All(protections, protection => Assert.Contains(protection, terms, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void The_index_points_each_governed_component_at_the_terms_and_names_translationportals_own_licence(string folder)
    {
        var index = ThirdPartyNoticesIndex.Read(folder);
        foreach (var component in index.Components.Where(component => GovernedComponents.Contains(component.Name) || component.Name == DotnetRuntime))
        {
            Assert.True(component.Texts.Contains(TermsName), $"{component.Name} does not cite {TermsName}.");
        }

        var opening = Read(Path.Combine(folder, ThirdPartyNoticesIndex.FileName)).Split("\nComponent: ")[0];
        Assert.Contains($"TranslationPortal's own code is under the MIT licence in {LicenceName}.", opening, StringComparison.Ordinal);
        Assert.Contains(TermsName, opening, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(EngineHostDeploymentTests.ShippedFolders), MemberType = typeof(EngineHostDeploymentTests))]
    public void The_cpp_runtimes_notice_names_every_folder_holding_a_copy(string folder)
    {
        var runtime = ThirdPartyNoticesIndex.Read(folder).Components.SingleOrDefault(component => component.Name == GovernedComponents[0]);
        if (runtime is null)
        {
            Assert.False(File.Exists(Path.Combine(folder, "vcruntime140.dll")), "The folder holds the C++ runtime and the index does not name it.");
            return;
        }

        var notice = Read(Path.Combine(folder, "msvc-runtime.NOTICE.txt"));
        var folders = ThirdPartyNoticesIndex.FilesCoveredBy(runtime, folder).Select(file => Path.GetDirectoryName(file.Replace('/', '\\'))!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.True(folders.Remove(""), "No copy of the C++ runtime is in the folder itself.");
        Assert.Contains("The first four sit in this folder", notice, StringComparison.Ordinal);
        Assert.Equal(folders.Order(StringComparer.OrdinalIgnoreCase), RuntimesFolderLine().Matches(notice).Select(match => match.Value.TrimEnd()).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Contains(TermsName, notice, StringComparison.Ordinal);
    }

    [Fact]
    public void A_visitor_reaches_the_licence_the_notices_the_terms_and_every_folder_of_third_party_files_from_the_repository_root()
    {
        var root = RepositoryRoot.Path;
        var pointer = Read(Path.Combine(root, "THIRD-PARTY-NOTICES.md"));
        var linked = MarkdownLink().Matches(pointer).Select(match => match.Groups[1].Value).ToList();

        Assert.All(linked, target => Assert.True(File.Exists(Path.Combine(root, target)) || Directory.Exists(Path.Combine(root, target)), $"{target} is not in the repository."));
        Assert.Contains("LICENSE", linked);
        Assert.Contains($"src/TranslationPortal/Notices/{TermsName}", linked);
        Assert.Contains("src/TranslationPortal/Notices/", linked);

        // Every licence or notices text this repository keeps, for what it ships or what its checks use, is in a folder the
        // file links to; the components themselves are listed only by the index.
        var kept = new[] { "src", "tests" }
            .SelectMany(top => Directory.EnumerateFiles(Path.Combine(root, top), "*.txt", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(file => !file.Split('/').Any(part => part is "bin" or "obj") && ThirdPartyNoticesIndex.IsNoticeFile(file) && !file.Contains("/notices-index", StringComparison.Ordinal))
            .ToList();
        Assert.NotEmpty(kept);
        Assert.All(kept, file => Assert.True(linked.Contains(file[..(file.LastIndexOf('/') + 1)]), $"{file} is in a folder THIRD-PARTY-NOTICES.md does not link to."));
        Assert.DoesNotContain("Component: ", pointer, StringComparison.Ordinal);
    }

    // Every way the terms and the folder disagree: a file the index governs that the terms do not name, a file the terms
    // name that the folder holds and they must not govern, and a missing statement that they add nothing to the MIT grant.
    private static List<string> TermsProblems(string folder, string terms)
    {
        var index = ThirdPartyNoticesIndex.Read(folder);
        var governed = index.Components.Where(component => GovernedComponents.Contains(component.Name))
            .SelectMany(component => ThirdPartyNoticesIndex.FilesCoveredBy(component, folder)).ToList();
        if (index.Components.SingleOrDefault(component => component.Name == DotnetRuntime) is { } dotnet)
        {
            // "MIT, except coreclr.dll and Microsoft.DiaSymReader.Native.amd64.dll, which are under the .NET Library License".
            var libraryLicensed = NamedFile().Matches(dotnet.Licence).Select(match => match.Value).ToList();
            Assert.NotEmpty(libraryLicensed);
            governed.AddRange(ThirdPartyNoticesIndex.FilesCoveredBy(dotnet, folder).Where(file => libraryLicensed.Contains(file)));
            Assert.Equal(libraryLicensed.Count, governed.Count(file => libraryLicensed.Contains(file)));
        }

        var named = NamedFile().Matches(terms).Select(match => match.Value).ToList();
        var namedNames = named.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> problems = [];
        problems.AddRange(governed.Where(file => !namedNames.Contains(Path.GetFileName(file))).Select(file => $"{Path.GetFileName(file)} is governed by the index and not named by the terms."));

        // A name the terms give is either a governed file or one this folder does not hold, such as the runtimes' own files
        // in a build that is not self-contained; a path they give is where the folder holds that file whenever it holds it.
        var files = ThirdPartyNoticesIndex.FilesOf(folder);
        foreach (var name in named.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var held = files.Where(file => name.Contains('\\') ? file.Equals(name.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase) : Path.GetFileName(file).Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (held.Any(file => !governed.Contains(file, StringComparer.OrdinalIgnoreCase)) || name.StartsWith("TranslationPortal", StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"The terms name {name}, which they must not govern.");
            }

            if (name.Contains('\\') && held.Count == 0 && governed.Any(file => Path.GetFileName(file).Equals(Path.GetFileName(name), StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add($"The terms name {name}, where the folder holds no such file.");
            }
        }

        if (!terms.Contains($"TranslationPortal's own code is offered under the MIT licence in {LicenceName}. These terms add nothing to that licence", StringComparison.Ordinal)
            || !terms.Contains("they govern only the Microsoft and NVIDIA files named below", StringComparison.Ordinal))
        {
            problems.Add("The terms do not say that they add nothing to TranslationPortal's MIT licence.");
        }

        return problems;
    }

    private static string Read(string path) => File.ReadAllText(path).ReplaceLineEndings("\n");

    [GeneratedRegex(@"[\w\\.-]+\.dll\b")]
    private static partial Regex NamedFile();

    [GeneratedRegex(@"^runtimes\\[\w\\-]+\s*$", RegexOptions.Multiline)]
    private static partial Regex RuntimesFolderLine();

    [GeneratedRegex(@"\]\(([^)#]+)\)")]
    private static partial Regex MarkdownLink();
}
