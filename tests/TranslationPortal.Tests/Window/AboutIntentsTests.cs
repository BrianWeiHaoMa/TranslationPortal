using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The About card's host side: the version it sends, and the three fixed targets it opens outside the app's job (S5),
/// each checked to be there first. A successful open starts Notepad or File Explorer, so no check makes one (R8): the
/// command line and the start are checked apart, as <see cref="BrowserOpeningTests"/> checks the browser's.
/// </summary>
public sealed class AboutIntentsTests : IDisposable
{
    private readonly ScratchFolder scratch = new();

    public void Dispose() => scratch.Dispose();

    [Fact]
    public void Opening_goes_only_through_the_start_outside_the_job_and_never_by_shell_execution()
    {
        var about = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "AboutIntents.cs"));

        Assert.Contains("BrowserOpening.StartOutsideTheJob(launch.Application!, launch.CommandLine!) is null", about, StringComparison.Ordinal);
        Assert.DoesNotContain("UseShellExecute", about, StringComparison.Ordinal);
        Assert.DoesNotContain("Process.Start", about, StringComparison.Ordinal);
    }

    [Fact]
    public void The_two_files_open_in_Notepad_from_the_app_folder_each_path_quoted_whole()
    {
        var app = Directory.CreateDirectory(scratch.File("app folder")).FullName;
        File.WriteAllText(Path.Combine(app, "README.txt"), "");
        File.WriteAllText(Path.Combine(app, "THIRD-PARTY-NOTICES.txt"), "");
        var notepad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe");
        var about = new AboutIntents(app, scratch.File("data"));

        var readme = about.Plan(AboutIntents.HowItWorks)!;
        var notices = about.Plan(AboutIntents.ThirdPartyNotices)!;

        Assert.Equal((notepad, $"\"{notepad}\" \"{Path.Combine(app, "README.txt")}\"", null), (readme.Application, readme.CommandLine, readme.Refusal));
        Assert.Equal($"\"{notepad}\" \"{Path.Combine(app, "THIRD-PARTY-NOTICES.txt")}\"", notices.CommandLine);
    }

    [Fact]
    public void An_absent_data_folder_is_made_and_opened_in_File_Explorer()
    {
        var data = scratch.File(Path.Combine("Local", "TranslationPortal")) + Path.DirectorySeparatorChar;
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

        var launch = new AboutIntents(scratch.File("app"), data).Plan(AboutIntents.DataFolder)!;

        var folder = Path.TrimEndingDirectorySeparator(data);
        Assert.True(Directory.Exists(folder));
        // No separator before the closing quote, which would escape it.
        Assert.Equal((explorer, $"\"{explorer}\" \"{folder}\"", null), (launch.Application, launch.CommandLine, launch.Refusal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData(@"..\README.txt")]
    [InlineData("README.txt")]
    public void A_target_that_is_not_one_of_the_three_opens_nothing(string? target)
    {
        Assert.Null(new AboutIntents(scratch.Path, scratch.Path).Plan(target));

        using var app = new AppRig();
        app.PageLoaded();
        var answer = app.PageAsks(900, AboutIntents.OpenName, target is null ? null : new JsonObject { ["target"] = target });

        Assert.False((bool)answer["accepted"]!);
        Assert.Equal("TranslationPortal does not open that.", (string?)answer["reason"]);
    }

    [Theory]
    [InlineData(AboutIntents.HowItWorks, "README.txt is not in the app folder.")]
    [InlineData(AboutIntents.ThirdPartyNotices, "THIRD-PARTY-NOTICES.txt is not in the app folder.")]
    [InlineData(AboutIntents.DataFolder, "The data folder could not be made: ")]
    public void A_target_not_there_is_refused_with_words_for_the_card(string target, string words)
    {
        using var app = new AppRig();
        // Planned first, so a build that skipped the check fails here before anything could start.
        Assert.StartsWith(words, new AboutIntents(app.AboutAppFolder, app.AboutDataFolder).Plan(target)!.Refusal, StringComparison.Ordinal);
        app.PageLoaded();

        var answer = app.PageAsks(900, AboutIntents.OpenName, new JsonObject { ["target"] = target });

        Assert.False((bool)answer["accepted"]!);
        Assert.StartsWith(words, (string?)answer["reason"], StringComparison.Ordinal);
        Assert.True(File.Exists(app.AboutDataFolder));
    }

    [Fact]
    public void Each_view_carries_the_version_the_project_stamps()
    {
        var project = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "TranslationPortal.csproj"));
        var stamped = Regex.Match(project, "<Version>([^<]+)</Version>").Groups[1].Value;
        using var app = new AppRig();

        app.PageLoaded();

        var view = app.Sent.Select(text => JsonNode.Parse(text)!.AsObject()).Last(message => (string?)message["type"] == WindowMessages.ViewType);
        Assert.Equal(stamped, (string?)view["version"]);
        Assert.Matches(@"^\d+\.\d+\.\d+$", stamped);
    }
}
