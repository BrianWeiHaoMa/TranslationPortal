using System.Globalization;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// The repository's front page and changelog: a visitor gets the package the release build writes, readies VB-CABLE, an
/// engine and the call app, reads each condition on what stays on the PC and how fast it is, and every link and picture
/// they reach is a public file of the repository (G2, G3, G5, G20, P1, P3, P5, T4, E2).
/// </summary>
public sealed partial class RepositoryReadmeTests
{
    // The root files a visitor of the public repository sees; any other root file is kept off it.
    private static readonly string[] PublicRootFiles =
        ["README.md", "CHANGELOG.md", "LICENSE", "THIRD-PARTY-NOTICES.md", "PRODUCT_SPECIFICATION.md", "TECHNICAL_SPECIFICATION.md"];

    private static readonly string[] PublicRootFolders = ["src", "tests", "docs"];

    private static readonly string Readme = Read("README.md");

    private static readonly string UserText = Read("src/TranslationPortal/Packaging/README.txt");

    [Theory]
    [InlineData("README.md")]
    [InlineData("CHANGELOG.md")]
    public void Every_relative_link_and_picture_names_a_public_file_of_the_repository(string name)
    {
        var text = Read(name);
        var targets = MarkdownLink().Matches(text).Select(match => match.Groups[1].Value)
            .Concat(ReferenceLink().Matches(text).Select(match => match.Groups[1].Value))
            .Concat(ImageSource().Matches(text).Select(match => match.Groups[1].Value))
            .Where(target => !target.StartsWith("https://", StringComparison.Ordinal))
            .ToList();

        Assert.All(targets, target =>
        {
            if (target.StartsWith('#'))
            {
                Assert.Contains(target[1..], Headings(text));
                return;
            }

            // Spelled from the root with no `..`, so the folder it names is the folder it reaches.
            var resolved = Path.GetRelativePath(RepositoryRoot.Path, Path.GetFullPath(Path.Combine(RepositoryRoot.Path, target))).Replace('\\', '/');
            Assert.Equal(resolved, target);
            var first = target.Split('/')[0];
            Assert.True(target.Contains('/') ? PublicRootFolders.Contains(first) : PublicRootFiles.Contains(target), $"{target} is not a public file.");
            Assert.True(File.Exists(Path.Combine(RepositoryRoot.Path, target)), $"{target} is not in the repository.");
        });
    }

    [Fact]
    public void Every_picture_is_described_for_a_reader_who_cannot_see_it_and_loads_fast()
    {
        var pictures = ImageTag().Matches(Readme).ToList();

        Assert.NotEmpty(pictures);
        Assert.All(pictures, picture =>
        {
            var source = ImageSource().Match(picture.Value).Groups[1].Value;
            Assert.True(AltText().Match(picture.Value).Groups[1].Value.Length >= 40, $"{source} has no description.");
            Assert.True(new FileInfo(Path.Combine(RepositoryRoot.Path, source)).Length <= 100_000, $"{source} is over 100 KB.");
        });
    }

    [Fact]
    public void Vb_cable_is_named_where_the_app_names_it_as_a_separate_install_with_administrator_rights_that_every_call_needs()
    {
        var paragraph = Paragraph(Readme, $"[VB-CABLE]({LackWords.VirtualCableAddress})");

        Assert.Contains("administrator rights", paragraph, StringComparison.Ordinal);
        Assert.Contains("separate download", paragraph, StringComparison.Ordinal);
        Assert.Contains("no call hears a translation", paragraph, StringComparison.Ordinal);
    }

