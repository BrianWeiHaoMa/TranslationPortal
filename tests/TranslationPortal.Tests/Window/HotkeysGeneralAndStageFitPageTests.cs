using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Headless Edge interaction, rollback, modal-lifecycle, contrast, and assembled stage-fit checks for Settings →
/// Hotkeys &amp; sounds, Settings → General (Appearance swatches, Recent conversation length stepper, panel-scoped
/// Import confirmation dialog), and every view of the assembled app (E1, G11, G12, G16, G18, G19, G21, G23, G24,
/// G30–G32, P7, R3, State: Settings, State: Export and import).
/// </summary>
public sealed partial class HotkeysGeneralAndStageFitPageTests : IDisposable
{
    private static readonly AudioFormat Mono16k = new(CapturedBlock.SampleRate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private static readonly string PageFolder = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "Page");
    private readonly ScratchFolder elsewhere = new();
    private readonly ScratchFolder otherPc = new();

    public void Dispose()
    {
        elsewhere.Dispose();
        otherPc.Dispose();
    }

    private static List<JsonObject> ParsedIntents(PageRun page) =>
        [.. page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == WindowMessages.IntentType)];

    [Fact]
    public void Hotkeys_and_sounds_match_layout_recording_conflict_and_mode_sound_polarity_with_rollback()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var loaded = app.Sent.Count;

        // Initial Hotkeys & sounds view: E1 note, no unbacked play icons, 5 mode sounds + Warning/Failure, switch ON when unsilenced.
        var initial = RunAtSize(1280, 800, [
            .. app.Sent.Select(Deliver),
            Click("nav-hotkeys"),
            NoHorizontalOverflow(),
            FullViewWidth("hotkeys-view"),
            IconRendered("#hotkeys-view .icon"),
            ControlsFit("#hotkeys-view", "button:not(:disabled)"),
        ]);
        Assert.Contains("runs as administrator", initial.Dom, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("i-play", SectionHtml(initial.Dom, "hotkeys-view"), StringComparison.Ordinal);
        Assert.Equal("false", initial.FieldValues["mode-sounds-silenced"]);
        Assert.True(HasAttribute(initial.Dom, "mode-sounds-switch", "aria-checked=\"true\""));
        Assert.Equal("Change", initial.TextOf("assign-push-to-talk-hotkey"));
        Assert.Equal("Assign", initial.TextOf("assign-off-hotkey"));

        // Recording: .is-recording on active box, Space/Enter swallowed on keydown and keyup, sibling controls disabled, Stop cancels.
        var askStart = Run([.. app.Sent.Select(Deliver), Click("nav-hotkeys"), Click("assign-off-hotkey")]);
        var assignIntent = Assert.Single(ParsedIntents(askStart));
        app.PageSays(assignIntent.ToJsonString());
        var recording = Run([
            .. app.Sent.Take(loaded).Select(Deliver),
            Click("nav-hotkeys"),
            Click("assign-off-hotkey"),
            .. app.Sent.Skip(loaded).Select(Deliver),
            PressKey("assign-off-hotkey", " "),
            PressKey("assign-off-hotkey", "Enter"),
        ]);
        Assert.DoesNotContain(recording.Posted, text => text.Contains("stand-in-key-passed", StringComparison.Ordinal));
        Assert.True(HasClass(recording.Dom, "off-hotkey-box", "is-recording"));
        Assert.True(recording.IsDisabled("assign-push-to-talk-hotkey"));
        Assert.True(recording.IsDisabled("assign-cancel-hotkey"));

        // Conflict refusal: keeps old key and marks the refused row's box and its own reason with .is-error, "not at the top of the card".
        PressForAssignment(app, KeyboardKey.F9);
        var conflict = Run([.. app.Sent.Select(Deliver), Click("nav-hotkeys")]);
        Assert.True(HasClass(conflict.Dom, "off-hotkey-refusal", "is-error"));
        Assert.True(HasClass(conflict.Dom, "off-hotkey-box", "is-error"));
        Assert.Equal("Not assigned", conflict.TextOf("off-hotkey-words"));

        // Mode-sounds visual switch polarity: clicking #mode-sounds-switch asks set-mode-sounds-silenced=true; refused save rolls back.
        var atRefused = app.Sent.Count;
        PageStep[] silenceSteps = [.. app.Sent.Select(Deliver), Click("nav-hotkeys"), Click("mode-sounds-switch")];
        var askingSilence = Run(silenceSteps);
        var silenceIntent = Assert.Single(ParsedIntents(askingSilence));
        Assert.Equal("set-mode-sounds-silenced", (string?)silenceIntent["name"]);
        Assert.Equal("true", (string?)silenceIntent["arguments"]!["value"]);
        Assert.True(HasAttribute(askingSilence.Dom, "mode-sounds-switch", "aria-checked=\"true\""));

        var pageSilenceId = (long)silenceIntent["id"]!;
        using (app.DenyCreatingSettingsFiles())
        {
            silenceIntent["id"] = 20;
            app.PageSays(silenceIntent.ToJsonString());
            app.Settle();
        }

        var silenceReplies = app.Sent.Skip(atRefused).Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        foreach (var reply in silenceReplies.Where(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == 20))
        {
            reply["id"] = pageSilenceId;
        }

        var refused = Run([.. silenceSteps, .. silenceReplies.Select(message => Deliver(message.ToJsonString()))]);
        Assert.Equal("false", refused.FieldValues["mode-sounds-silenced"]);
        Assert.True(HasAttribute(refused.Dom, "mode-sounds-switch", "aria-checked=\"true\""));
        Assert.False(refused.IsDisabled("mode-sounds-switch"));
        Assert.Contains("could not be saved", refused.TextOf("save-feedback"), StringComparison.Ordinal);

        // Accepted save flips visual switch to aria-checked="false" and silenced checkbox to "true".
        var atAccepted = app.Sent.Count;
        silenceIntent["id"] = 2;
        app.PageSays(silenceIntent.ToJsonString());
        var accepted = Run([.. app.Sent.Select(Deliver), Click("nav-hotkeys")]);
        Assert.Equal("true", accepted.FieldValues["mode-sounds-silenced"]);
        Assert.True(HasAttribute(accepted.Dom, "mode-sounds-switch", "aria-checked=\"false\""));
        Assert.True(app.Sent.Count > atAccepted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void General_selections_keep_keyboard_focus_across_a_save_and_respect_focus_moved_while_waiting(bool appearance)
    {
        using var app = new AppRig();
        app.PageLoaded();
        const string length = "recent-conversation-length";
        const string light = "theme-option-light";
        var target = appearance ? light : length;
        PageStep[] edit = [
            Deliver(app.View.ToJsonString()), Click("nav-general"),
            FocusId(appearance ? "theme-option-match-windows" : length),
            appearance ? PressKey("theme-option-match-windows", "ArrowRight") : ChooseOption(length, "9"),
        ];
        var pending = Run(edit);
        Assert.Equal(target, pending.FocusedId);
        Assert.False(pending.IsDisabled(target));
        var repeated = Run([.. edit, PressKey(target, appearance ? "ArrowRight" : " ")]);
        Assert.Single(ParsedIntents(repeated));
        Assert.DoesNotContain(repeated.Posted, text => text.Contains("stand-in-key-passed", StringComparison.Ordinal));
        var request = Assert.Single(ParsedIntents(pending));
        var before = app.Sent.Count;
        app.PageSays(request.ToJsonString());
        var replies = app.Sent.Skip(before).Select(Deliver).ToArray();
        var saved = Run([.. edit, .. replies]);
        Assert.Equal(target, saved.FocusedId);
        var next = Run([.. edit, .. replies, appearance ? PressKey(light, "ArrowRight") : ChooseOption(length, "10")]);
        Assert.Equal(2, ParsedIntents(next).Count());
        Assert.Equal(appearance ? "dark" : "10", (string?)ParsedIntents(next).Last()["arguments"]![appearance ? "theme" : "value"]);
        Assert.Equal("export-settings", Run([.. edit, FocusId("export-settings"), .. replies]).FocusedId);
    }

    [Theory]
    [InlineData(1, "recent-conversation-decrease", "0")]
    [InlineData(19, "recent-conversation-increase", "20")]
    public void Stepping_to_a_length_limit_leaves_focus_on_the_selector(int initial, string button, string limit)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetRecentConversationLength(initial).IsSaved);
        app.PageLoaded();
        PageStep[] step = [Deliver(app.View.ToJsonString()), Click("nav-general"), PressKey(button, " ")];
        var request = Assert.Single(ParsedIntents(Run(step)));
        var before = app.Sent.Count;
        app.PageSays(request.ToJsonString());
        var saved = Run([.. step, .. app.Sent.Skip(before).Select(Deliver)]);
        Assert.Equal(limit, saved.SelectedValues["recent-conversation-length"]);
        Assert.True(saved.IsDisabled(button));
        Assert.Equal("recent-conversation-length", saved.FocusedId);
    }

    [Fact]
    public void Appearance_swatches_and_recent_conversation_stepper_sync_and_roll_back_on_refused_save()
    {
        using var app = new AppRig(beforeStart: rig => rig.ColourMode.StartIn(isDark: true));
        app.PageLoaded();
        app.Settle();

        // ArrowRight on the radiogroup moves focus to Light and asks choose-theme=light.
        var arrowRun = Run([.. app.Sent.Select(Deliver), Click("nav-general"), FocusId("theme-option-match-windows"), PressKey("theme-option-match-windows", "ArrowRight")]);
        Assert.Equal("theme-option-light", arrowRun.FocusedId);
        Assert.Equal("light", (string?)Assert.Single(ParsedIntents(arrowRun))["arguments"]!["theme"]);

        // Swatch click asks choose-theme=light and stays at confirmed match-windows until view arrives.
        var atTheme = app.Sent.Count;
        PageStep[] pickLight = [.. app.Sent.Select(Deliver), Click("nav-general"), Click("theme-option-light")];
        var askingLight = Run(pickLight);
        var lightIntent = Assert.Single(ParsedIntents(askingLight));
        Assert.Equal("choose-theme", (string?)lightIntent["name"]);
        Assert.Equal("light", (string?)lightIntent["arguments"]!["theme"]);
        Assert.True(HasClass(askingLight.Dom, "theme-option-match-windows", "is-selected"));
        Assert.True(askingLight.IsDisabled("theme-option-light"));

        using (app.DenyCreatingSettingsFiles())
        {
            app.PageSays(lightIntent.ToJsonString());
            app.Settle();
        }

        var refusedLight = Run([.. pickLight, .. app.Sent.Skip(atTheme).Select(Deliver)]);
        Assert.True(HasClass(refusedLight.Dom, "theme-option-match-windows", "is-selected"));
        Assert.False(HasClass(refusedLight.Dom, "theme-option-light", "is-selected"));
        Assert.Equal("match-windows", refusedLight.SelectedValues["theme-choice"]);
        Assert.Contains("could not be saved", refusedLight.TextOf("save-feedback"), StringComparison.Ordinal);

        // Accepted swatch save switches both visual cards and native #theme-choice.
        lightIntent["id"] = 2;
        app.PageSays(lightIntent.ToJsonString());
        app.Settle();
        var savedLight = Run([.. app.Sent.Select(Deliver), Click("nav-general")]);
        Assert.True(HasClass(savedLight.Dom, "theme-option-light", "is-selected"));
        Assert.True(HasAttribute(savedLight.Dom, "theme-option-light", "aria-checked=\"true\""));
        Assert.Equal("light", savedLight.SelectedValues["theme-choice"]);

        // Stepper '+' after focusing #recent-conversation-length fires exactly one intent and rolls back on refusal.
        var atStep = app.Sent.Count;
        PageStep[] stepUp = [
            .. app.Sent.Select(Deliver),
            Click("nav-general"),
            FocusId("recent-conversation-length"),
            PointerClick("#recent-conversation-increase"),
        ];
        var askingStep = Run(stepUp);
        var stepIntent = Assert.Single(ParsedIntents(askingStep));
        Assert.Equal("set-recent-conversation-length", (string?)stepIntent["name"]);
        Assert.Equal("9", (string?)stepIntent["arguments"]!["value"]);
        Assert.Equal("8", askingStep.SelectedValues["recent-conversation-length"]);

        var pageStepId = (long)stepIntent["id"]!;
        using (app.DenyCreatingSettingsFiles())
        {
            stepIntent["id"] = 3;
            app.PageSays(stepIntent.ToJsonString());
            app.Settle();
        }

        var stepReplies = app.Sent.Skip(atStep).Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        foreach (var reply in stepReplies.Where(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == 3))
        {
            reply["id"] = pageStepId;
        }

        var refusedStep = Run([.. stepUp, .. stepReplies.Select(message => Deliver(message.ToJsonString()))]);
        Assert.Equal("8", refusedStep.SelectedValues["recent-conversation-length"]);
        Assert.False(refusedStep.IsDisabled("recent-conversation-increase"));
        Assert.Contains("could not be saved", refusedStep.TextOf("save-feedback"), StringComparison.Ordinal);
    }

    [Fact]
    public void Import_modal_scopes_to_general_page_scrolls_long_differences_handles_escape_intervening_save_and_blocks_stale_profile_edits_in_flight()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.CreateProfile("Existing Profile", Language.Japanese, Language.English, "Old context").IsSaved);
        app.PageLoaded();
        app.Settle();

        // Produce a live transcript entry so #live-transcript-dock is visible on General while the import modal is open.
        Assert.True((bool)app.PageAsks("translating", id: 50)["accepted"]!);
        app.Hold();
        app.Steps.EndRecognize("こんにちは");
        app.Steps.EndTranslate("Hello there.");
        app.Steps.EndSynthesize();
        app.Acknowledge(1, 3);
        app.Settle();

        // Export a file with many differences (15 added profiles + theme + length + hotkeys) to stress scrolling at 800x560.
        app.FileNaming.NamedFileToRead = ExportFrom(settings =>
        {
            for (var i = 1; i <= 15; i++)
            {
                Assert.True(settings.CreateProfile($"Imported Profile {i}", Language.English, Language.Japanese, $"Context {i}").IsSaved);
            }

            Assert.True(settings.ChooseTheme(ThemeChoice.Light).IsSaved);
            Assert.True(settings.SetRecentConversationLength(14).IsSaved);
            Assert.True(settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
            Assert.True(settings.AssignHotkey(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.KeypadEnter, HotkeyModifiers.Ctrl)).IsSaved);
        });

        var importAsk = Run([.. app.Sent.Select(Deliver), Click("nav-general"), Click("import-settings")]);
        var importIntent = Assert.Single(ParsedIntents(importAsk));
        var beforeImportReplies = app.Sent.Count;
        app.PageSays(importIntent.ToJsonString());
        app.Settle();
        var importReplies = app.Sent.Skip(beforeImportReplies).Select(Deliver).ToArray();

        // At 800x560 with #live-transcript-dock visible: #general-page is inert, .rail/.status/#live-transcript-dock stay unobstructed,
        // The comparison scrolls between the fixed title and actions, and both actions are hit-testable inside the viewport.
        var modalOpen = RunAtSize(800, 560, [
            .. app.Sent.Take(beforeImportReplies).Select(Deliver),
            Click("nav-general"),
            FitsWithoutClipping(".theme-choice-card .choice-title"),
            .. importReplies,
            NoHorizontalOverflow(),
            ScrollableContainerBounded("#import-pending .dialog-body", 300),
            ControlsFit(".rail", ".nav-item"),
            ControlsFit(".status", "button:not(:disabled)"),
            ControlsFit("#import-pending", "button:not(:disabled)"),
            WithinViewport("confirm-import"),
            WithinViewport("cancel-import"),
            WithinViewport("session-view"),
        ]);
        Assert.False(modalOpen.IsHidden("import-pending"));
        Assert.False(modalOpen.IsHidden("import-pending-scrim"));
        Assert.True(HasAttribute(modalOpen.Dom, "general-page", "inert"));
        Assert.Equal("cancel-import", modalOpen.FocusedId);

        // Escape inside #import-pending-scrim posts cancel-import (not just hiding the DOM).
        var escapeRun = Run([
            .. app.Sent.Take(beforeImportReplies).Select(Deliver),
            Click("nav-general"),
            .. importReplies,
            PressKey("cancel-import", "Escape"),
        ]);
        var cancelIntent = Assert.Single(ParsedIntents(escapeRun));
        Assert.Equal(SettingsImportIntents.CancelName, (string?)cancelIntent["name"]);

        // Leaving Profiles closes its editor. Returning during a confirmed import cannot reopen it or submit the stale draft.
        var inFlightRun = Run([
            .. app.Sent.Take(beforeImportReplies).Select(Deliver),
            Click("nav-profiles"),
            Click("edit-profile-0"),
            Click("nav-general"),
            .. importReplies,
            Click("confirm-import"),
            Click("nav-profiles"),
            Click("edit-profile-0"),
            Click("save-profile"),
        ]);
        Assert.True(inFlightRun.IsHidden("profile-editor"));
        Assert.True(inFlightRun.IsDisabled("edit-profile-0"));
        Assert.True(inFlightRun.IsDisabled("save-profile"));
        Assert.DoesNotContain(ParsedIntents(inFlightRun), intent => (string?)intent["name"] == "edit-profile");

        // Intervening save while import is waiting ends the pending import and shows the host's notice with .is-error.
        Assert.True(app.Settings.SetRecentConversationLength(4).IsSaved);
        app.Settle();
        var intervening = Run([Click("nav-general"), .. app.Sent.Select(Deliver)]);
        Assert.True(intervening.IsHidden("import-pending"));
        Assert.True(intervening.IsHidden("import-pending-scrim"));
        Assert.False(HasAttribute(intervening.Dom, "general-page", "inert"));
        Assert.True(HasClass(intervening.Dom, "file-feedback", "is-error"));
        Assert.Contains("settings changed", intervening.TextOf("file-feedback"), StringComparison.OrdinalIgnoreCase);

        // Unchanged backup import emits no new view: confirming must still unlock Profiles (#new-profile enabled).
        app.FileNaming.NamedFileToRead = ExportFrom(settings =>
        {
            Assert.True(settings.CreateProfile("Existing Profile", Language.Japanese, Language.English, "Old context").IsSaved);
            Assert.True(settings.SetRecentConversationLength(4).IsSaved);
        });
        var unchangedAsk = Run([Click("nav-general"), .. app.Sent.Select(Deliver), Click("import-settings")]);
        var unchangedRead = Assert.Single(ParsedIntents(unchangedAsk));
        var beforeUnchangedRead = app.Sent.Count;
        unchangedRead["id"] = 60;
        app.PageSays(unchangedRead.ToJsonString());
        app.Settle();
        var confirmUnchangedAsk = Run([Click("nav-general"), .. app.Sent.Select(Deliver), Click("confirm-import")]);
        var confirmUnchangedIntent = Assert.Single(ParsedIntents(confirmUnchangedAsk));
        var pageConfirmId = (long)confirmUnchangedIntent["id"]!;
        var beforeUnchangedConfirm = app.Sent.Count;
        confirmUnchangedIntent["id"] = 61;
        app.PageSays(confirmUnchangedIntent.ToJsonString());
        app.Settle();
        var confirmReplies = app.Sent.Skip(beforeUnchangedConfirm).Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        foreach (var reply in confirmReplies.Where(m => (string?)m["type"] == WindowMessages.AnswerType && (long)m["id"]! == 61))
        {
            reply["id"] = pageConfirmId;
        }

        var unlocked = Run([Click("nav-general"), .. app.Sent.Take(beforeUnchangedConfirm).Select(Deliver), Click("confirm-import"), Click("nav-profiles"), .. confirmReplies.Select(m => Deliver(m.ToJsonString()))]);
        Assert.False(unlocked.IsDisabled("new-profile"));
        Assert.True(beforeUnchangedRead > 0);
    }

    [Fact]
    public void Page_css_tokens_meet_wcag_contrast_for_text_and_operable_edges_in_both_themes()
    {
        var css = File.ReadAllText(Path.Combine(PageFolder, "page.css"));
        var themeSets = ThemeBlockRegex().Matches(css).Select(match => match.Value).ToList();
        Assert.Equal(2, themeSets.Count);

        string[] textTokens = ["--text", "--text-2", "--text-3", "--teal", "--violet", "--amber", "--red", "--green", "--blue"];
        string[] textSurfaces = ["--bg", "--surface", "--surface-2"];
        string[] edgeSurfaces = ["--bg", "--surface", "--surface-2", "--surface-3"];
        (string Ink, string Fill)[] inkPairs = [
            ("--teal-ink", "--teal-fill"),
            ("--violet-ink", "--violet-fill"),
            ("--amber-ink", "--amber-fill"),
            ("--red-ink", "--red-fill"),
            ("--green-ink", "--green-fill"),
        ];

        foreach (var (themeName, block) in new[] { ("dark", themeSets[0]), ("light", themeSets[1]) })
        {
            var tokens = ParseHexTokens(block);
            foreach (var surface in textSurfaces)
            {
                foreach (var text in textTokens)
                {
                    var ratio = ContrastRatio(tokens[text], tokens[surface]);
                    Assert.True(ratio >= 4.5, $"{themeName} {text} on {surface} is {ratio:F2}:1 (< 4.5:1)");
                }
            }

            Assert.True(ContrastRatio(tokens["--text"], tokens["--surface-3"]) >= 4.5, $"{themeName} --text on --surface-3 below 4.5:1");
            Assert.True(ContrastRatio(tokens["--text-2"], tokens["--rail"]) >= 4.5, $"{themeName} --text-2 on --rail below 4.5:1");

            foreach (var (ink, fill) in inkPairs)
            {
                var ratio = ContrastRatio(tokens[ink], tokens[fill]);
                Assert.True(ratio >= 4.5, $"{themeName} {ink} on {fill} is {ratio:F2}:1 (< 4.5:1)");
            }

            foreach (var surface in edgeSurfaces)
            {
                var ratio = ContrastRatio(tokens["--edge"], tokens[surface]);
                Assert.True(ratio >= 3.0, $"{themeName} --edge on {surface} is {ratio:F2}:1 (< 3.0:1)");
            }

            // A confirmation toast's green fill is its edge against the view's background.
            Assert.True(ContrastRatio(tokens["--green-fill"], tokens["--bg"]) >= 3.0, $"{themeName} --green-fill on --bg below 3:1");
        }
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 560, ThemeChoice.Dark)]
    [InlineData(800, 560, ThemeChoice.Light)]
    [InlineData(627, 480, ThemeChoice.Dark)]
    [InlineData(800, 320, ThemeChoice.Dark)]
    public void Assembled_stage_views_fit_without_horizontal_overflow_across_sizes_and_themes(
        int width, int height, ThemeChoice theme)
    {
        var gemini30 = new ScriptedEngine(EngineName.Gemini) { VoiceCount = 30 };
        gemini30.SetReady(true);
        using var app = new AppRig(gemini: gemini30);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        Assert.True(app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "Gaming callout context.").IsSaved);
        app.PageLoaded();
        app.WaitForView(view => (string?)view["voices"]!["engine"] == "gemini");
        app.Settle();

        // Trigger a hotkey conflict so Hotkeys & sounds is checked with .is-error visible.
        Assert.True(Assign(app, "off", id: 10));
        PressForAssignment(app, KeyboardKey.F9);

        // Prepare a multi-difference pending import so General is checked both normally and with #import-pending open.
        app.FileNaming.NamedFileToRead = ExportFrom(settings =>
        {
            for (var i = 1; i <= 10; i++)
            {
                Assert.True(settings.CreateProfile($"Imported {i}", Language.English, Language.Japanese, $"Ctx {i}").IsSaved);
            }

            Assert.True(settings.ChooseTheme(theme == ThemeChoice.Dark ? ThemeChoice.Light : ThemeChoice.Dark).IsSaved);
        });
        var importAsk = Run([.. app.Sent.Select(Deliver), Click("nav-general"), Click("import-settings")]);
        var importIntent = Assert.Single(ParsedIntents(importAsk));
        var beforeImport = app.Sent.Count;
        app.PageSays(importIntent.ToJsonString());
        app.Settle();
        var importReplies = app.Sent.Skip(beforeImport).Select(Deliver).ToArray();

        List<PageStep> sweep = [
            .. app.Sent.Take(beforeImport).Select(Deliver),
            // Session
            NoHorizontalOverflow(),
            // Profiles list, editor modal, delete modal
            Click("nav-profiles"), NoHorizontalOverflow(),
            Click("edit-profile-0"), NoHorizontalOverflow(), Reveal("save-profile"), WithinViewport("save-profile"),
            Click("cancel-profile-edit"),
            Click("delete-profile-0"), NoHorizontalOverflow(), Reveal("confirm-profile-deletion"), WithinViewport("confirm-profile-deletion"),
            Click("cancel-profile-deletion"),
            // Engines & Audio
            Click("nav-engines"), NoHorizontalOverflow(), Reveal("gemini-key"), WithinViewport("gemini-key"),
            Click("nav-audio-devices"), NoHorizontalOverflow(), Reveal("headphone-test"), WithinViewport("headphone-test"),
            // All five Settings tabs
            Click("nav-outgoing"), NoHorizontalOverflow(),
            Click("nav-incoming"), NoHorizontalOverflow(),
            Click("nav-hotkeys"), NoHorizontalOverflow(), Reveal("mode-sounds-switch"), WithinViewport("mode-sounds-switch"),
            Click("nav-voices"), NoHorizontalOverflow(), ScrollableContainerBounded("#voices-view .voice-list", 230),
            Click("nav-general"), NoHorizontalOverflow(), Reveal("export-settings"), WithinViewport("export-settings"),
            // Import confirmation modal
            .. importReplies,
            NoHorizontalOverflow(),
            WithinViewport("confirm-import"),
            WithinViewport("cancel-import"),
        ];

        var page = RunAtSize(width, height, [.. sweep]);
        Assert.False(page.IsHidden("import-pending"));
        Assert.False(page.IsHidden("off-hotkey-refusal"));
    }

    private string ExportFrom(Action<SettingsStore> change)
    {
        var source = SettingsStore.Open(otherPc.Path);
        change(source);
        var file = elsewhere.File("stage-import.tpsettings");
        Assert.True(source.Export(file).IsSaved);
        return file;
    }

    private static string SectionHtml(string dom, string id)
    {
        var start = dom.IndexOf($"id=\"{id}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"Missing #{id}");
        var end = dom.IndexOf("data-panel=\"voices-view\"", start, StringComparison.Ordinal);
        return end > start ? dom[start..end] : dom[start..];
    }

    private static bool HasClass(string dom, string id, string className)
    {
        var tag = Regex.Match(dom, $"<\\w+[^>]*\\bid=\"{Regex.Escape(id)}\"[^>]*>");
        Assert.True(tag.Success, $"Missing #{id}");
        var cls = Regex.Match(tag.Value, "\\bclass=\"([^\"]*)\"");
        return cls.Success && cls.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(className, StringComparer.Ordinal);
    }

    private static bool HasAttribute(string dom, string id, string snippet)
    {
        var tag = Regex.Match(dom, $"<\\w+[^>]*\\bid=\"{Regex.Escape(id)}\"[^>]*>");
        Assert.True(tag.Success, $"Missing #{id}");
        return tag.Value.Contains(snippet, StringComparison.Ordinal);
    }

    private static Dictionary<string, (int R, int G, int B)> ParseHexTokens(string block)
    {
        var result = new Dictionary<string, (int, int, int)>(StringComparer.Ordinal);
        foreach (Match match in HexTokenRegex().Matches(block))
        {
            var hex = match.Groups[2].Value;
            if (hex.Length == 6)
            {
                result[match.Groups[1].Value] = (
                    int.Parse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    int.Parse(hex[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    int.Parse(hex[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            }
        }

        return result;
    }

    private static double ContrastRatio((int R, int G, int B) first, (int R, int G, int B) second)
    {
        var l1 = RelativeLuminance(first);
        var l2 = RelativeLuminance(second);
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance((int R, int G, int B) rgb)
    {
        static double Linear(int channel)
        {
            var c = channel / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linear(rgb.R)) + (0.7152 * Linear(rgb.G)) + (0.0722 * Linear(rgb.B));
    }

    [GeneratedRegex(@":root(\[data-theme=""light""\])? \{[^}]*\}")]
    private static partial Regex ThemeBlockRegex();

    [GeneratedRegex(@"(--[\w-]+):\s*#([0-9a-fA-F]{6})\b")]
    private static partial Regex HexTokenRegex();
}
