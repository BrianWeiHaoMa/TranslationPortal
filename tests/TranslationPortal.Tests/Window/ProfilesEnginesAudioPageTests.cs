using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Audio, Engines, and Profiles views plus header Engine/Profile chip menus across sizes, themes, and modal/clipboard/
/// invalidation edge cases (G1–G4, G16, G18, G20, G21, G23, G24, G31–G33, P1, P3–P6, R3, State: Settings, State: Models).
/// </summary>
public sealed class ProfilesEnginesAudioPageTests
{
    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 560, ThemeChoice.Dark)]
    [InlineData(800, 560, ThemeChoice.Light)]
    public void Audio_view_fits_without_overflow_copies_virtual_mic_name_and_renders_missing_cable_from_host_data(
        int width, int height, ThemeChoice theme)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        rig.PageLoaded();
        rig.Settle();

        PageStep[] open = [.. rig.Sent.Select(Deliver), Click("nav-audio-devices")];
        var copied = RunAtSize(width, height, [
            .. open,
            NoHorizontalOverflow(),
            FullViewWidth("audio-devices-view"),
            IconRendered("#audio-devices-view .icon"),
            Reveal("copy-virtual-mic-name"),
            InstallPageTimers(),
            Click("copy-virtual-mic-name"),
        ]);
        Assert.Equal("Installed", copied.TextOf("audio-virtual-mic-state"));
        Assert.Contains("CABLE Output", copied.TextOf("audio-virtual-mic-name"), StringComparison.Ordinal);
        Assert.Single(copied.Clipboard);
        Assert.Contains("CABLE Output", copied.Clipboard[0], StringComparison.Ordinal);
        Assert.Equal("Name copied.", copied.TextOf("copy-virtual-mic-feedback"));

        var refused = RunAtSize(width, height, [
            .. open,
            RefuseClipboard(),
            Reveal("copy-virtual-mic-name"),
            Click("copy-virtual-mic-name"),
        ]);
        Assert.Empty(refused.Clipboard);
        Assert.Equal("Nothing was copied. Windows did not let TranslationPortal use the clipboard.", refused.TextOf("copy-virtual-mic-feedback"));
        Assert.Contains("is-error", refused.Dom.Split("id=\"copy-virtual-mic-feedback\"")[0].Split('<')[^1], StringComparison.Ordinal);

        using var missingRig = new AppRig(withCable: false);
        Assert.True(missingRig.Settings.ChooseTheme(theme).IsSaved);
        missingRig.PageLoaded();
        missingRig.Settle();
        var missing = RunAtSize(width, height, [
            .. missingRig.Sent.Select(Deliver),
            Click("nav-audio-devices"),
            NoHorizontalOverflow(),
            Reveal("audio-virtual-mic-remedy"),
        ]);
        Assert.Equal("Missing", missing.TextOf("audio-virtual-mic-state"));
        Assert.True(missing.IsHidden("audio-virtual-mic-present-box"));
        Assert.Contains("VB-CABLE", missing.TextOf("audio-virtual-mic-remedy"), StringComparison.Ordinal);
        Assert.Contains("https://vb-audio.com/Cable/", missing.TextOf("audio-virtual-mic-remedy"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 560, ThemeChoice.Dark)]
    [InlineData(800, 560, ThemeChoice.Light)]
    public async Task Engines_view_and_header_engine_menu_preserve_effective_engine_during_prepare_and_fit_all_states(
        int width, int height, ThemeChoice theme)
    {
        var gemini = new ScriptedGeminiEngine();
        using var rig = new AppRig(gemini: gemini);
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(40, "synthetic-key-only-for-tests-7Q2f"));
        rig.Settle();

        // While Gemini is preparing, header .chip.engine keeps Local engine as effective and Local card keeps "Keep selected".
        using var preparingGemini = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        await preparingGemini.Entered.WaitAsync(EventWait.Limit);
        rig.Settle();

        var pending = RunAtSize(width, height, [
            .. rig.Sent.Select(Deliver),
            Click("nav-engines"),
            NoHorizontalOverflow(),
            FullViewWidth("engines-view"),
            IconRendered("#engines-view .icon"),
            Click("local-engine-row"),
            Reveal("select-local"),
            Click("gemini-engine-row"),
            Reveal("gemini-key-mask"),
        ]);
        Assert.Equal("Local engine", pending.TextOf("engine-name"));
        Assert.Equal("Local", pending.TextOf("engine-kind"));
        Assert.Equal("Keep selected", pending.TextOf("select-local"));
        Assert.False(pending.IsDisabled("select-local"));
        Assert.Equal("Preparing…", pending.TextOf("select-gemini"));
        Assert.True(pending.IsDisabled("select-gemini"));
        Assert.Contains("7Q2f", pending.TextOf("gemini-key-mask"), StringComparison.Ordinal);
        Assert.Contains("GeForce RTX 4080 (16 GB)", pending.TextOf("local-model-hardware"), StringComparison.Ordinal);

        // Header Engine menu: once preparation ends, Gemini is ready and effective; Local then loses its readiness, so
        // clicking it navigates to Engines.
        preparingGemini.Finish();
        rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        rig.Local.SetReady(false);
        rig.Settle();

        var menuOpen = RunAtSize(width, height, [
            .. rig.Sent.Select(Deliver),
            Click("engine-chip"),
            NoHorizontalOverflow(),
            ControlsFit("#engine-menu", ".menu-item"),
        ]);
        Assert.Equal("Gemini", menuOpen.TextOf("engine-name"));
        Assert.Equal("Cloud", menuOpen.TextOf("engine-kind"));
        Assert.False(menuOpen.IsHidden("engine-menu"));

        // Clicking an unready engine in the Engine menu navigates to Engines without posting choose-engine.
        var navToEngines = RunAtSize(width, height, [
            .. rig.Sent.Select(Deliver),
            Click("engine-chip"),
            Click("engine-menu-local"),
        ]);
        Assert.True(navToEngines.IsShown("engines-view"));
        Assert.Empty(Posts(navToEngines, "intent"));
    }

    [Fact]
    public void Engine_chip_menu_posts_choose_engine_when_target_engine_is_ready()
    {
        var gemini = new ScriptedGeminiEngine();
        using var rig = new AppRig(gemini: gemini);
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(40, "synthetic-key-only-for-tests-7Q2f"));
        rig.Settle();

        var chooseGemini = Run([.. rig.Sent.Select(Deliver), Click("engine-chip"), Click("engine-menu-gemini")]);
        var intent = Assert.Single(Posts(chooseGemini, "intent"));
        Assert.Equal("choose-engine", (string?)intent["name"]);
        Assert.Equal("gemini", (string?)intent["arguments"]!["engine"]);
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 560, ThemeChoice.Dark)]
    [InlineData(800, 560, ThemeChoice.Light)]
    public void Profiles_list_separate_toggle_empty_state_and_header_profile_menu_fit_without_overflow(
        int width, int height, ThemeChoice theme)
    {
        using var emptyRig = new AppRig();
        Assert.True(emptyRig.Settings.ChooseTheme(theme).IsSaved);
        emptyRig.PageLoaded();
        var emptyPage = RunAtSize(width, height, [
            Deliver(emptyRig.View.ToJsonString()),
            Click("nav-profiles"),
            NoHorizontalOverflow(),
            FullViewWidth("profiles-view"),
            WithinViewport("profiles-empty"),
        ]);
        Assert.False(emptyPage.IsHidden("profiles-empty"));
        Assert.True(emptyPage.IsHidden("profile-list"));

        using var rig = new AppRig();
        var p1 = rig.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "Casual Japanese callouts.").ProfileId!;
        var p2 = rig.Settings.CreateProfile("Study – Mandarin", Language.MandarinChinese, Language.English, "Technical terms consistent.").ProfileId!;
        Assert.True(rig.Settings.SelectProfile(p1).IsSaved);
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        rig.PageLoaded();
        rig.Settle();

        var listPage = RunAtSize(width, height, [
            Deliver(rig.View.ToJsonString()),
            Click("nav-profiles"),
            NoHorizontalOverflow(),
            FullViewWidth("profiles-view"),
            IconRendered("#profiles-view .icon"),
            Reveal("separate-incoming-toggle"),
        ]);
        Assert.Contains("Both directions", listPage.Dom, StringComparison.Ordinal);
        Assert.Contains("Casual Japanese callouts.", listPage.Dom, StringComparison.Ordinal);

        // Header Profile menu opens cleanly and switches profiles via select-profile.
        var menuPage = RunAtSize(width, height, [
            Deliver(rig.View.ToJsonString()),
            Click("profile-chip"),
            NoHorizontalOverflow(),
            ControlsFit("#profile-menu", ".menu-item"),
        ]);
        Assert.False(menuPage.IsHidden("profile-menu"));

        var switched = RunAtSize(width, height, [
            Deliver(rig.View.ToJsonString()),
            Click("profile-chip"),
            Click("profile-menu-item-1"),
        ]);
        var intent = Assert.Single(Posts(switched, "intent"));
        Assert.Equal("select-profile", (string?)intent["name"]);
        Assert.Equal(p2, (string?)intent["arguments"]!["id"]);
    }

    [Theory]
    [InlineData(800, 560)]
    [InlineData(800, 320)]
    public void Profile_dialogs_scope_scrim_keep_rail_and_live_transcript_unobstructed_restore_focus_on_escape_and_invalidate_on_content_change(
        int width, int height)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var p1 = rig.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "Original context").ProfileId!;
        Assert.True(rig.Settings.SelectProfile(p1).IsSaved);
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        rig.Hold();
        rig.Steps.EndRecognize("テスト");
        rig.Steps.EndTranslate("Visible beside open modal");
        rig.Steps.EndSynthesize();
        rig.Settle();

        var entry = rig.EntriesSent.Last().ToJsonString();
        var view = rig.View.ToJsonString();

        // Editor modal at 2,000 characters: Save profile is reachable, Escape closes & restores focus,
        // and #live-transcript-dock remains visible and unobstructed beside the panel-scoped scrim.
        var limitText = new string('a', 2000);
        var editorOpen = RunAtSize(width, height, [
            Deliver(view),
            Click("nav-profiles"),
            Deliver(entry),
            Click("edit-profile-0"),
            TypeIn("profile-context", limitText),
            NoHorizontalOverflow(),
            Reveal("save-profile"),
            WithinViewport("entry-1-translated"),
            height >= 560 ? ControlsFit(".rail", ".nav-item") : Reveal("nav-session"),
        ]);
        Assert.False(editorOpen.IsHidden("profile-editor"));
        Assert.Contains("2,000 / 2,000 characters", editorOpen.TextOf("profile-context-limit"), StringComparison.Ordinal);
        Assert.True(editorOpen.IsShown("entry-1-translated"));

        var editorEscaped = RunAtSize(width, height, [
            Deliver(view),
            Click("nav-profiles"),
            Click("edit-profile-0"),
            PressKey("profile-name", "Escape"),
        ]);
        Assert.True(editorEscaped.IsHidden("profile-editor"));
        Assert.Equal("edit-profile-0", editorEscaped.FocusedId);

        // Delete modal: Delete profile is reachable, Escape restores focus, and a view update changing
        // the profile's content (same ID, different context — e.g. import) invalidates #profile-delete.
        var deleteOpen = RunAtSize(width, height, [
            Deliver(view),
            Click("nav-profiles"),
            Deliver(entry),
            Click("delete-profile-0"),
            NoHorizontalOverflow(),
            Reveal("confirm-profile-deletion"),
            WithinViewport("entry-1-translated"),
        ]);
        Assert.False(deleteOpen.IsHidden("profile-delete"));
        Assert.True(deleteOpen.IsShown("entry-1-translated"));

        var deleteEscaped = RunAtSize(width, height, [
            Deliver(view),
            Click("nav-profiles"),
            Click("delete-profile-0"),
            PressKey("cancel-profile-deletion", "Escape"),
        ]);
        Assert.True(deleteEscaped.IsHidden("profile-delete"));
        // Delete… is in the row's ⋯ menu; the dialog gives focus back to that menu's button.
        Assert.Equal("profile-more-0", deleteEscaped.FocusedId);

        // Modify the profile's content under the same ID (as an import can replace it) and deliver the updated view.
        var targetId = rig.Settings.Current.Profiles[0].Id;
        Assert.True(rig.Settings.EditProfile(targetId, "Updated by import", Language.Japanese, Language.English, "Replaced by import").IsSaved);
        rig.Settle();
        var modifiedView = rig.View.ToJsonString();

        var invalidated = RunAtSize(width, height, [
            Deliver(view),
            Click("nav-profiles"),
            Click("delete-profile-0"),
            Deliver(modifiedView),
        ]);
        Assert.True(invalidated.IsHidden("profile-delete"));
    }

    [Fact]
    public async Task Blind_review_regressions_hold_for_chip_menus_dock_wrapping_and_single_active_dialog()
    {
        var gemini = new ScriptedGeminiEngine();
        using var rig = new AppRig(gemini: gemini);
        rig.MakeEverythingPresent();
        var longName = "InternationalTournamentVoiceChatForOverwatchAndTeamPractice";
        var p1 = rig.Settings.CreateProfile(longName, Language.Japanese, Language.English, "Practice").ProfileId!;
        for (var i = 0; i < 12; i++)
        {
            Assert.True(rig.Settings.CreateProfile($"Profile {i}", Language.English, Language.Japanese, "").IsSaved);
        }

        Assert.True(rig.Settings.SelectProfile(p1).IsSaved);
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(40, "synthetic-key-only-for-tests-7Q2f"));
        rig.Tap(KeyboardKey.F9);
        rig.Hold();
        rig.Steps.EndRecognize("テスト");
        rig.Steps.EndTranslate("Translation must not be covered by open menu");
        rig.Steps.EndSynthesize();
        rig.Settle();

        var view = rig.View.ToJsonString();
        var entry = rig.EntriesSent.Last().ToJsonString();

        // Finding 1 & 5 & 6: open Profile menu with 14 profiles & a long name; when translation arrives at 800x560,
        // the menu closes before acknowledgment so the translation is unobstructed and visible, and long names do not overflow.
        var menuThenEntry = RunAtSize(800, 560, [
            Deliver(view),
            Click("profile-chip"),
            NoHorizontalOverflow(),
            Deliver(entry),
            WithinViewport("entry-1-translated"),
        ]);
        Assert.True(menuThenEntry.IsHidden("profile-menu"));
        var ackIndex = menuThenEntry.AcknowledgmentIndex(1, (int)rig.Entry(1)["revision"]!);
        Assert.True(menuThenEntry.TranslationVisibleWhenPosted[ackIndex]);

        // Finding 2: at 800x560 with #live-transcript-dock open, Delete button on profile row wraps into hit-testable view.
        var dockProfiles = RunAtSize(800, 560, [
            Deliver(view),
            Click("nav-profiles"),
            Deliver(entry),
            NoHorizontalOverflow(),
            Reveal("profile-more-0"),
            Reveal("edit-profile-0"),
        ]);
        Assert.True(dockProfiles.IsShown("profile-more-0"));

        // Finding 3: opening Edit from header menu while Delete is open closes Delete and keeps one active dialog.
        var singleDialog = RunAtSize(1280, 800, [
            Deliver(view),
            Click("nav-profiles"),
            Click("delete-profile-0"),
            Click("profile-chip"),
            Click("profile-menu-edit"),
        ]);
        Assert.False(singleDialog.IsHidden("profile-editor"));
        Assert.True(singleDialog.IsHidden("profile-delete"));

        // Finding 8: while Gemini is preparing over an unready Local effective engine, Engine menu offers Keep selected.
        using var preparingGemini = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        await preparingGemini.Entered.WaitAsync(EventWait.Limit);
        rig.Settle();

        var keepFromMenu = Run([.. rig.Sent.Select(Deliver), Click("engine-chip"), Click("engine-menu-local")]);
        var keepIntent = Assert.Single(Posts(keepFromMenu, "intent"));
        Assert.Equal("choose-engine", (string?)keepIntent["name"]);
        Assert.Equal("local", (string?)keepIntent["arguments"]!["engine"]);
        preparingGemini.Finish();
    }

    [Theory]
    [InlineData(1280, 800, 30)]
    [InlineData(800, 560, 30)]
    [InlineData(680, 560, 30)]
    public void Header_chips_keep_height_and_line_height_tall_enough_for_descenders(
        int width, int height, double expectedChipHeight)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var profileId = rig.Settings.CreateProfile("Gaming / Typing", Language.English, Language.Japanese, "").ProfileId!;
        Assert.True(rig.Settings.SelectProfile(profileId).IsSaved);
        rig.PageLoaded();
        rig.Settle();

        var run = RunAtSize(width, height, [
            .. rig.Sent.Select(Deliver),
            NoHorizontalOverflow(),
            ControlsFit(".status", ".chip"),
            ReadStyle("#engine-chip", "height"),
            ReadStyle("#profile-chip", "height"),
            ReadStyle("#engine-name", "font-size"),
            ReadStyle("#engine-name", "line-height"),
            ReadStyle("#active-profile", "font-size"),
            ReadStyle("#active-profile", "line-height"),
        ]);

        Assert.Equal("Local engine", run.TextOf("engine-name"));
        Assert.Equal("Gaming / Typing", run.TextOf("active-profile"));
        Assert.Equal(expectedChipHeight, ParsePixels(run.Styles["#engine-chip height"]), precision: 1);
        Assert.Equal(expectedChipHeight, ParsePixels(run.Styles["#profile-chip height"]), precision: 1);

        var engineRatio = ParsePixels(run.Styles["#engine-name line-height"]) / ParsePixels(run.Styles["#engine-name font-size"]);
        var profileRatio = ParsePixels(run.Styles["#active-profile line-height"]) / ParsePixels(run.Styles["#active-profile font-size"]);
        Assert.True(engineRatio >= 1.3 - 0.01, $"#engine-name line-height ratio {engineRatio:F2} clips descenders.");
        Assert.True(profileRatio >= 1.3 - 0.01, $"#active-profile line-height ratio {profileRatio:F2} clips descenders.");
    }

    private static double ParsePixels(string cssValue)
    {
        Assert.EndsWith("px", cssValue, StringComparison.Ordinal);
        return double.Parse(cssValue[..^2], System.Globalization.CultureInfo.InvariantCulture);
    }

    private static IEnumerable<JsonObject> Posts(PageRun page, string type) =>
        page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(post => (string?)post["type"] == type);
}
