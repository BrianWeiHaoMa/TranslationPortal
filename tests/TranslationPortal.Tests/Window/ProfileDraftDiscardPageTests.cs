using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A changed profile draft is never dropped unasked: in New, Edit and Duplicate profile, Escape, a rail click, the header
/// menu's Manage profiles and its Edit for another profile, and a button to another view each ask "Discard changes?"
/// in the editor, Keep editing focused first. Keep editing leaves the text, the view and the editor as they were and
/// focus in the field; Discard then does what was asked, whole. A draft equal to what the editor opened with closes at
/// once, and the editor's own Cancel and its scrim behave as before. Through the page's files in headless Edge.
/// </summary>
public sealed class ProfileDraftDiscardPageTests
{
    private const string Typed = "We are playing on the north map tonight.";

    [Fact]
    public void Escape_asks_Escape_again_keeps_editing_and_only_Discard_drops_the_text()
    {
        using var app = OneProfile(out _);
        PageStep[] edited = [.. app.Sent.Select(Deliver), Click("profile-chip"), Click("profile-menu-edit"), FocusId("profile-context"),
            TypeIn("profile-context", Typed)];

        var kept = RunAtCssViewport(1280, 800, [
            .. edited, PressKey("profile-context", "Escape"), Asking(), PressKey("keep-profile-draft", "Escape"),
            Editing("profile-context", Typed), PressKey("profile-context", "Escape"), Asking(), Click("keep-profile-draft"),
            Editing("profile-context", Typed),
        ], Inspection);
        Assert.True(Current(kept, "nav-session"));

        var dropped = RunAtCssViewport(1280, 800, [.. edited, PressKey("profile-context", "Escape"), Asking(), Click("discard-profile-draft")], Inspection);
        Assert.True(dropped.IsHidden("profile-editor"));
        Assert.Equal("profile-chip", dropped.FocusedId);
        Assert.Empty(Intents(dropped));
    }

    [Theory]
    [InlineData("#nav-profiles", "profiles-view")]
    [InlineData("#nav-audio-devices", "audio-devices-view")]
    public void A_rail_click_asks_Keep_editing_leaves_the_view_and_Discard_opens_it(string rail, string panel)
    {
        using var app = OneProfile(out _);
        PageStep[] asked = [.. app.Sent.Select(Deliver), Click("profile-chip"), Click("profile-menu-edit"), FocusId("profile-context"),
            TypeIn("profile-context", Typed), PointerClick(rail), Asking()];

        var kept = RunAtCssViewport(1280, 800, [.. asked, PointerClick("#keep-profile-draft"), Editing("profile-context", Typed)], Inspection);
        Assert.True(Current(kept, "nav-session"));
        Assert.True(kept.IsHidden(panel));

        var left = RunAtCssViewport(1280, 800, [.. asked, PointerClick("#discard-profile-draft")], Inspection);
        Assert.True(left.IsHidden("profile-editor"));
        Assert.True(left.IsShown(panel));
    }

    [Fact]
    public void Manage_profiles_from_the_header_menu_asks_and_Discard_opens_Profiles_with_its_panel_focused()
    {
        using var app = OneProfile(out _);
        PageStep[] asked = [.. app.Sent.Select(Deliver), Click("profile-chip"), Click("profile-menu-edit"), TypeIn("profile-name", "Renamed"),
            Click("profile-chip"), Click("profile-menu-manage"), Asking()];

        var kept = RunAtCssViewport(1280, 800, [.. asked, Click("keep-profile-draft"), Editing("profile-name", "Renamed")], Inspection);
        Assert.True(Current(kept, "nav-session"));

        var left = RunAtCssViewport(1280, 800, [.. asked, Click("discard-profile-draft")], Inspection);
        Assert.True(left.IsHidden("profile-editor"));
        Assert.True(left.IsShown("profiles-view"));
        Assert.Equal("profiles-view", left.FocusedId);
    }

