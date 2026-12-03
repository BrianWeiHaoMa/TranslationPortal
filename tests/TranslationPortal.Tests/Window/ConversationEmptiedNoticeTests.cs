using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// "Say what changed: 'recent conversation emptied' after a profile or engine switch" (G24): a selection that empties a
/// recent conversation holding something says so once, when it takes effect, from any view, beside the save's own
/// confirmation; nothing else says it, and neither later views nor a reloaded page repeat it. Through the composed app
/// and the shipped page.
/// </summary>
public sealed class ConversationEmptiedNoticeTests : IDisposable
{
    private const string ProfileNotice = "Recent conversation emptied for the new profile.";
    private const string EngineNotice = "Recent conversation emptied for the new engine.";
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);
    private readonly ScratchFolder elsewhere = new();
    private readonly ScratchFolder otherPc = new();
    private int voiced;

    public void Dispose()
    {
        elsewhere.Dispose();
        otherPc.Dispose();
    }

    [Fact]
    public void A_profile_switch_that_empties_a_held_conversation_says_so_once_beside_its_save_and_never_again()
    {
        using var app = Started();
        var other = app.Settings.CreateProfile("Other", Language.Japanese, Language.English, "").ProfileId;
        Hold(app, 3);

        var at = app.Sent.Count;
        Assert.True((bool)app.PageAsks(10, "select-profile", new() { ["id"] = other })["accepted"]!);

        var afterSwitch = app.Sent.Count;
        var since = app.Sent.Skip(at).Select(text => JsonNode.Parse(text)!).ToList();
        var notice = Assert.Single(since, message => (string?)message["type"] == ConversationMessages.EmptiedType);
        Assert.Equal(ProfileNotice, (string?)notice["text"]);
        // The notice is not part of the view state: no view carries it.
        Assert.All(app.ViewsSent, view => Assert.DoesNotContain("emptied", view.ToJsonString(), StringComparison.OrdinalIgnoreCase));
        AssertCount(app, 0);

        // More views after the switch repeat nothing; a page loaded since is sent nothing of it.
        Assert.True((bool)app.PageAsks(11, "set-recent-conversation-length", new() { ["value"] = "5" })["accepted"]!);
        Assert.True((bool)app.PageAsks(12, "set-recent-conversation-length", new() { ["value"] = "8" })["accepted"]!);
        var beforeReload = app.Sent.Count;
        app.PageLoaded();
        app.Settle();
        Assert.Single(Notices(app.Sent));
        var reloaded = app.Sent.Skip(beforeReload).ToList();
        Assert.Empty(Notices(reloaded));

        // The shipped page shows the notice and the save's confirmation side by side, each for its own lifetime, while
        // the user is on another view; a page given only what came after its reload shows neither.
        PageStep[] onProfiles = [InstallPageTimers(), Click("nav-profiles"), .. app.Sent.Take(afterSwitch).Select(Deliver)];
        Assert.Equal([ProfileNotice, "Profile selection saved."], ToastsShown(Run(onProfiles)));
        Assert.Equal([ProfileNotice, "Profile selection saved."], ToastsShown(Run([.. onProfiles, AdvancePageTimers(3999)])));
        Assert.Empty(ToastsShown(Run([.. onProfiles, AdvancePageTimers(4000)])));
        Assert.Single(ToastsShown(Run([InstallPageTimers(), .. app.Sent.Take(beforeReload).Select(Deliver)])), ProfileNotice);
        Assert.DoesNotContain(ProfileNotice, ToastsShown(Run([InstallPageTimers(), .. reloaded.Select(Deliver)])));
    }

    [Fact]
    public void The_Empty_control_a_zero_length_an_edit_a_reselection_and_an_empty_conversation_say_nothing()
    {
        using var app = Started();
        var selected = app.Settings.Current.SelectedProfileId!;
        var other = app.Settings.CreateProfile("Other", Language.Japanese, Language.English, "").ProfileId;
        Hold(app, 3);

        var empty = app.PageAsks(10, "empty-conversation");
        Assert.Equal("Recent conversation emptied.", (string?)empty["reason"]);
        AssertCount(app, 0);

        Hold(app, 2);
        Assert.True((bool)app.PageAsks(11, "set-recent-conversation-length", new() { ["value"] = "0" })["accepted"]!);
        AssertCount(app, 0);
        Assert.True((bool)app.PageAsks(12, "set-recent-conversation-length", new() { ["value"] = "8" })["accepted"]!);

        Hold(app, 2);
        var profile = app.Settings.Current.Profiles.Single(item => item.Id == selected);
        Assert.True((bool)app.PageAsks(13, "edit-profile", new()
        {
            ["id"] = selected,
            ["name"] = profile.Name,
            ["userLanguage"] = "ja",
            ["callLanguage"] = "en",
            ["context"] = "Edited context",
        })["accepted"]!);
        Assert.True((bool)app.PageAsks(14, "select-profile", new() { ["id"] = selected })["accepted"]!);
        AssertCount(app, 2);

        Assert.True((bool)app.PageAsks(15, "empty-conversation")["accepted"]!);
        Assert.True((bool)app.PageAsks(16, "select-profile", new() { ["id"] = other })["accepted"]!);
        Assert.Equal(other, app.Settings.Current.SelectedProfileId);
        Assert.Empty(Notices(app.Sent));
    }

    [Fact]
    public async Task An_engine_choice_says_it_when_the_engine_takes_effect_not_at_its_save()
    {
        using var app = Started();
        app.Gemini.SetReady(true);
        Hold(app, 3);
        using var preparation = app.Gemini.HoldPreparation();

        app.PageChoosesEngine(EngineName.Gemini, 10);
        await preparation.Entered.WaitAsync(WaitLimit);
        app.Settle();

        Assert.Contains(app.Sent, text => text.Contains("Engine choice saved.", StringComparison.Ordinal));
        Assert.Empty(Notices(app.Sent));
        AssertCount(app, 3);
        Assert.Equal("local", (string?)app.View["engine"]!["name"]);

        preparation.Finish();
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        app.Settle();
        Assert.Equal([EngineNotice], Notices(app.Sent));
        AssertCount(app, 0);
    }

    [Theory]
    [InlineData("select-incoming")]
    [InlineData("clear-incoming")]
    [InlineData("delete-governing")]
    [InlineData("import")]
    public void Every_other_route_that_changes_a_governing_profile_says_it_once(string route)
    {
        using var app = Started();
        var selected = app.Settings.Current.SelectedProfileId!;
        var other = app.Settings.CreateProfile("Other", Language.Japanese, Language.English, "").ProfileId;
        if (route == "clear-incoming")
        {
            Assert.True(app.Settings.SelectIncomingProfile(other).IsSaved);
            app.Settle();
        }

        if (route == "import")
        {
            var source = SettingsStore.Open(otherPc.Path);
            Assert.True(source.CreateProfile("Elsewhere", Language.Japanese, Language.English, "").IsSaved);
            app.FileNaming.NamedFileToRead = elsewhere.File("moved.tpsettings");
            Assert.True(source.Export(app.FileNaming.NamedFileToRead).IsSaved);
        }

        Hold(app, 3);
        var answer = route switch
        {
            "select-incoming" => app.PageAsks(10, "select-incoming-profile", new() { ["id"] = other }),
            "clear-incoming" => app.PageAsks(10, "clear-incoming-profile"),
            "delete-governing" => app.PageAsks(10, "delete-profile", new() { ["id"] = selected }),
            _ => ImportConfirmed(app),
        };

        Assert.True((bool)answer["accepted"]!);
        Assert.Equal([ProfileNotice], Notices(app.Sent));
        AssertCount(app, 0);
    }

    private static JsonObject ImportConfirmed(AppRig app)
    {
        Assert.True((bool)app.PageAsks(10, SettingsFileIntents.ImportName)["accepted"]!);
        return app.PageAsks(11, SettingsImportIntents.ConfirmName);
    }

    private static AppRig Started()
    {
        var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 1)["accepted"]!);
        return app;
    }

    // Voices utterances until the recent conversation holds that many more.
    private void Hold(AppRig app, int count)
    {
        var before = (int)app.View["recentConversation"]!["count"]!;
        for (var i = 0; i < count; i++)
        {
            app.Hold();
            app.Steps.EndRecognize("Hello");
            app.Steps.EndTranslate("Hi");
            app.Steps.EndSynthesize();
            app.Acknowledge(++voiced);
            app.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal("voiced", (string?)app.Entry(voiced)["outcome"]);
        }

        AssertCount(app, before + count);
    }

    private static List<string?> Notices(IEnumerable<string> sent) =>
    [
        .. sent.Select(text => JsonNode.Parse(text)!)
            .Where(message => (string?)message["type"] == ConversationMessages.EmptiedType)
            .Select(message => (string?)message["text"]),
    ];

    private static void AssertCount(AppRig app, int expected) =>
        Assert.Equal(expected, (int)app.View["recentConversation"]!["count"]!);
}
