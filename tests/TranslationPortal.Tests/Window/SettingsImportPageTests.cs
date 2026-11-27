using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The General view's Import control in the shipped page (G31): it asks the host to import, sending no path; shows what
/// the file would replace, or that nothing differs, or why the file was refused; and posts the user's confirmation or
/// cancel, showing what came of it. Through the composed app and headless Edge.
/// </summary>
public sealed partial class SettingsImportPageTests : IDisposable
{
    private const string General = "nav-general";
    private const string Button = "import-settings";
    private const string Pending = "import-pending";
    private const string Feedback = "import-feedback";
    private readonly ScratchFolder elsewhere = new();
    private readonly ScratchFolder otherPc = new();

    public void Dispose()
    {
        elsewhere.Dispose();
        otherPc.Dispose();
    }

    [Fact]
    public void A_file_that_differs_is_shown_compared_and_a_confirmation_replaces_everything()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Only here", Language.English, Language.Japanese, "").IsSaved);
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(settings =>
        {
            Assert.True(settings.CreateProfile("Apex", Language.Japanese, Language.English, "").IsSaved);
            Assert.True(settings.ChooseTheme(ThemeChoice.Light).IsSaved);
        });

        var (steps, shown) = Ask(app, [Click(General), Click(Button)], SettingsFileIntents.ImportName, accepted: true);

        Assert.False(shown.IsHidden(Pending));
        Assert.Contains("moved.tpsettings", shown.TextOf("import-pending-title"), StringComparison.Ordinal);
        var differences = shown.TextOf("import-differences");
        Assert.Contains("Profile “Only here” is deleted (", differences, StringComparison.Ordinal);
        Assert.Contains("Profile “Apex” is added", differences, StringComparison.Ordinal);
        Assert.Contains("Theme: Match Windows → Light", differences, StringComparison.Ordinal);
        Assert.True(shown.IsHidden("import-same"));
        Assert.True(shown.IsDisabled(Button));
        Assert.Equal(["Only here"], app.Settings.Current.Profiles.Select(profile => profile.Name));

        var (_, confirmed) = Ask(app, [.. steps, Click("confirm-import")], SettingsImportIntents.ConfirmName, accepted: true);

