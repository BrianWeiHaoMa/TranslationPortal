using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The profile editor opened over whichever view is current (G16): from the header's Profile chip it covers only the
/// view's content, focus goes back to the chip however it ends, and mid-call its context box is in view with the caret
/// after its text. The live transcript stays uncovered beside or below it, resting at one entry below it and growing for
/// a voiced text being revealed, so every voiced text is on screen when acknowledged (G18). Through the page's files in
/// headless Edge, the composed app supplying the view.
/// </summary>
public sealed class ProfileEditorOverViewPageTests
{
    private const string Context = "We are playing Apex Legends. I speak casual Japanese.";

    [Theory]
    [InlineData("nav-session", true)]
    [InlineData("nav-settings", true)]
    [InlineData("nav-audio-devices", false)]
    public void Edit_from_the_chip_opens_the_editor_over_the_current_view(string view, bool translating)
    {
        var page = RunAtCssViewport(800, 580, [
            .. App(translating: translating), Click(view), Click("profile-chip"), Click("profile-menu-edit"),
            Inspect(new { Action = "editor-over", View = view }),
            Inspect(new { Action = "caret", AtContextEnd = translating }),
        ], Inspection);
        Assert.Equal(translating ? "profile-context" : "profile-name", page.FocusedId);
        Assert.Empty(Intents(page));
    }

    [Theory]
    [InlineData("new-profile", null)]
    [InlineData("duplicate-profile-0", null)]
    [InlineData("edit-profile-0", "profile-context")]
    public void Only_an_edit_mid_call_starts_in_the_context_box(string opener, string? focus)
    {
        var page = RunAtCssViewport(800, 580, [.. App(translating: true), Click("nav-profiles"), Click(opener)], Inspection);
        Assert.Equal(focus ?? "profile-name", page.FocusedId);
    }

