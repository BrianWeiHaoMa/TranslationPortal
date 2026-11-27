using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// The archive a publish makes is the product as it reaches a PC (T4, Foundations Runtime and Packaging): extracted, it is
/// the published folder less this repository's own debugging symbols, self-contained, with a text telling its user how to
/// start, set up and remove TranslationPortal that asks them to install VB-CABLE and nothing else (G2, P1).
/// </summary>
public sealed partial class PublishedArchiveTests
{
    /// <summary>Names a folder the archive was extracted to, for these checks and the published folder's checks to read.</summary>
    internal const string ExtractedArchiveVariable = "TRANSLATIONPORTAL_EXTRACTED_ARCHIVE";

    private const string UserTextName = "README.txt";

    // Built from this repository with the building PC's folders in them; every other file of the folder is archived.
    private static readonly string[] OwnDebuggingSymbols = ["TranslationPortal.pdb", "TranslationPortal.EngineHost.pdb"];

    private static readonly string UserText =
        File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Packaging", UserTextName)).ReplaceLineEndings("\n");

    [Fact]
    public void The_text_for_the_user_is_in_the_app_folder_as_written()
    {
        Assert.Equal(UserText, File.ReadAllText(Path.Combine(EngineHostDeploymentTests.AppFolder, UserTextName)).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void The_text_names_vb_cable_and_where_to_get_it_as_the_one_thing_to_install_and_asks_for_nothing_else()
    {
        var install = Section("Install first");

        Assert.Contains("VB-CABLE", install, StringComparison.Ordinal);
        Assert.Single(Address().Matches(install));
        Assert.Contains("https://vb-audio.com/Cable/", install, StringComparison.Ordinal);
        Assert.Contains("Nothing else needs to be installed", install, StringComparison.Ordinal);
        foreach (var asked in new[] { ".NET", "Visual C++", "redistributable", "runtime", "Run as administrator", "WebView2" })
        {
            Assert.DoesNotContain(asked, UserText, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void The_text_says_how_to_start_point_a_call_app_at_the_virtual_microphone_and_find_the_notices()
    {
        Assert.Contains("TranslationPortal.exe", Section("Start"), StringComparison.Ordinal);
        Assert.Contains("the virtual microphone Session names, \"CABLE Output (VB-Audio Virtual Cable)\" as VB-CABLE installs it,", Section("Point your call app at TranslationPortal"), StringComparison.Ordinal);
        Assert.Contains(ThirdPartyNoticesIndex.FileName, Section("Third-party notices"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_says_how_to_remove_the_folder_the_app_writes_and_both_crash_report_exclusions_it_adds()
    {
        var remove = Section("Remove TranslationPortal");

        Assert.Contains(@"%LOCALAPPDATA%\TranslationPortal", remove, StringComparison.Ordinal);
        // The exclusions the app adds for the current user (S13), by the file names it gives Windows Error Reporting.
        Assert.Contains(
            @$"Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications' -Name 'TranslationPortal.exe','{EngineHostWire.HostFileName}'",
            remove, StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_speaks_only_of_what_is_built_and_quotes_no_specification_label_or_terms_of_its_own()
    {
        Assert.DoesNotContain("incoming", UserText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Listening", UserText, StringComparison.Ordinal);
        Assert.DoesNotContain("MIT", UserText, StringComparison.Ordinal);
        Assert.DoesNotContain("terms", UserText, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(SpecificationLabel().Matches(UserText));
    }

    [PublishedFolderFact]
    public void Each_published_folder_carries_its_runtime_the_text_for_the_user_and_the_notices_index()
    {
        foreach (var folder in new[] { PublishedFolderFactAttribute.Folder!, ExtractedArchiveFactAttribute.Folder }.OfType<string>())
        {
            // Self-contained: the runtimes are named as included and their files are beside the app, so a start on a PC
            // with .NET installed proves nothing a PC without it would not show.
            Assert.Equal(["Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App"], IncludedFrameworks(folder, "TranslationPortal.runtimeconfig.json"));
            Assert.Equal(["Microsoft.NETCore.App"], IncludedFrameworks(folder, "TranslationPortal.EngineHost.runtimeconfig.json"));
            Assert.True(File.Exists(Path.Combine(folder, "coreclr.dll")), $"coreclr.dll is not in {folder}.");
            Assert.Equal(UserText, File.ReadAllText(Path.Combine(folder, UserTextName)).ReplaceLineEndings("\n"));
            Assert.True(File.Exists(Path.Combine(folder, ThirdPartyNoticesIndex.FileName)), $"{ThirdPartyNoticesIndex.FileName} is not in {folder}.");
        }
    }

    [ExtractedArchiveFact]
    public void The_extracted_archive_holds_every_file_of_the_published_folder_at_its_path_with_its_bytes_less_this_repositorys_debugging_symbols()
    {
        var published = PublishedFolderFactAttribute.Folder!;
        var extracted = ExtractedArchiveFactAttribute.Folder!;
        Assert.NotEqual(published, extracted, StringComparer.OrdinalIgnoreCase);
        var publishedFiles = ThirdPartyNoticesIndex.FilesOf(published);
        Assert.Contains("TranslationPortal.pdb", publishedFiles);

        var expected = publishedFiles.Where(file => !OwnDebuggingSymbols.Contains(file, StringComparer.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Equal(expected, ThirdPartyNoticesIndex.FilesOf(extracted).Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(expected, file => Assert.True(SameBytes(Path.Combine(published, file), Path.Combine(extracted, file)), $"{file} differs from the published folder's."));

        // The folder came from the archive this publish made beside its build output: the same entries at the same paths
        // and lengths, written after the publish.
        var archive = Path.GetFullPath(Path.Combine(published, "..", "..", "..", "TranslationPortal.zip"));
        Assert.True(File.Exists(archive), $"No archive at {archive}.");
        Assert.True(File.GetLastWriteTimeUtc(archive) >= File.GetLastWriteTimeUtc(Path.Combine(published, "TranslationPortal.dll")), $"{archive} is older than the publish.");
        using var zip = ZipFile.OpenRead(archive);
        Assert.Equal(expected, zip.Entries.Select(entry => entry.FullName).Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(zip.Entries, entry => Assert.Equal(new FileInfo(Path.Combine(extracted, entry.FullName)).Length, entry.Length));
    }

    private static string[] IncludedFrameworks(string folder, string runtimeConfig)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, runtimeConfig)));
        var options = document.RootElement.GetProperty("runtimeOptions");
        Assert.False(options.TryGetProperty("frameworks", out _), $"{runtimeConfig} in {folder} asks for an installed runtime.");
        return [.. options.GetProperty("includedFrameworks").EnumerateArray().Select(framework => framework.GetProperty("name").GetString()!).Order(StringComparer.Ordinal)];
    }

    private static bool SameBytes(string first, string second)
    {
        if (new FileInfo(first).Length != new FileInfo(second).Length)
        {
            return false;
        }

        using var a = File.OpenRead(first);
        using var b = File.OpenRead(second);
        return SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b));
    }

    // The text under one heading of the text for the user, up to the next.
    private static string Section(string heading)
    {
        var start = UserText.IndexOf($"\n{heading}\n{new string('-', heading.Length)}\n", StringComparison.Ordinal);
        Assert.True(start >= 0, $"The text for the user has no section \"{heading}\".");
        var next = Heading().Match(UserText, start + heading.Length + 2);
        return UserText[start..(next.Success ? next.Index : UserText.Length)];
    }

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex Address();

    [GeneratedRegex(@"\n[^\n]+\n-+\n")]
    private static partial Regex Heading();

    // The labels the specifications cite each other by; a user knows none of them.
    [GeneratedRegex(@"\b(E[1-6]|F[1-4]|[GNLSRPT]\d+)\b")]
    private static partial Regex SpecificationLabel();
}