        Assert.True(confirmed.IsHidden(Pending));
        Assert.Contains("replaced with moved.tpsettings", confirmed.TextOf(Feedback), StringComparison.Ordinal);
        Assert.False(IsError(confirmed));
        Assert.False(confirmed.IsDisabled(Button));
        Assert.Equal(["Apex"], app.Settings.Current.Profiles.Select(profile => profile.Name));
    }

    [Fact]
    public void A_file_that_does_not_differ_says_so()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(_ => { });

        var (_, shown) = Ask(app, [Click(General), Click(Button)], SettingsFileIntents.ImportName, accepted: true);

        Assert.False(shown.IsHidden(Pending));
        Assert.False(shown.IsHidden("import-same"));
        Assert.Contains("Nothing differs", shown.TextOf("import-same"), StringComparison.Ordinal);
        Assert.True(shown.IsHidden("import-differences"));
    }

    [Fact]
    public void A_refused_file_shows_why_and_no_comparison()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var file = ExportFrom(_ => { });
        var whole = File.ReadAllBytes(file);
        File.WriteAllBytes(file, whole[..(whole.Length / 2)]);
        app.FileNaming.NamedFileToRead = file;

        var (_, shown) = Ask(app, [Click(General), Click(Button)], SettingsFileIntents.ImportName, accepted: false);

        Assert.True(shown.IsHidden(Pending));
        Assert.False(shown.IsHidden(Feedback));
        Assert.Contains("nothing was imported", shown.TextOf(Feedback), StringComparison.Ordinal);
        Assert.True(IsError(shown));
        Assert.False(shown.IsDisabled(Button));
    }

    [Fact]
    public void A_cancel_closes_the_comparison_and_changes_nothing()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetRecentConversationLength(3).IsSaved);
        var before = app.Settings.Current;
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(settings => Assert.True(settings.ChooseTheme(ThemeChoice.Dark).IsSaved));
        var (steps, _) = Ask(app, [Click(General), Click(Button)], SettingsFileIntents.ImportName, accepted: true);

        var (_, cancelled) = Ask(app, [.. steps, Click("cancel-import")], SettingsImportIntents.CancelName, accepted: true);

        Assert.True(cancelled.IsHidden(Pending));
        Assert.Contains("Nothing was imported.", cancelled.TextOf(Feedback), StringComparison.Ordinal);
        Assert.False(cancelled.IsDisabled(Button));
        Assert.Same(before, app.Settings.Current);
    }

    [Fact]
    public void A_profile_editor_left_open_closes_when_an_import_replaces_its_profile()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Game", Language.Japanese, Language.English, "As exported").IsSaved);
        var file = elsewhere.File("backup.tpsettings");
        Assert.True(app.Settings.Export(file).IsSaved);
        var id = app.Settings.Current.Profiles[0].Id;
        Assert.True(app.Settings.EditProfile(id, "Game", Language.Japanese, Language.English, "Changed here").IsSaved);
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = file;
        var (steps, editing) = Ask(
            app, [Click("nav-profiles"), Click("edit-profile-0"), Click(General), Click(Button)], SettingsFileIntents.ImportName, accepted: true);
        Assert.False(editing.IsHidden("profile-editor"));

        var (_, confirmed) = Ask(app, [.. steps, Click("confirm-import")], SettingsImportIntents.ConfirmName, accepted: true);

        // Its fields still held this PC's earlier context: saving them would undo the import.
        Assert.True(confirmed.IsHidden("profile-editor"));
        Assert.Equal("As exported", app.Settings.Current.Profiles[0].Context);
    }

    // The page's steps, the host's handling of the one intent they post last, and the page shown the replies. A first ask
    // starts from everything the host sent so far; a later one continues the steps an earlier ask returned.
    private static (PageStep[] Steps, PageRun Shown) Ask(AppRig app, PageStep[] steps, string name, bool accepted)
    {
        app.Settle();
        PageStep[] prefix = steps[0].Kind == "deliver" ? steps : [.. app.Sent.Select(Deliver), .. steps];
        var asking = Run(prefix);
        var request = JsonNode.Parse(asking.Posted.Last(posted => posted.Contains("\"intent\"", StringComparison.Ordinal)))!.AsObject();
        Assert.Equal(name, (string?)request["name"]);
        // The page names no file and holds no document.
        Assert.Empty(request["arguments"]!.AsObject());
        var at = app.Sent.Count;
        // The intent's id is the page's own; the host answers it by that id.
        app.PageSays(request.ToJsonString());
        app.Settle();
        var replies = app.Sent.Skip(at).ToList();
        var answer = replies.Select(text => JsonNode.Parse(text)!.AsObject())
            .Single(message => (string?)message["type"] == WindowMessages.AnswerType);
        Assert.Equal(accepted, (bool)answer["accepted"]!);
        PageStep[] after = [.. prefix, .. replies.Select(Deliver)];
        return (after, Run(after));
    }

    private string ExportFrom(Action<SettingsStore> change)
    {
        var source = SettingsStore.Open(otherPc.Path);
        change(source);
        var file = elsewhere.File("moved.tpsettings");
        Assert.True(source.Export(file).IsSaved);
        return file;
    }

    private static bool IsError(PageRun run) => FeedbackTag().Match(run.Dom) is { Success: true } tag
        ? tag.Value.Contains("is-error", StringComparison.Ordinal)
        : throw new InvalidOperationException("The page has no import feedback.");

    [GeneratedRegex(@"<p[^>]*id=""import-feedback""[^>]*>")]
    private static partial Regex FeedbackTag();
}