    [Fact]
    public void Edit_for_another_profile_asks_and_Discard_fills_the_editor_with_that_profile()
    {
        using var app = new AppRig();
        var first = app.Settings.CreateProfile("First", Language.Japanese, Language.English, "").ProfileId!;
        app.Settings.CreateProfile("Second", Language.Japanese, Language.English, "Second's context.");
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.PageLoaded();
        PageStep[] asked = [.. app.Sent.Select(Deliver), Click("nav-profiles"), Click("edit-profile-1"), FocusId("profile-context"), TypeIn("profile-context", Typed),
            Click("profile-chip"), Click("profile-menu-edit"), Asking()];

        var kept = RunAtCssViewport(1280, 800, [.. asked, Click("keep-profile-draft"), Editing("profile-context", Typed)], Inspection);
        Assert.Equal("Second", kept.FieldValues["profile-name"]);

        var replaced = RunAtCssViewport(1280, 800, [.. asked, Click("discard-profile-draft")], Inspection);
        Assert.False(replaced.IsHidden("profile-editor"));
        Assert.Equal("First", replaced.FieldValues["profile-name"]);
    }

    [Fact]
    public void A_button_to_another_view_asks_and_Discard_runs_its_whole_act()
    {
        using var app = OneProfile(out _);
        PageStep[] asked = [.. app.Sent.Select(Deliver), Click("nav-profiles"), Click("edit-profile-0"), FocusId("profile-context"),
            TypeIn("profile-context", Typed), PointerClick("#dock-open-session"), Asking()];

        var kept = RunAtCssViewport(1280, 800, [.. asked, Click("keep-profile-draft"), Editing("profile-context", Typed)], Inspection);
        Assert.True(Current(kept, "nav-profiles"));

        var left = RunAtCssViewport(1280, 800, [.. asked, Click("discard-profile-draft")], Inspection);
        Assert.True(left.IsHidden("profile-editor"));
        Assert.True(left.IsShown("session-view"));
    }

    [Fact]
    public void A_banner_button_to_its_fixing_view_waits_and_Discard_opens_that_view()
    {
        using var app = new AppRig();
        var first = app.Settings.CreateProfile("First", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.PageLoaded();
        // Translating refused for what is missing: a banner leads to the view that fixes it.
        app.Tap(KeyboardKey.F9);
        app.Settle();
        PageStep[] asked = [.. app.Sent.Select(Deliver), Click("profile-chip"), Click("profile-menu-edit"), FocusId("profile-context"),
            TypeIn("profile-context", Typed), PointerClick("#setbacks .lack button"), Asking()];

        var kept = RunAtCssViewport(1280, 800, [.. asked, Click("keep-profile-draft"), Editing("profile-context", Typed)], Inspection);
        Assert.True(Current(kept, "nav-session"));

        var left = RunAtCssViewport(1280, 800, [.. asked, Click("discard-profile-draft")], Inspection);
        Assert.True(left.IsHidden("profile-editor"));
        Assert.True(left.IsShown("audio-devices-view"));
        Assert.True(Current(left, "nav-audio-devices"));
        // The banner's press lands on the control that fixes the lack, once Discard lets the view open.
        Assert.Equal("microphone-choice", left.FocusedId);
    }

    [Fact]
    public void The_setup_lists_Use_Gemini_waits_and_Discard_lands_on_the_key_field()
    {
        using var app = new AppRig();
        var first = app.Settings.CreateProfile("First", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetReady(false);
        app.PageLoaded();
        app.Settle();
        PageStep[] asked = [.. app.Sent.Select(Deliver), Deliver(EngineMessages.CloudKey(EngineName.Gemini, default, false, null)), Click("profile-chip"),
            Click("profile-menu-edit"), FocusId("profile-context"), TypeIn("profile-context", Typed),
            PointerClick("#use-gemini-from-setup"), Asking()];

        var kept = RunAtCssViewport(800, 580, [.. asked, Click("keep-profile-draft"), Editing("profile-context", Typed)], Inspection);
        Assert.True(Current(kept, "nav-session"));

        var left = RunAtCssViewport(800, 580, [.. asked, Click("discard-profile-draft")], Inspection);
        Assert.True(left.IsHidden("profile-editor"));
        Assert.True(Current(left, "nav-engines"));
        Assert.Equal("gemini-key", left.FocusedId);
    }

    [Fact]
    public void A_banners_press_on_its_own_view_ends_an_untouched_editor_and_lands_on_the_control()
    {
        using var app = OneProfile(out _);
        app.Tap(KeyboardKey.F9);
        app.Settle();
        var page = RunAtCssViewport(800, 580, [.. app.Sent.Select(Deliver), Click("nav-audio-devices"), Click("profile-chip"),
            Click("profile-menu-edit"), PointerClick("#setbacks .lack button")], Inspection);
        Assert.True(page.IsHidden("profile-editor"));
        Assert.True(Current(page, "nav-audio-devices"));
        Assert.Equal("microphone-choice", page.FocusedId);
    }

    [Theory]
    [InlineData("changed-back")]
    [InlineData("new-untouched")]
    [InlineData("duplicate-untouched")]
    public void A_draft_equal_to_what_the_editor_opened_with_closes_at_once(string draft)
    {
        using var app = OneProfile(out _);
        PageStep[] opened = draft switch
        {
            "changed-back" => [Click("profile-chip"), Click("profile-menu-edit"), TypeIn("profile-context", Typed), TypeIn("profile-context", "")],
            "new-untouched" => [Click("nav-profiles"), Click("new-profile")],
            _ => [Click("nav-profiles"), Click("profile-more-0"), Click("duplicate-profile-0")],
        };

        var page = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), .. opened, PressKey("profile-name", "Escape")], Inspection);

