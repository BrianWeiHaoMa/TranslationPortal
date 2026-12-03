using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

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
    private const string Feedback = "file-feedback";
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

        var (steps, shown) = Ask(app, [InstallPageTimers(), Click(General), Click(Button)], SettingsFileIntents.ImportName, accepted: true);

        Assert.False(shown.IsHidden(Pending));
        Assert.Equal("moved.tpsettings", shown.TextOf("import-filename"));
        var differences = shown.TextOf("import-differences");
        Assert.Contains("Profile “Only here” is deleted (", differences, StringComparison.Ordinal);
        Assert.Contains("Profile “Apex” is added", differences, StringComparison.Ordinal);
        Assert.Contains("Theme: Match Windows → Light", differences, StringComparison.Ordinal);
        Assert.True(shown.IsHidden("import-same"));
        Assert.True(shown.IsDisabled(Button));
        Assert.Equal(["Only here"], app.Settings.Current.Profiles.Select(profile => profile.Name));

        var (_, confirmed) = Ask(app, [.. steps, Click("confirm-import")], SettingsImportIntents.ConfirmName, accepted: true);

        Assert.True(confirmed.IsHidden(Pending));
        // "confirmations as short-lived toasts", "status inside the card it belongs to": the confirmed import is a toast and
        // leaves no line in the card.
        Assert.Equal(["Everything saved was replaced with moved.tpsettings."], ToastsShown(confirmed));
        Assert.True(confirmed.IsHidden(Feedback));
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
        Assert.Empty(ToastsShown(shown));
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
        var (steps, _) = Ask(app, [InstallPageTimers(), Click(General), Click(Button)], SettingsFileIntents.ImportName, accepted: true);

        var (_, cancelled) = Ask(app, [.. steps, Click("cancel-import")], SettingsImportIntents.CancelName, accepted: true);

        Assert.True(cancelled.IsHidden(Pending));
        Assert.Equal(["Nothing was imported."], ToastsShown(cancelled));
        Assert.True(cancelled.IsHidden(Feedback));
        Assert.False(cancelled.IsDisabled(Button));
        Assert.Same(before, app.Settings.Current);
    }

    [Fact]
    public void Only_the_latest_refused_export_or_import_shows_in_the_card_until_dismissed()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var file = ExportFrom(_ => { });
        var whole = File.ReadAllBytes(file);
        File.WriteAllBytes(file, whole[..(whole.Length / 2)]);
        app.FileNaming.NamedFileToRead = file;
        app.FileNaming.NamedPath = elsewhere.File("refused.tpsettings");
        PageStep[] exported;
        using (elsewhere.DenyCreatingFiles())
        {
            (exported, var shown) = Ask(app, [InstallPageTimers(), Click(General), Click("export-settings")], SettingsFileIntents.ExportName, accepted: false);
            Assert.Contains("not exported", shown.TextOf(Feedback), StringComparison.OrdinalIgnoreCase);
        }

        var (imported, refused) = Ask(app, [.. exported, Click(Button)], SettingsFileIntents.ImportName, accepted: false);

        Assert.Contains("nothing was imported", refused.TextOf(Feedback), StringComparison.Ordinal);
        Assert.DoesNotContain("not exported", refused.TextOf(Feedback), StringComparison.OrdinalIgnoreCase);
        Assert.True(IsError(refused));
        Assert.Empty(ToastsShown(refused));
        var later = Run([.. imported, AdvancePageTimers(12_000)]);
        Assert.Contains("nothing was imported", later.TextOf(Feedback), StringComparison.Ordinal);
        Assert.False(later.IsHidden(Feedback));
        Assert.True(Run([.. imported, PointerClick("#file-feedback .message-close")]).IsHidden(Feedback));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Leaving_general_cancels_a_late_file_read_once_even_when_the_user_returns(bool returnBeforeRead)
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(settings => Assert.True(settings.ChooseTheme(ThemeChoice.Light).IsSaved));
        var initial = app.Sent.Select(Deliver).ToArray();
        PageStep[] leave = [.. initial, Click(General), Click(Button), Click("nav-profiles")];
        var (steps, abandoned) = Ask(app, returnBeforeRead ? [.. leave, Click(General)] : leave,
            SettingsFileIntents.ImportName, accepted: true);
        Assert.True(abandoned.IsHidden(Pending));
        Assert.Single(abandoned.Posted, post => post.Contains("\"cancel-import\"", StringComparison.Ordinal));
        Assert.True(abandoned.IsDisabled(Button));
        var (_, cancelled) = Ask(app, [.. steps, Click(General)], SettingsImportIntents.CancelName, accepted: true);
        Assert.False(cancelled.IsDisabled(Button));
        Assert.True(cancelled.IsHidden(Pending));
        Assert.Equal(ThemeChoice.MatchWindows, app.Settings.Current.Theme);
    }

    [Fact]
    public void Leaving_an_open_comparison_cancels_it_only_once_even_if_its_state_is_replayed()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(settings => Assert.True(settings.ChooseTheme(ThemeChoice.Light).IsSaved));
        var (open, shown) = Ask(app, [Click(General), Click(Button)], SettingsFileIntents.ImportName, accepted: true);
        Assert.False(shown.IsHidden(Pending));
        var comparison = app.Sent.Last(text => (string?)JsonNode.Parse(text)!["type"] == "settings-import");
        PageStep[] leave = [.. open, Click(General), Click("nav-profiles"), Deliver(comparison), Click(General)];
        var abandoned = Run(leave);
        Assert.True(abandoned.IsHidden(Pending));
        Assert.Single(abandoned.Posted, post => post.Contains("\"cancel-import\"", StringComparison.Ordinal));
        var (_, returned) = Ask(app, leave, SettingsImportIntents.CancelName, accepted: true);
        Assert.False(returned.IsDisabled(Button));
        Assert.Equal(ThemeChoice.MatchWindows, app.Settings.Current.Theme);
    }

    [Fact]
    public void A_submitted_import_completes_after_leaving_general_and_invalidates_an_active_stale_editor()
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
            app, [Click(General), Click(Button)], SettingsFileIntents.ImportName, accepted: true);
        Assert.False(editing.IsHidden(Pending));

        PageStep[] submitted = [.. steps, Click(General), Click("confirm-import"), Click("nav-profiles")];
        var locked = Run(submitted);
        Assert.True(locked.IsHidden(Pending));
        Assert.True(locked.IsDisabled("edit-profile-0"));
        var beforeConfirm = app.Sent.Count;
        var (_, confirmed) = Ask(app, submitted, SettingsImportIntents.ConfirmName, accepted: true);
        Assert.False(confirmed.IsDisabled("edit-profile-0"));
        Assert.Equal("As exported", app.Settings.Current.Profiles[0].Context);

        // Replay the replacement view while editing its old profile on the active Profiles panel.
        PageStep[] edit = [.. app.Sent.Take(beforeConfirm).Where(text =>
            (string?)JsonNode.Parse(text)!["type"] == "view").Select(Deliver), Click("nav-profiles"), Click("edit-profile-0")];
        Assert.False(Run(edit).IsHidden("profile-editor"));
        Assert.True(Run([.. edit, .. app.Sent.Skip(beforeConfirm).Select(Deliver)]).IsHidden("profile-editor"));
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

    [GeneratedRegex(@"<p[^>]*id=""file-feedback""[^>]*>")]
    private static partial Regex FeedbackTag();
}
