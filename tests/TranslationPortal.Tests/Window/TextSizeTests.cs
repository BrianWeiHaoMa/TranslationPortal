using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The text size between Settings and the window: read before the window is made, chosen by the page's intent, sent in
/// the view, compared by an import, and reaching the window only once saved (State: Settings, G31). What the control and
/// the window do with it is read in <c>MainWindow</c>, where only a desktop can run it.
/// </summary>
public sealed class TextSizeTests
{
    [Fact]
    public void The_saved_size_is_known_before_anything_starts_so_the_first_layout_uses_it()
    {
        using var folder = new ScratchFolder();
        Assert.True(SettingsStore.Open(folder.Path).ChooseTextSize(TextSize.Largest).IsSaved);
        using var textSize = new WindowTextSize(SettingsStore.Open(folder.Path));
        var host = new WindowHost(_ => { }, new StandInColourMode(), new StandInFileNaming()) { TextSize = textSize };

        Assert.Equal(1.5, host.TextSizeFactor);
        Assert.Equal(1.0, new WindowHost(_ => { }, new StandInColourMode(), new StandInFileNaming()).TextSizeFactor);
    }

    [Fact]
    public void Program_seeds_the_text_size_before_the_window_handle_lays_the_window_out()
    {
        var program = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Start", "Program.cs"));
        var seeded = program.IndexOf("TextSize = textSize", StringComparison.Ordinal);
        var made = program.IndexOf("new WindowTextSize(settings)", StringComparison.Ordinal);
        var handle = program.IndexOf("_ = window.Handle;", StringComparison.Ordinal);

        Assert.True(made >= 0 && seeded > made && handle > seeded, "The text size must reach the host before the window's handle is made.");
        Assert.True(program.IndexOf("new MainWindow(", StringComparison.Ordinal) > seeded);
    }

    [Theory]
    [InlineData("125", 125, 1.25)]
    [InlineData("150", 150, 1.5)]
    public void A_chosen_size_is_saved_then_sent_and_zooms_the_window(string asked, int percent, double factor)
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.Settle();
        Assert.Equal(100, (int)app.View["textSize"]!);
        var raised = new List<double>();
        app.WindowThread.Run(() => app.Host.TextSizeChanged += raised.Add);

        var answer = app.PageAsks(900, "choose-text-size", new JsonObject { ["textSize"] = asked });
        app.WindowThread.Drain();

        Assert.True((bool)answer["accepted"]!);
        Assert.Equal(percent, (int)app.View["textSize"]!);
        Assert.Equal([factor], raised);
        Assert.Equal(factor, app.Host.TextSizeFactor);
        Assert.Equal((TextSize)percent, SettingsStore.Open(app.Settings.Folder).Current.TextSize);
    }

    [Fact]
    public void A_size_that_cannot_be_saved_leaves_the_window_and_the_page_at_the_saved_size()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.Settle();
        var raised = new List<double>();
        app.WindowThread.Run(() => app.Host.TextSizeChanged += raised.Add);

        JsonObject answer;
        using (app.DenyCreatingSettingsFiles())
        {
            answer = app.PageAsks(900, "choose-text-size", new JsonObject { ["textSize"] = "150" });
        }

        app.WindowThread.Drain();
        Assert.False((bool)answer["accepted"]!);
        Assert.Empty(raised);
        Assert.Equal(1.0, app.Host.TextSizeFactor);
        Assert.Equal(100, (int)app.View["textSize"]!);
        Assert.Equal(TextSize.Standard, app.Settings.Current.TextSize);
    }

    [Theory]
    [InlineData("110")]
    [InlineData("1.5")]
    [InlineData("150%")]
    [InlineData("")]
    [InlineData(null)]
    public void Only_an_offered_size_is_accepted(string? asked)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var arguments = asked is null ? new JsonObject() : new JsonObject { ["textSize"] = asked };

        var answer = app.PageAsks(900, "choose-text-size", arguments);

        Assert.False((bool)answer["accepted"]!);
        Assert.Equal(TextSize.Standard, app.Settings.Current.TextSize);
        Assert.False((bool)app.PageAsks(901, "choose-text-size", new JsonObject { ["textSize"] = "125", ["extra"] = "1" })["accepted"]!);
    }

    [Fact]
    public void An_import_changes_the_window_size_once_it_replaces_the_saved_document()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.Settle();
        var raised = new List<double>();
        app.WindowThread.Run(() => app.Host.TextSizeChanged += raised.Add);
        using var otherPc = new ScratchFolder();
        using var elsewhere = new ScratchFolder();
        var other = SettingsStore.Open(otherPc.Path);
        Assert.True(other.ChooseTextSize(TextSize.Larger).IsSaved);
        var file = elsewhere.File("sized.tpsettings");
        Assert.True(other.Export(file).IsSaved);

        app.FileNaming.NamedFileToRead = file;
        Assert.True((bool)app.PageAsks(900, SettingsFileIntents.ImportName)["accepted"]!);
        app.WindowThread.Drain();
        Assert.Empty(raised);
        Assert.Equal(100, (int)app.View["textSize"]!);
        Assert.True((bool)app.PageAsks(901, SettingsImportIntents.ConfirmName)["accepted"]!);
        app.WindowThread.Drain();

        Assert.Equal([1.25], raised);
        Assert.Equal(125, (int)app.View["textSize"]!);
    }

    [Fact]
    public void An_import_that_changes_only_the_text_size_says_so_under_Settings()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);

        var rows = SettingsComparison.Differences(defaults, defaults with { TextSize = TextSize.Largest }, _ => "key");
        var row = Assert.Single(rows);
        Assert.Equal(new SettingsDifference(SettingsComparison.SettingsGroup, "Text size", "100%", "150%"), row);
        Assert.Equal("125%", Assert.Single(SettingsComparison.Differences(defaults with { TextSize = TextSize.Largest }, defaults with { TextSize = TextSize.Larger }, _ => "key")).After);
    }
}