    [Theory]
    [InlineData("nav-session", "cancel")]
    [InlineData("nav-session", "escape")]
    [InlineData("nav-session", "save")]
    [InlineData("nav-settings", "cancel")]
    [InlineData("nav-settings", "escape")]
    [InlineData("nav-settings", "save")]
    [InlineData("nav-profiles", "cancel")]
    [InlineData("nav-profiles", "save")]
    public void Focus_returns_to_the_chip_or_row_however_the_editor_ends(string view, string end)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, Context).IsSaved);
        app.PageLoaded();
        app.Settle();
        var fromRow = view == "nav-profiles";
        PageStep[] opener = fromRow ? [Click("edit-profile-0")] : [Click("profile-chip"), Click("profile-menu-edit")];
        PageStep[] open = [.. app.Sent.Select(Deliver), Click(view), .. opener];
        PageStep[] ending = end switch
        {
            "cancel" => [Click("cancel-profile-edit")],
            "escape" => [PressKey("profile-name", "Escape")],
            _ => [TypeIn("profile-name", "Apex renamed"), Click("save-profile")],
        };
        PageStep[] stayed = [Inspect(new { Action = "view-current", View = view })];
        var ended = RunAtCssViewport(800, 580, [.. open, .. ending, .. end == "save" ? [] : stayed], Inspection);
        if (end == "save")
        {
            var at = app.Sent.Count;
            app.PageSays(Assert.Single(Intents(ended), intent => (string?)JsonNode.Parse(intent)!["name"] == "edit-profile"));
            app.Settle();
            var replies = app.Sent.Skip(at).Select(text => (string?)JsonNode.Parse(text)!["type"]).ToList();
            // The real order: the host's updated view comes before the save's answer.
            Assert.True(replies.IndexOf("view") >= 0 && replies.IndexOf("view") < replies.IndexOf("answer"), string.Join(", ", replies));
            ended = RunAtCssViewport(800, 580, [.. open, .. ending, .. app.Sent.Skip(at).Select(Deliver), .. stayed], Inspection);
            Assert.Contains(app.Settings.Current.Profiles, profile => profile.Name == "Apex renamed");
        }

        Assert.True(ended.IsHidden("profile-editor"));
        Assert.Equal(fromRow ? "edit-profile-0" : "profile-chip", ended.FocusedId);
    }

    [Theory]
    [InlineData("nav-session", "translated", 800, 580)]
    [InlineData("nav-session", "same-language", 800, 580)]
    [InlineData("nav-session", "test", 800, 580)]
    [InlineData("nav-session", "multi-line", 800, 580)]
    [InlineData("nav-settings", "translated", 800, 580)]
    [InlineData("nav-settings", "same-language", 800, 580)]
    [InlineData("nav-settings", "test", 800, 580)]
    [InlineData("nav-settings", "multi-line", 800, 580)]
    [InlineData("nav-settings", "multi-line", 800, 440)]
    [InlineData("nav-session", "multi-line", 1280, 800)]
    public void A_voiced_text_is_on_screen_when_acknowledged_while_the_editor_is_open(string view, string kind, int width, int height)
    {
        var test = kind == "test";
        var sameLanguage = kind == "same-language";
        var translated = kind == "multi-line"
            ? string.Join("\n", Enumerable.Range(1, 5).Select(n => $"Line {n}: hold the ridge until we regroup."))
            : "Two enemies on the right, watch out";
        var page = RunAtCssViewport(width, height, [
            .. App(translating: !test, headphoneTest: test), Click(view), Click("profile-chip"), Click("profile-menu-edit"),
            Deliver(Entry(1, 1, test, sameLanguage)),
            Deliver(Entry(1, 2, test, sameLanguage, "右に敵が二人いる", sameLanguage ? null : translated)),
            Inspect(new { Action = "dock-controls" }),
            Deliver(Entry(1, 3, test, sameLanguage, "右に敵が二人いる", sameLanguage ? null : translated, TimeSpan.FromMilliseconds(800))),
            Inspect(new { Action = "editor-over", View = view }),
            Deliver(Entry(1, 4, test, sameLanguage, "右に敵が二人いる", sameLanguage ? null : translated, TimeSpan.FromMilliseconds(800), UtteranceOutcome.Voiced)),
            Inspect(new { Action = "dock-rests", Strip = width < 1100 }),
        ], Inspection);

        foreach (var revision in new[] { 2, 3 })
        {
            var ack = page.AcknowledgmentIndex(1, revision);
            Assert.True(sameLanguage ? page.RecognitionVisibleWhenPosted[ack] : page.TranslationVisibleWhenPosted[ack],
                $"Revision {revision} was acknowledged with its voiced text off screen.");
        }
    }

    [Theory]
    [InlineData("nav-session")]
    [InlineData("nav-settings")]
    public void A_scroll_held_voiced_text_shows_whole_in_the_pinned_strip_below_the_editor(string view)
    {
        var lines = string.Join("\n", Enumerable.Range(1, 4).Select(n => $"Line {n}: keep the corridor clear."));
        var page = RunAtCssViewport(800, 580, [
            .. App(translating: true),
            .. Enumerable.Range(1, 12).Select(number => Deliver(Entry(number, 4, false, false, $"{number}番目の発話です", $"This is utterance number {number}",
                TimeSpan.FromMilliseconds(900), UtteranceOutcome.Voiced))),
            Click(view), Click("profile-chip"), Click("profile-menu-edit"),
            Deliver(Entry(13, 1, false, false)),
            Inspect(new { Action = "scroll-top" }),
            Deliver(Entry(13, 2, false, false, "短い発話", lines)),
            Inspect(new { Action = "pinned", Number = 13 }),
        ], Inspection);
        Assert.True(page.TranslationVisibleWhenPosted[page.AcknowledgmentIndex(13, 2)], "The pinned voiced text was clipped under the editor.");
    }

    [Theory]
    [InlineData("chip")]
    [InlineData("row")]
    public void At_the_smallest_window_mid_call_the_context_box_shows_without_scrolling(string from)
    {
        PageStep[] open = from == "chip"
            ? [Click("nav-session"), Click("profile-chip"), Click("profile-menu-edit")]
            : [Click("nav-profiles"), Click("edit-profile-0")];
        RunAtCssViewport(800, 580, [
            .. App(translating: true), Deliver(Entry(1, 4, false, false, "右に敵が二人いる", "Two enemies on the right", TimeSpan.FromMilliseconds(800),
                UtteranceOutcome.Voiced)), .. open,
            Inspect(new { Action = "context-in-view" }), Inspect(new { Action = "dock-rests", Strip = true }), Inspect(new { Action = "name-row" }),
        ], Inspection);
    }

    [Fact]
    public void In_a_short_window_the_dock_stays_below_before_during_and_after_profile_dialogs()
    {
        var page = RunAtCssViewport(800, 440, [
            // Settings' tabs leave its workspace shorter than Profiles'.
            .. App(translating: true), Click("nav-settings"),
            Inspect(new { Action = "dock-below" }),
            Click("profile-chip"), Click("profile-menu-edit"), Inspect(new { Action = "dock-below" }),
            Inspect(new { Action = "actions", Dialog = "profile-editor" }),
            PressKey("profile-context", "Escape"), Inspect(new { Action = "dock-below" }),
            Click("nav-profiles"), Click("delete-profile-0"), Inspect(new { Action = "dock-below" }), Inspect(new { Action = "actions", Dialog = "profile-delete" }),
            Click("cancel-profile-deletion"), Inspect(new { Action = "dock-below" }),
            Click("nav-general"), Deliver(SettingsImportMessages.State(new("backup.tpsettings", [new("Profiles", "Profile 1", "Not on this PC", "Added, Japanese to English")], Notice: null))),
            Inspect(new { Action = "dock-below" }), Inspect(new { Action = "actions", Dialog = "import-pending" }),
        ], Inspection);
        Assert.Empty(Intents(page));
    }

    [Fact]
    public void Edit_from_the_chip_over_the_same_open_edit_takes_its_focus_and_caret()
    {
        var page = RunAtCssViewport(800, 580, [
            .. App(translating: true), Click("nav-profiles"), Click("edit-profile-0"), Inspect(new { Action = "caret-to-start" }),
            Click("profile-chip"), Click("profile-menu-edit"), Inspect(new { Action = "caret", AtContextEnd = true }),
            PressKey("profile-context", "Escape"),
        ], Inspection);
        Assert.Equal("profile-chip", page.FocusedId);
    }

    [Fact]
    public void An_import_comparison_arriving_late_ends_the_profile_editor_opened_meanwhile()
    {
        var page = RunAtCssViewport(800, 580, [
            .. App(translating: false), Click("nav-general"), Click("profile-chip"), Click("profile-menu-edit"),
            Deliver(SettingsImportMessages.State(new("backup.tpsettings", [new("Profiles", "Profile 1", "Not on this PC", "Added, Japanese to English")], Notice: null))),
            Inspect(new { Action = "actions", Dialog = "import-pending" }),
        ], Inspection);
        Assert.True(page.IsHidden("profile-editor"));
    }

    [Theory]
    [InlineData(667, 401)]
    [InlineData(1000, 700)]
    public void A_push_to_talk_hold_moves_neither_the_dock_nor_Save_profile(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        app.Settle();
        var beforeHold = app.Sent.Count;
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(100));
        var held = app.Sent.Count;
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();
        var page = RunInFrame(width, height, [
            .. app.Sent.Take(beforeHold).Select(Deliver), Click("profile-chip"), Click("profile-menu-edit"),
            Inspect(new { Action = "dock-below" }), Inspect(new { Action = "keep-save" }),
            .. app.Sent.Skip(beforeHold).Take(held - beforeHold).Select(Deliver),
            Inspect(new { Action = "meter-shown" }), Inspect(new { Action = "dock-below" }), Inspect(new { Action = "keep-save" }),
            .. app.Sent.Skip(held).Select(Deliver),
            Inspect(new { Action = "dock-below" }), Inspect(new { Action = "keep-save" }),
        ], Inspection);
        Assert.False(page.IsHidden("profile-editor"));
    }

    [Fact]
    public void The_chip_cannot_open_the_editor_over_an_import_comparison()
    {
        var page = RunAtCssViewport(800, 580, [
            .. App(translating: false), Click("nav-general"),
            Deliver(SettingsImportMessages.State(new("backup.tpsettings", [new("Profiles", "Profile 1", "Not on this PC", "Added, Japanese to English")], Notice: null))),
            Click("profile-chip"),
        ], Inspection);
        Assert.True(page.IsDisabled("profile-menu-edit"));
        Assert.True(page.IsHidden("profile-editor"));
    }

    private static PageStep[] App(bool translating, bool headphoneTest = false)
    {
        using var app = new AppRig(withCable: !headphoneTest);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, Context).IsSaved);
        app.PageLoaded();
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        }

        if (headphoneTest)
        {
            Assert.True((bool)app.PageAsks(901, "start-headphone-test")["accepted"]!);
        }

        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    private static string Entry(int number, int revision, bool test, bool sameLanguage, string? recognized = null, string? translated = null,
        TimeSpan? delay = null, UtteranceOutcome? outcome = null) => WindowMessages.Entry(new TranscriptEntry(
        number, revision, Direction.Outgoing, recognized, translated, outcome, null, delay, test,
        RecognizedLanguage: sameLanguage ? Language.English : Language.Japanese, TranslatedLanguage: Language.English));

    private static List<string> Intents(PageRun page) =>
        [.. page.Posted.Where(message => (string?)JsonNode.Parse(message)!["type"] == "intent")];

    private const string Inspection = """
        const byId = id => document.getElementById(id);
        const rect = element => element.getBoundingClientRect();

        function check(condition, message) {
          if (!condition) throw new Error(message);
        }

        function hit(element) {
          const box = rect(element);
          return element.contains(document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2));
        }

        function dockPlace() {
          const dock = byId('live-transcript-dock');
          const content = rect(document.querySelector('.view-content'));
          if (!isRenderedVisible(dock)) return 'none';
          return rect(dock).left >= content.right - 1 ? 'beside' : rect(dock).top >= content.bottom - 1 ? 'strip' : 'over';
        }

        function inspectPage(expected) {
          switch (expected.Action) {
            case 'editor-over': {
              const nav = byId(expected.View);
              check(isRenderedVisible(byId('profile-editor')), 'The editor is not open');
              check(nav.getAttribute('aria-current') === 'page', expected.View + ' is no longer the current view');
              check(byId('profiles-view').hidden, 'The editor switched to Profiles');
              check(hit(byId('profile-chip')) && hit(byId('nav-session')), 'The editor covers the header or the rail');
              break;
            }
            case 'view-current':
              check(byId(expected.View).getAttribute('aria-current') === 'page', expected.View + ' is no longer the current view');
              break;
            case 'caret': {
              const context = byId('profile-context');
              if (expected.AtContextEnd) {
                check(document.activeElement === context && context.value.length > 0 &&
                  context.selectionStart === context.value.length && context.selectionEnd === context.value.length,
                  'The caret is not after the context: ' + context.selectionStart + '/' + context.value.length);
              } else {
                check(document.activeElement === byId('profile-name'), 'The name is not focused');
              }
              break;
            }
            case 'dock-controls': {
              check(dockPlace() !== 'none' && dockPlace() !== 'over', 'The transcript is not beside or below the dialog: ' + dockPlace());
              // Cancel speech shows only while the host says a cancel can act; Copy stands in the dock's header either way.
              const controls = [byId('cancel'), byId('headphone-test-switch'), byId('copy-transcript')].filter(isRenderedVisible);
              check(controls.length > 0, 'The dock shows no control');
              for (const control of controls) {
                check(hit(control) && !control.closest('[inert]'), '#' + control.id + ' in the dock is covered or inert');
              }
              break;
            }
            case 'dock-rests': {
              const place = dockPlace();
              check(place === (expected.Strip ? 'strip' : 'beside'), 'The dock is ' + place);
              if (expected.Strip) {
                const height = rect(byId('live-transcript-dock')).height;
                check(height >= 72 && height <= 90, 'The dock under the dialog does not rest at one entry: ' + height);
              }
              break;
            }
            case 'dock-below':
              check(dockPlace() === 'strip', 'The dock is ' + dockPlace() + ', not below the view');
              break;
            case 'actions': {
              const dialog = byId(expected.Dialog);
              check(isRenderedVisible(dialog), '#' + expected.Dialog + ' is not open');
              const title = byId(dialog.getAttribute('aria-labelledby'));
              check(window.standInTextVisible(title), '#' + expected.Dialog + ' title is clipped');
              for (const button of dialog.querySelectorAll('.dialog-actions .btn')) {
                check(hit(button), '#' + button.id + ' cannot be hit');
              }
              break;
            }
            case 'context-in-view': {
              const body = byId('profile-editor').querySelector('.dialog-body');
              const context = rect(byId('profile-context'));
              const shown = Math.min(context.bottom, rect(body).bottom) - Math.max(context.top, rect(body).top);
              check(body.scrollTop === 0, 'The dialog opened scrolled');
              check(shown >= 40, 'The context box shows ' + shown + ' px without scrolling');
              inspectPage({ Action: 'actions', Dialog: 'profile-editor' });
              break;
            }
            case 'name-row': {
              // The name has a row of its own, so a long one shows whole; the two languages share the row below it.
              const [nameBox, yours, theirs] = ['profile-name', 'profile-user-language', 'profile-call-language'].map(id => rect(byId(id)));
              check(nameBox.bottom <= yours.top && Math.abs(yours.top - theirs.top) < 1,
                'The name is not above one row of languages: ' + [nameBox.top, yours.top, theirs.top].join(', '));
              // The same-language note shares the context hint's place rather than taking a row of its own.
              check(Math.abs(rect(byId('profile-language-note')).top - rect(byId('profile-context-hint')).top) < 1,
                'The language note takes a row of its own');
              break;
            }
            case 'keep-save': {
              const save = byId('save-profile');
              const box = rect(save);
              if (window.savedSave) {
                check(Math.abs(box.top - window.savedSave.top) < 1 && Math.abs(box.left - window.savedSave.left) < 1,
                  'Save profile moved from ' + JSON.stringify(window.savedSave) + ' to ' + JSON.stringify(box));
              }
              window.savedSave = { top: box.top, left: box.left };
              check(hit(save), 'Save profile cannot be hit');
              break;
            }
            case 'meter-shown':
              check(isRenderedVisible(byId('session-microphone-level')), 'The capture meter is not shown');
              break;
            case 'caret-to-start':
              byId('profile-context').setSelectionRange(0, 0);
              break;
            case 'scroll-top': {
              const list = byId('transcript');
              list.scrollTop = 0;
              list.dispatchEvent(new Event('scroll'));
              break;
            }
            case 'pinned':
              check(isRenderedVisible(byId('transcript-pinned')), 'No pinned strip');
              check(window.standInTextVisible(byId('pinned-entry-' + expected.Number + '-translated')), 'The pinned voiced text is clipped');
              break;
            default: throw new Error('Unknown inspection ' + expected.Action);
          }
        }
        """;
}