    [Fact]
    public void The_two_packages_are_offered_by_the_names_the_release_build_writes_with_the_warnings_windows_shows()
    {
        var project = Read("src/TranslationPortal/TranslationPortal.csproj");
        var readme = Flat(Readme);
        foreach (var ending in new[] { "msi", "zip" })
        {
            Assert.Contains($"TranslationPortal-$(Version)-win-x64.{ending}", project, StringComparison.Ordinal);
            Assert.Contains($"`TranslationPortal-<version>-win-x64.{ending}`", readme, StringComparison.Ordinal);
            Assert.Contains($"TranslationPortal-<version>-win-x64.{ending}", UserText, StringComparison.Ordinal);
        }

        // Unsigned, so SmartScreen and, for the installer, an unverified publisher: the same choices both texts give.
        Assert.Contains("not code-signed", readme, StringComparison.Ordinal);
        Assert.Contains("choose **More info**, then **Run anyway**", readme, StringComparison.Ordinal);
        Assert.Contains("publisher could not be verified, choose **Run**", readme, StringComparison.Ordinal);
        Assert.Contains("choose More info, then Run anyway", Flat(UserText), StringComparison.Ordinal);
        Assert.Contains("could not be verified (choose Run)", Flat(UserText), StringComparison.Ordinal);

        // Both packages share one data folder, which an uninstall keeps unless the person says otherwise.
        Assert.Contains(@"kept in `%LOCALAPPDATA%\TranslationPortal`", readme, StringComparison.Ordinal);
        Assert.Contains("keeping it is the default", readme, StringComparison.Ordinal);
    }

    [Fact]
    public void The_packages_text_says_what_a_stopped_uninstall_leaves_and_how_to_clear_what_an_uninstall_left()
    {
        // Seen on installed packages: an uninstall cancelled at its very end puts no file back, and one after an update from
        // 0.1.0 that was cancelled at its very end takes no file.
        Assert.Contains("the files are put back, unless all of them had already gone", Flat(UserText), StringComparison.Ordinal);
        Assert.Contains(
            @"If an uninstall finishes and TranslationPortal is no longer listed there, but %LOCALAPPDATA%\Programs\TranslationPortal is still there, delete that folder",
            Flat(UserText), StringComparison.Ordinal);
    }

    [Fact]
    public void Speech_stays_on_the_pc_only_with_the_local_models_downloaded_and_goes_to_google_under_the_users_key_with_gemini()
    {
        var claims = Fragment().Split(Flat(Readme + "\n\n" + Read("CHANGELOG.md"))).Where(fragment => StaysClaim().IsMatch(fragment)).ToList();

        Assert.NotEmpty(claims);
        Assert.All(claims, claim => Assert.Contains("downloaded", claim, StringComparison.Ordinal));
        Assert.Contains("go to Google under your own API key", Flat(Readme), StringComparison.Ordinal);
    }

    [Fact]
    public void Each_model_sets_size_and_reference_hardware_the_four_languages_and_four_seconds_only_on_that_hardware_are_said()
    {
        var readme = Flat(Readme);
        foreach (var set in LocalModelPresets.All)
        {
            // As the page says a size: 1024-based, one decimal.
            var gigabytes = set.Manifest.Files.Sum(file => file.Size) / 1073741824.0;
            Assert.Contains($"{gigabytes.ToString("0.0", CultureInfo.InvariantCulture)} GB ({set.Name})", readme, StringComparison.Ordinal);
        }

        var hardware = string.Join(" ", LocalModelPresets.All.Select(set => set.ReferenceHardware));
        Assert.All(new[] { "RTX 4080", "Ryzen 9 9950X3D", "96 GB of memory" }, words =>
        {
            Assert.Contains(words, hardware, StringComparison.Ordinal);
            Assert.Contains(words, readme, StringComparison.Ordinal);
        });
        Assert.DoesNotContain("RTX 4060", readme, StringComparison.Ordinal);
        Assert.Contains("English, Japanese, Mandarin Chinese, Spanish", readme, StringComparison.Ordinal);
        Assert.All(Paragraphs(Readme).Where(paragraph => paragraph.Contains("seconds of its end", StringComparison.Ordinal)), paragraph =>
            Assert.Contains("reference hardware", paragraph, StringComparison.Ordinal));
    }

    [Fact]
    public void The_call_app_takes_the_virtual_microphone_on_voice_activity_and_the_user_listens_on_headphones()
    {
        var readme = Flat(Readme);

        Assert.Contains("choose `CABLE Output (VB-Audio Virtual Cable)` as the microphone", readme, StringComparison.Ordinal);
        Assert.Contains("**voice activity**, not its own push-to-talk", readme, StringComparison.Ordinal);
        Assert.Contains("keep your **headphones** as its output: your microphone must not hear the translations", readme, StringComparison.Ordinal);
    }

