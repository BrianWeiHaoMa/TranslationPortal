using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class ProfilesPageTests
{
    private const string OpenProfiles = "nav-profiles";
    private const string Name = "profile-name";
    private const string Context = "profile-context";
    private const string UserLanguage = "profile-user-language";
    private const string CallLanguage = "profile-call-language";
    private const string Save = "save-profile";

    [Fact]
    public void The_page_creates_a_draft_from_effective_engine_choices_and_counts_the_context()
    {
        using var app = new AppRig();
        app.Local.SetLanguages(Language.Japanese, Language.English);
        app.PageLoaded();
        Assert.Contains("engine-not-ready", app.View["outgoing"]!["translatingLacks"]!.ToJsonString(), StringComparison.Ordinal);
        var context = new string('x', 1998) + "🎧";
        PageStep[] draft = [
            Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("new-profile"), TypeIn(Name, "<Draft>"),
            ChooseOption(UserLanguage, "ja"), ChooseOption(CallLanguage, "en"),
        ];
        var tooLong = Run([.. draft, TypeIn(Context, context + "x"), Click(Save)]);
        Assert.True(tooLong.IsDisabled(Save));
        Assert.Empty(Posts(tooLong, "intent"));
        Assert.Equal("No profile selected", tooLong.TextOf("active-profile"));
        Assert.Contains("2,000", tooLong.TextOf("profile-context-limit"), StringComparison.Ordinal);
        Assert.DoesNotContain("value=\"zh\"", tooLong.Dom, StringComparison.Ordinal);

        var atLimit = RunAtSize(800, 560, [.. draft, TypeIn(Context, context), Reveal(Save), Click(Save)]);
        var intent = Assert.Single(Posts(atLimit, "intent"));
        Assert.Equal("create-profile", (string?)intent["name"]);
        Assert.Equal(context, (string?)intent["arguments"]!["context"]);
        Assert.Equal("ja", (string?)intent["arguments"]!["userLanguage"]);
        Assert.Equal("en", (string?)intent["arguments"]!["callLanguage"]);
        Assert.Empty(app.Settings.Current.Profiles);
        app.PageSays(intent.ToJsonString());
        app.Settle();
        var saved = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles));
        Assert.Equal("<Draft>", saved.TextOf("profile-title-0"));
        Assert.Equal("No profile selected", saved.TextOf("active-profile"));
        Assert.Null(app.Settings.Current.SelectedProfileId);
    }

    [Fact]
    public void A_missing_backend_keeps_saved_profiles_visible_and_selectable_until_an_engine_offers_languages()
    {
        // The production registration now always offers the local engine (G1); the saved engine missing is the scripted rig without it.
        using var app = new AppRig(withLocal: false);
        var profile = app.Settings.CreateProfile("Saved <profile>", Language.MandarinChinese, Language.English, "Saved context");
        app.PageLoaded();
        PageStep[] initial = [Deliver(app.View.ToJsonString()), Click(OpenProfiles)];
        var local = Run([.. initial, Click("new-profile"), Click("edit-profile-0"), Click(Save)]);
        Assert.True(local.IsDisabled("new-profile"));
        Assert.True(local.IsDisabled("edit-profile-0"));
        Assert.Equal("Saved <profile>", local.TextOf("profile-title-0"));
        Assert.Contains("Choose an available engine", local.TextOf("profile-catalogue-note"), StringComparison.Ordinal);
        Assert.Empty(Posts(local, "intent"));

        var selected = Run([.. initial, Click("select-profile-0")]);
        app.PageSays(Assert.Single(Posts(selected, "intent")).ToJsonString());
        app.Settle();
        Assert.Equal(profile.ProfileId, app.Settings.Current.SelectedProfileId);
        Assert.False((bool)app.PageAsks("translating", 2)["accepted"]!);
        app.PageChoosesEngine(EngineName.Gemini, 3);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        var gemini = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("edit-profile-0"));
        Assert.False(gemini.IsDisabled(UserLanguage));
        Assert.Equal("Saved <profile>", gemini.TextOf("active-profile"));
        Assert.Equal("zh", gemini.SelectedValues[UserLanguage]);
        Assert.Equal("en", gemini.SelectedValues[CallLanguage]);
        Assert.Contains("value=\"ja\"", gemini.Dom, StringComparison.Ordinal);
    }

    [Fact]
    public void Delete_requires_confirmation_for_the_shown_profile()
    {
        using var app = new AppRig();
        var profile = app.Settings.CreateProfile("Draft for deletion", Language.English, Language.Japanese, "");
        app.PageLoaded();
        PageStep[] open = [Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("delete-profile-0")];
        var confirming = Run(open);
        Assert.Contains("Draft for deletion", confirming.TextOf("delete-profile-name"), StringComparison.Ordinal);
        Assert.Empty(Posts(confirming, "intent"));
        var cancelled = Run([.. open, Click("cancel-profile-deletion")]);
        Assert.Empty(Posts(cancelled, "intent"));
        var confirmed = Run([.. open, Click("confirm-profile-deletion")]);
        var intent = Assert.Single(Posts(confirmed, "intent"));
        Assert.Equal("delete-profile", (string?)intent["name"]);
        Assert.Equal(profile.ProfileId, (string?)intent["arguments"]!["id"]);
        app.PageSays(intent.ToJsonString());
        Assert.Empty(app.Settings.Current.Profiles);
    }

    [Fact]
    public void The_profile_and_engine_status_fit_beside_the_own_voice_mode_in_a_narrow_view()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        app.Gemini.SetReady(true);
        app.PageLoaded();
        app.PageChoosesEngine(EngineName.Gemini, 1);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        app.Tap(KeyboardKey.F9);
        var page = RunAtSize(627, 480, Deliver(app.View.ToJsonString()), Click(OpenProfiles),
            WithinViewport("active-profile"), WithinViewport("engine-name"), WithinViewport("engine-kind"));
        Assert.Equal("Cloud", page.TextOf("engine-kind"));
        Assert.Contains("own voice", page.TextOf("outgoing-now"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_profiles_view_selects_a_separate_incoming_profile_updates_the_header_and_returns_to_one_shared_profile()
    {
        using var app = new AppRig();
        var p1 = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").ProfileId!;
        var p2 = app.Settings.CreateProfile("Study – Mandarin", Language.MandarinChinese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(p1).IsSaved);
        app.PageLoaded();

        // Initially one shared profile: header shows P1 and clear button is hidden.
        var shared = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles));
        Assert.Equal("Apex – Japanese", shared.TextOf("active-profile"));
        Assert.True(shared.IsHidden("clear-incoming-profile"));

        // Click "Use for incoming" on the second profile.
        var choosing = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("select-incoming-profile-1"));
        var selectIntent = Assert.Single(Posts(choosing, "intent"));
        Assert.Equal("select-incoming-profile", (string?)selectIntent["name"]);
        Assert.Equal(p2, (string?)selectIntent["arguments"]!["id"]);
        app.PageSays(selectIntent.ToJsonString());
        app.Settle();

        // Header shows both outgoing and incoming profiles; clear button is visible and enabled.
        var separate = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles));
        Assert.Contains("Apex – Japanese", separate.TextOf("active-profile"), StringComparison.Ordinal);
        Assert.Contains("Study – Mandarin", separate.TextOf("active-profile"), StringComparison.Ordinal);
        Assert.False(separate.IsHidden("clear-incoming-profile"));
        Assert.True(separate.IsDisabled("select-incoming-profile-1"));

        // Click "Use one profile for both" to return to one shared profile.
        var clearing = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("clear-incoming-profile"));
        var clearIntent = Assert.Single(Posts(clearing, "intent"));
        Assert.Equal("clear-incoming-profile", (string?)clearIntent["name"]);
        Assert.Empty(clearIntent["arguments"]!.AsObject());
        clearIntent["id"] = 2;
        app.PageSays(clearIntent.ToJsonString());
        app.Settle();

        var backToShared = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles));
        Assert.Equal("Apex – Japanese", backToShared.TextOf("active-profile"));
        Assert.True(backToShared.IsHidden("clear-incoming-profile"));
        Assert.Null(app.Settings.Current.IncomingProfileId);
    }

    private static IEnumerable<JsonObject> Posts(PageRun page, string type) =>
        page.Posted.Select(message => JsonNode.Parse(message)!.AsObject()).Where(message => (string?)message["type"] == type);
}