        Assert.True(page.IsHidden("profile-editor"));
        Assert.True(page.IsHidden("profile-discard"));
    }

    [Fact]
    public void A_new_profile_with_a_typed_name_asks_and_Cancel_or_the_scrim_behave_as_before()
    {
        using var app = OneProfile(out _);
        PageStep[] typed = [.. app.Sent.Select(Deliver), Click("nav-profiles"), Click("new-profile"), TypeIn("profile-name", "Evening calls")];

        RunAtCssViewport(1280, 800, [.. typed, PressKey("profile-name", "Escape"), Asking()], Inspection);

        var scrim = RunAtCssViewport(1280, 800, [.. typed, Inspect(new { ClickScrim = true }), Editing("profile-name", "Evening calls")], Inspection);
        Assert.True(scrim.IsHidden("profile-discard"));

        var cancelled = RunAtCssViewport(1280, 800, [.. typed, Click("cancel-profile-edit")], Inspection);
        Assert.True(cancelled.IsHidden("profile-editor"));
        Assert.True(cancelled.IsHidden("profile-discard"));
    }

    private static AppRig OneProfile(out string id)
    {
        var app = new AppRig();
        id = app.Settings.CreateProfile("Evening", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(id).IsSaved);
        app.PageLoaded();
        return app;
    }

    // The view the rail marks current: a profile editor over Session docks the transcript and hides Session's panel.
    private static bool Current(PageRun page, string nav) =>
        Regex.IsMatch(page.Dom, $"<button(?=[^>]*id=\"{nav}\")(?=[^>]*aria-current=\"page\")[^>]*>");

    private static PageStep Asking() => Inspect(new { Asking = true });

    private static PageStep Editing(string field, string text) => Inspect(new { Field = field, Text = text });

    private const string Inspection = """
        function inspectPage({ Asking, Field, Text, ClickScrim }) {
          const editor = document.getElementById('profile-editor');
          const question = document.getElementById('profile-discard');
          if (ClickScrim) {
            const scrim = document.getElementById('profile-editor-scrim');
            const box = scrim.getBoundingClientRect();
            const target = document.elementFromPoint(box.left + 4, box.bottom - 4);
            if (target !== scrim) throw new Error('The scrim is not where the pointer lands: #' + (target?.id || target?.tagName));
            for (const type of ['pointerdown', 'mousedown', 'pointerup', 'mouseup', 'click'])
              target.dispatchEvent(new MouseEvent(type, { bubbles: true, cancelable: true, clientX: box.left + 4, clientY: box.bottom - 4 }));
            return;
          }
          if (editor.hidden) throw new Error('The editor closed');
          if (Asking) {
            if (question.hidden) throw new Error('Nothing asked');
            if (question.textContent.indexOf('Discard changes?') < 0) throw new Error('The question says ' + question.textContent);
            if (document.activeElement?.id !== 'keep-profile-draft') throw new Error('Focus is on #' + document.activeElement?.id);
            const keep = document.getElementById('keep-profile-draft').getBoundingClientRect();
            const hit = document.elementFromPoint(keep.left + keep.width / 2, keep.top + keep.height / 2);
            if (hit?.id !== 'keep-profile-draft') throw new Error('Keep editing is covered or out of view');
          }
          if (Field) {
            if (!question.hidden) throw new Error('The question is still open');
            if (document.activeElement?.id !== Field) throw new Error('Focus is on #' + document.activeElement?.id + ', not #' + Field);
            if (document.getElementById(Field).value !== Text) throw new Error('#' + Field + ' holds ' + document.getElementById(Field).value);
          }
        }
        """;
}