    [Fact]
    public void Both_texts_for_the_user_name_the_download_button_by_the_model_set_as_the_page_does()
    {
        Assert.Contains("'Download ' + models.name", Read("src/TranslationPortal/Window/Page/local-models-status.js"), StringComparison.Ordinal);
        Assert.All(new[] { Flat(Readme), Flat(UserText) }, text =>
        {
            Assert.All(LocalModelPresets.All, set => Assert.Contains($"Download {set.Name}", text, StringComparison.Ordinal));
            Assert.DoesNotContain("Download models", text, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Building_from_source_names_the_folders_the_release_packages_need_by_the_projects_own_properties()
    {
        var project = Read("src/TranslationPortal/TranslationPortal.csproj");
        var named = PropertyArgument().Matches(Readme).Select(match => match.Groups[1].Value).Distinct().ToList();

        Assert.Equal(new[] { "VisualCppRuntimeDirectory", "CudaRuntimeDirectory" }, named);
        Assert.All(named, property => Assert.Contains($"<{property} ", project, StringComparison.Ordinal));
        Assert.Contains("```powershell\ngit clone https://github.com/BrianWeiHaoMa/TranslationPortal.git\ncd TranslationPortal\ndotnet build\n", Readme, StringComparison.Ordinal);
    }

    [Fact]
    public void The_changelog_keeps_an_unreleased_section_that_a_release_only_renames_and_dates()
    {
        var headings = SectionHeading().Matches(Read("CHANGELOG.md")).Select(match => match.Groups[1].Value).ToList();

        Assert.Equal("[Unreleased]", headings.FirstOrDefault());
        Assert.All(headings.Skip(1), heading => Assert.Matches(@"^\[\d+\.\d+\.\d+\] - \d{4}-\d{2}-\d{2}$", heading));
    }

    private static string Read(string path) => File.ReadAllText(Path.Combine(RepositoryRoot.Path, path)).ReplaceLineEndings("\n");

    // Wrapped lines joined, a quote's marks included, so a phrase reads the same wherever the text wraps.
    private static string Flat(string text) => Whitespace().Replace(text.Replace("\n> ", "\n", StringComparison.Ordinal), " ");

    private static IEnumerable<string> Paragraphs(string text) => text.Split("\n\n").Select(Flat);

    private static string Paragraph(string text, string words) =>
        Assert.Single(Paragraphs(text), paragraph => paragraph.Contains(words, StringComparison.Ordinal));

    // GitHub's anchors: lowercase, spaces as hyphens, other punctuation dropped.
    private static IEnumerable<string> Headings(string text) =>
        HeadingLine().Matches(text).Select(match => Regex.Replace(match.Groups[1].Value.ToLowerInvariant(), @"[^\w\- ]", "").Replace(' ', '-'));

    [GeneratedRegex(@"\]\(([^)\s]+)\)")]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"(?m)^ {0,3}\[[^\]]+\]:\s*(\S+)")]
    private static partial Regex ReferenceLink();

    [GeneratedRegex(@"<img\b[^>]*>")]
    private static partial Regex ImageTag();

    [GeneratedRegex(@"<img\b[^>]*\bsrc=""([^""]+)""")]
    private static partial Regex ImageSource();

    [GeneratedRegex(@"\balt=""([^""]*)""")]
    private static partial Regex AltText();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    // Sentences and table cells.
    [GeneratedRegex(@"(?<=[.!?:])\s|\|")]
    private static partial Regex Fragment();

    [GeneratedRegex(@"\b(offline|stays? on (this|your) PC|private)\b", RegexOptions.IgnoreCase)]
    private static partial Regex StaysClaim();

    [GeneratedRegex(@"-p:(\w+)=")]
    private static partial Regex PropertyArgument();

    [GeneratedRegex(@"(?m)^#{1,6} (.+)$")]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"(?m)^## (.+)$")]
    private static partial Regex SectionHeading();
}
