using System.Globalization;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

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
    public void Profile_rows_say_which_language_you_speak_and_which_the_call_hears()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Japanese to English", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(app.Settings.CreateProfile("English to Japanese", Language.English, Language.Japanese, "").IsSaved);
        Assert.True(app.Settings.CreateProfile("Japanese practice", Language.Japanese, Language.Japanese, "").IsSaved);
        app.PageLoaded();

        var page = RunAtCssViewport(800, 580, [Deliver(app.View.ToJsonString()), Click(OpenProfiles), Inspect(true)], """
            function inspectPage() {
              const rows = [...document.querySelectorAll('#profile-list .sub')];
              const expected = [
                'You speak Japanese → the call hears English',
                'You speak English → the call hears Japanese',
                'Japanese · voice only',
              ];
              const shown = rows.map(row => row.textContent);
              if (shown.join('|') !== expected.join('|')) throw Error('Profile rows: ' + shown.join('|'));
            }
            """);

        Assert.Contains("Changing active profiles applies from the next utterance and clears conversation memory.",
            page.TextOf("active-profiles-note"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_profile_in_a_language_only_the_cloud_engine_offers_is_listed_edited_and_saved_from_the_page_without_an_error()
    {
        using var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        var created = app.Settings.CreateProfile("Seoul friends", Language.Korean, Language.English, "");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.PageLoaded();

        var page = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("edit-profile-0"), TypeIn(Context, "Friends."), Click(Save));

        Assert.Contains("Korean", page.TextOf("active-profile") + page.Dom, StringComparison.Ordinal);
        Assert.Equal("ko", page.SelectedValues[UserLanguage]);
        Assert.Equal("en", page.SelectedValues[CallLanguage]);
        var intent = Assert.Single(Posts(page, "intent"));
        Assert.Equal(("edit-profile", "ko", "en"),
            ((string?)intent["name"], (string?)intent["arguments"]!["userLanguage"], (string?)intent["arguments"]!["callLanguage"]));
        app.PageSays(intent.ToJsonString());
        Assert.Equal("Friends.", app.Settings.Current.SelectedProfile!.Context);
        Assert.Equal(Language.Korean, app.Settings.Current.SelectedProfile.UserLanguage);
    }

    [Fact]
    public void The_page_creates_a_draft_from_effective_engine_choices_and_counts_the_context()
    {
        using var app = new AppRig();
        // A language no engine offers is not offered for a profile (G4).
        app.Local.SetLanguages(Language.Japanese, Language.English);
        app.Gemini.SetLanguages(Language.Japanese, Language.English);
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
        Assert.Equal("<Draft>", saved.TextOf("active-profile"));
        Assert.Equal(Assert.Single(app.Settings.Current.Profiles).Id, app.Settings.Current.SelectedProfileId);
    }

    [Fact]
    public void A_missing_backend_keeps_saved_profiles_visible_and_selectable_until_an_engine_offers_languages()
    {
        // The production registration now always offers the local engine (G1); the saved engine missing is the scripted rig without it.
        using var app = new AppRig(withLocal: false);
        // Until the one registered engine offers a language, no language can be chosen for a profile (G4).
        app.Gemini.SetLanguages();
        var previous = app.Settings.CreateProfile("Previous", Language.Japanese, Language.English, "");
        var profile = app.Settings.CreateProfile("Saved <profile>", Language.MandarinChinese, Language.English, "Saved context");
        Assert.True(app.Settings.DeleteProfile(previous.ProfileId!).IsSaved);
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
        // Gemini chosen without a key, as an imported file leaves it: the page cannot choose it unready.
        app.Gemini.SetLanguages(Language.English, Language.Japanese, Language.MandarinChinese);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Navigating_away_closes_the_dialog_while_its_submitted_profile_change_finishes(bool delete)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Before", Language.English, Language.Japanese, "").IsSaved);
        app.PageLoaded();
        var dialog = delete ? "profile-delete" : "profile-editor";
        PageStep[] open = [Deliver(app.View.ToJsonString()), Click(OpenProfiles),
            Click(delete ? "delete-profile-0" : "edit-profile-0"), Click(OpenProfiles)];
        Assert.False(Run(open).IsHidden(dialog));
        PageStep[] submit = delete ? [Click("confirm-profile-deletion")] : [TypeIn(Name, "After"), Click(Save)];
        PageStep[] away = [.. open, .. submit, Click("nav-session")];
        var waiting = Run([.. away, Click(OpenProfiles)]);
        Assert.True(waiting.IsHidden(dialog));
        Assert.True(waiting.IsDisabled("new-profile"));
        var at = app.Sent.Count;
        app.PageSays(Assert.Single(Posts(waiting, "intent")).ToJsonString());
        app.Settle();
        var finished = Run([.. away, .. app.Sent.Skip(at).Select(Deliver), Click(OpenProfiles)]);
        Assert.False(finished.IsDisabled("new-profile"));
        Assert.True(finished.IsHidden(dialog));
        Assert.Equal(delete ? [] : new[] { "After" }, app.Settings.Current.Profiles.Select(profile => profile.Name));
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

        // Initially one shared profile: header shows P1; the switch is the one control for a separate profile ("two controls on Profiles do the same thing").
        var shared = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles));
        Assert.Equal("Apex – Japanese", shared.TextOf("active-profile"));
        Assert.False(shared.Has("clear-incoming-profile"));
        Assert.False(shared.Has("select-profile-0"));
        Assert.False(shared.Has("select-incoming-profile-0"));
        Assert.False(shared.Has("select-incoming-profile-1"));
        Assert.True(shared.Has("select-profile-1"));
        Assert.False(shared.IsDisabled("separate-incoming-toggle"));

        // Turn on separate-profile mode, then click "Use for Incoming" on the second profile.
        var choosing = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("separate-incoming-toggle"), Click("select-incoming-profile-1"));
        var selectIntent = Assert.Single(Posts(choosing, "intent"));
        Assert.Equal("select-incoming-profile", (string?)selectIntent["name"]);
        Assert.Equal(p2, (string?)selectIntent["arguments"]!["id"]);
        app.PageSays(selectIntent.ToJsonString());
        app.Settle();

        // Header shows both outgoing and incoming profiles; the switch is on and enabled; no disabled ghost buttons remain.
        var separate = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles));
        Assert.Contains("Apex – Japanese", separate.TextOf("profile-chip"), StringComparison.Ordinal);
        Assert.Contains("Study – Mandarin", separate.TextOf("profile-chip"), StringComparison.Ordinal);
        Assert.Contains("id=\"separate-incoming-toggle\" role=\"switch\" aria-checked=\"true\"", separate.Dom, StringComparison.Ordinal);
        Assert.False(separate.IsDisabled("separate-incoming-toggle"));
        // Each row's ⋯ offers the directions it does not govern: the Outgoing row can become Incoming as well.
        Assert.False(separate.Has("select-profile-0"));
        Assert.True(separate.Has("select-incoming-profile-0"));
        Assert.False(separate.Has("select-incoming-profile-1"));
        Assert.True(separate.Has("select-profile-1"));

        // Turn the switch off to return to one shared profile.
        var clearing = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("separate-incoming-toggle"));
        var clearIntent = Assert.Single(Posts(clearing, "intent"));
        Assert.Equal("clear-incoming-profile", (string?)clearIntent["name"]);
        Assert.Empty(clearIntent["arguments"]!.AsObject());
        clearIntent["id"] = 2;
        app.PageSays(clearIntent.ToJsonString());
        app.Settle();

        var backToShared = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles));
        Assert.Equal("Apex – Japanese", backToShared.TextOf("active-profile"));
        Assert.Contains("id=\"separate-incoming-toggle\" role=\"switch\" aria-checked=\"false\"", backToShared.Dom, StringComparison.Ordinal);
        Assert.False(backToShared.Has("select-incoming-profile-1"));
        Assert.Null(app.Settings.Current.IncomingProfileId);
    }

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    public void Twelve_profiles_scroll_without_clipping_and_rows_keep_readable_main_width_idle_and_docked(
        int width, int height, bool docked)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var firstId = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "Casual Japanese callouts.").ProfileId!;
        for (var i = 1; i < 12; i++)
        {
            Assert.True(app.Settings.CreateProfile($"Profile {i:D2} – Team Practice", Language.MandarinChinese, Language.English, "Keep callouts concise.").IsSaved);
        }

        Assert.True(app.Settings.SelectProfile(firstId).IsSaved);
        app.PageLoaded();

        string? entry = null;
        if (docked)
        {
            app.Tap(KeyboardKey.F9);
            app.Hold();
            app.Steps.EndRecognize("テスト");
            app.Steps.EndTranslate("Docked live transcript");
            app.Steps.EndSynthesize();
            app.Settle();
            entry = app.EntriesSent.Last().ToJsonString();
        }

        var steps = new List<PageStep>
        {
            Deliver(app.View.ToJsonString()),
            Click(OpenProfiles),
        };
        if (entry is not null)
        {
            steps.Add(Deliver(entry));
        }

        steps.AddRange([
            NoHorizontalOverflow(),
            ReadStyle("#profile-list .list-row:nth-child(1) .main", "width"),
            ReadStyle("#profile-list .list-row:nth-child(2) .main", "width"),
            Click("separate-incoming-toggle"),
            NoHorizontalOverflow(),
            ScrollableContainerBounded("#profiles-page", height),
            Reveal("active-profile-outgoing"),
            Reveal("active-profile-incoming"),
            Reveal("edit-profile-11"),
            Reveal("profile-more-11"),
            Reveal("separate-incoming-toggle"),
            Reveal("edit-profile-0"),
            Reveal("profile-more-0"),
            Reveal("profile-more-11"),
            Click("profile-more-11"),
            Reveal("select-profile-11"),
            Reveal("select-incoming-profile-11"),
            Reveal("duplicate-profile-11"),
            Reveal("delete-profile-11"),
            ReadStyle("#profile-list .list-row:nth-child(12) .main", "width"),
        ]);

        var run = RunAtCssViewport(width, height, [.. steps]);
        Assert.Equal(docked, !run.IsHidden("live-transcript-dock"));
        Assert.True(ParsePixels(run.Styles["#profile-list .list-row:nth-child(1) .main width"]) >= 200.0);
        Assert.True(ParsePixels(run.Styles["#profile-list .list-row:nth-child(2) .main width"]) >= 200.0);
        Assert.True(ParsePixels(run.Styles["#profile-list .list-row:nth-child(12) .main width"]) >= 200.0);
    }

    [Fact]
    public void Separate_incoming_mode_gates_eligibility_activates_from_toggle_or_menu_and_resets_when_incoming_profile_clears()
    {
        using var app = new AppRig();
        var p1 = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(p1).IsSaved);
        app.PageLoaded();

        // With 1 profile, the card's switch is disabled, the menu offers none, and Use for Incoming is absent.
        var oneProfile = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("profile-chip"));
        Assert.True(oneProfile.IsDisabled("separate-incoming-toggle"));
        Assert.False(oneProfile.Has("profile-menu-separate"));
        Assert.False(oneProfile.Has("select-incoming-profile-0"));

        // With 3 profiles, activating separate mode from the header profile menu stays in the open view ("the menu's 'switch' navigates away")
        // and reveals Use for Incoming only on non-outgoing rows.
        var p2 = app.Settings.CreateProfile("Study – Mandarin", Language.MandarinChinese, Language.English, "").ProfileId!;
        var p3 = app.Settings.CreateProfile("Work – English", Language.English, Language.Japanese, "").ProfileId!;
        app.Settle();
        var threeSharedView = app.View.ToJsonString();

        var viaMenu = Run(Deliver(threeSharedView), Click("profile-chip"), Click("profile-menu-separate"), Click("profile-chip"));
        Assert.True(viaMenu.IsShown("session-view"));
        Assert.True(viaMenu.IsHidden("profiles-view"));
        Assert.False(viaMenu.IsDisabled("separate-incoming-toggle"));
        Assert.Contains("id=\"separate-incoming-toggle\" role=\"switch\" aria-checked=\"true\"", viaMenu.Dom, StringComparison.Ordinal);
        Assert.Contains("id=\"profile-menu-separate\" role=\"menuitemcheckbox\" aria-checked=\"true\"", viaMenu.Dom, StringComparison.Ordinal);
        Assert.False(viaMenu.Has("select-incoming-profile-0"));
        Assert.True(viaMenu.Has("select-incoming-profile-1"));
        Assert.True(viaMenu.Has("select-incoming-profile-2"));

        // Toggling off before picking an incoming profile hides Use for Incoming again.
        var toggledOff = Run(Deliver(threeSharedView), Click(OpenProfiles), Click("separate-incoming-toggle"), Click("separate-incoming-toggle"));
        Assert.Contains("id=\"separate-incoming-toggle\" role=\"switch\" aria-checked=\"false\"", toggledOff.Dom, StringComparison.Ordinal);
        Assert.False(toggledOff.Has("select-incoming-profile-1"));

        // Select p2 for Incoming, then delete p2 while 2 profiles (p1 and p3) remain: separate mode resets cleanly.
        Assert.True(app.Settings.SelectIncomingProfile(p2).IsSaved);
        app.Settle();
        var withIncomingView = app.View.ToJsonString();

        Assert.True(app.Settings.DeleteProfile(p2).IsSaved);
        app.Settle();
        Assert.Null(app.Settings.Current.IncomingProfileId);
        Assert.Equal([p1, p3], app.Settings.Current.Profiles.Select(p => p.Id));
        var afterDeleteView = app.View.ToJsonString();

        var afterDelete = Run(
            Deliver(threeSharedView),
            Click(OpenProfiles),
            Click("separate-incoming-toggle"),
            Deliver(withIncomingView),
            Deliver(afterDeleteView));
        Assert.Contains("id=\"separate-incoming-toggle\" role=\"switch\" aria-checked=\"false\"", afterDelete.Dom, StringComparison.Ordinal);
        Assert.False(afterDelete.Has("select-incoming-profile-0"));
        Assert.False(afterDelete.Has("select-incoming-profile-1"));

        // Replacing settings via a real import resets separate mode even when the switch was armed without a saved incoming profile.
        using var exportScratch = new ScratchFolder();
        var exportedPath = Path.Combine(exportScratch.Path, "profiles-import.tpsettings");
        var sourceStore = SettingsStore.Open(Path.Combine(exportScratch.Path, "source"));
        var imported1 = sourceStore.CreateProfile("Imported A", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(sourceStore.CreateProfile("Imported B", Language.MandarinChinese, Language.English, "").IsSaved);
        Assert.True(sourceStore.SelectProfile(imported1).IsSaved);
        Assert.True(sourceStore.Export(exportedPath).IsSaved);
        app.FileNaming.NamedFileToRead = exportedPath;

        var startImport = Run(
            Deliver(threeSharedView),
            Click(OpenProfiles),
            Click("separate-incoming-toggle"),
            Click("nav-general"),
            Click("import-settings"));
        app.PageSays(Assert.Single(Posts(startImport, "intent")).ToJsonString());
        app.Settle();

        var confirmImport = Run([
            Deliver(threeSharedView),
            Click(OpenProfiles),
            Click("separate-incoming-toggle"),
            Click("nav-general"),
            .. app.Sent.Select(Deliver),
            Click("confirm-import"),
        ]);
        var confirmIntent = Assert.Single(Posts(confirmImport, "intent"));
        confirmIntent["id"] = 2;
        app.PageSays(confirmIntent.ToJsonString());
        app.Settle();

        var afterImport = Run([
            Deliver(threeSharedView),
            Click(OpenProfiles),
            Click("separate-incoming-toggle"),
            Click("nav-general"),
            .. app.Sent.Select(Deliver),
            Click(OpenProfiles),
        ]);
        Assert.Contains("id=\"separate-incoming-toggle\" role=\"switch\" aria-checked=\"false\"", afterImport.Dom, StringComparison.Ordinal);
        Assert.False(afterImport.Has("select-incoming-profile-0"));
        Assert.False(afterImport.Has("select-incoming-profile-1"));
    }

    [Fact]
    public void Selected_rows_omit_ghost_selection_buttons_and_preserve_keyboard_focus_on_selection()
    {
        using var app = new AppRig();
        var p1 = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").ProfileId!;
        var p2 = app.Settings.CreateProfile("Study – Mandarin", Language.MandarinChinese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(p1).IsSaved);
        app.PageLoaded();
        var initialView = app.View.ToJsonString();

        Assert.True(app.Settings.SelectProfile(p2).IsSaved);
        app.Settle();
        var p2SelectedView = app.View.ToJsonString();

        var selectOutgoing = Run(
            Deliver(initialView),
            Click(OpenProfiles),
            PressKey("select-profile-1", "Enter"),
            Deliver(p2SelectedView),
            Deliver("""{"type":"answer","id":1,"accepted":true}"""));
        Assert.False(selectOutgoing.Has("select-profile-1"));
        Assert.True(selectOutgoing.Has("select-profile-0"));
        Assert.Equal("edit-profile-1", selectOutgoing.FocusedId);

        // Moving focus elsewhere while a selection save is pending is respected when the answer arrives.
        var focusMovedAway = Run(
            Deliver(initialView),
            Click(OpenProfiles),
            PressKey("select-profile-1", "Enter"),
            FocusId("profile-chip"),
            Deliver(p2SelectedView),
            Deliver("""{"type":"answer","id":1,"accepted":true}"""));
        Assert.Equal("profile-chip", focusMovedAway.FocusedId);

        Assert.True(app.Settings.SelectIncomingProfile(p1).IsSaved);
        app.Settle();
        var p1IncomingView = app.View.ToJsonString();

        var selectIncoming = Run(
            Deliver(p2SelectedView),
            Click(OpenProfiles),
            Click("separate-incoming-toggle"),
            PressKey("profile-more-0", "Enter"),
            PressKey("duplicate-profile-0", "ArrowDown"),
            PressKey("select-incoming-profile-0", "Enter"),
            Deliver(p1IncomingView),
            Deliver("""{"type":"answer","id":1,"accepted":true}"""));
        Assert.False(selectIncoming.Has("select-incoming-profile-0"));
        Assert.False(selectIncoming.Has("select-profile-1"));
        Assert.True(selectIncoming.Has("select-profile-0"));
        Assert.Equal("profile-more-0", selectIncoming.FocusedId);
    }

    private static double ParsePixels(string cssValue)
    {
        Assert.EndsWith("px", cssValue, StringComparison.Ordinal);
        return double.Parse(cssValue[..^2], CultureInfo.InvariantCulture);
    }

    private static IEnumerable<JsonObject> Posts(PageRun page, string type) =>
        page.Posted.Select(message => JsonNode.Parse(message)!.AsObject()).Where(message => (string?)message["type"] == type);
}
