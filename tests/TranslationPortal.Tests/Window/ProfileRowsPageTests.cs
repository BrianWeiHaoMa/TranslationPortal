using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Profiles' rows and Engines' cards: choosing is the plain button and chosen is words in its slot; a row keeps Select
/// and Edit and puts its other actions behind one ⋯ menu; a duplicate lands after its source; what deleting a profile
/// in use does; a same-language profile's words (G13, G16, G17, G24); and Profiles on first run.
/// </summary>
public sealed class ProfileRowsPageTests
{
    private const string OpenProfiles = "nav-profiles";

    private const string Inspection = """
        const byId = (id) => document.getElementById(id);
        const shown = (element) => Boolean(element) && element.getClientRects().length > 0 && !element.closest('[hidden]');
        function check(condition, message) { if (!condition) throw Error(message); }
        function visibleActions(row) { return [...row.querySelectorAll('.end > *')].filter(shown); }
        function inspectPage(expected) {
          switch (expected.Action) {
            case 'gemini-detail': {
              const select = byId('select-gemini');
              check(shown(select) && select.classList.contains('btn') && !select.classList.contains('btn-primary'), 'Gemini Select: ' + select.outerHTML);
              break;
            }
            case 'local-detail': {
              check(!shown(byId('select-local')), 'The selected engine still shows a button');
              const badge = byId('select-local-badge');
              check(shown(badge) && badge.tagName === 'SPAN' && !badge.closest('button') && badge.textContent === 'Selected', 'Local badge: ' + badge?.outerHTML);
              check(getComputedStyle(badge, '::before').maskImage !== 'none' || getComputedStyle(badge, '::before').webkitMaskImage !== 'none', 'No check icon');
              check(getComputedStyle(badge).borderTopStyle === 'none' && getComputedStyle(badge).backgroundColor === 'rgba(0, 0, 0, 0)', 'The badge is drawn as a button');
              break;
            }
            case 'rows': {
              const rows = [...document.querySelectorAll('#profile-list .list-row')];
              rows.forEach((row, index) => {
                const words = visibleActions(row).map((each) => each.tagName + ':' + (each.getAttribute('aria-label') || each.textContent).split(' · ')[0]);
                const chosen = row.classList.contains('is-selected');
                // With the separate switch on the card chooses: no row has a choosing slot, chosen or not.
                const expect = expected.Select === ''
                  ? ['BUTTON:Edit', 'BUTTON:More actions']
                  : [chosen ? 'SPAN:Selected' : 'BUTTON:' + expected.Select, 'BUTTON:Edit', 'BUTTON:More actions'];
                check(words.join('|') === expect.join('|'), 'Row ' + index + ' shows ' + words.join('|'));
                for (const button of row.querySelectorAll('.end button')) check(!button.classList.contains('btn-primary'), 'A teal row button: ' + button.id);
                if (chosen && expected.Select !== '') {
                  const badge = row.querySelector('.end .is-selected-badge');
                  check(getComputedStyle(badge).borderTopStyle === 'none', 'The Selected words have a border');
                }
              });
              break;
            }
            case 'one-line': {
              check(document.documentElement.scrollWidth <= innerWidth, 'The page overflows sideways');
              const page = byId('profiles-page');
              check(page.scrollWidth <= page.clientWidth + 1, 'Profiles overflows sideways');
              for (const row of document.querySelectorAll('#profile-list .list-row')) {
                const tops = visibleActions(row).map((each) => each.getBoundingClientRect());
                const middles = tops.map((box) => box.top + box.height / 2);
                check(middles.every((middle) => Math.abs(middle - middles[0]) < 1), 'Row actions on several lines: ' + middles.join(', '));
                const main = row.querySelector('.main').getBoundingClientRect();
                check(tops[0].top < main.bottom && tops.at(-1).bottom > main.top, 'The actions left the row\'s line');
              }
              check(expected.Docked === shown(byId('live-transcript-dock')), 'Dock shown: ' + shown(byId('live-transcript-dock')));
              break;
            }
            case 'stray-clicks': {
              const row = document.querySelector('#profile-list .list-row:not(.is-selected)');
              for (const part of [row, row.querySelector('h2'), row.querySelector('.sub'), row.querySelector('.preview'), row.querySelector('.row-icon')]) {
                part.click();
              }
              break;
            }
            case 'menu-open': {
              const menu = byId(expected.Menu);
              check(shown(menu), 'The menu is closed');
              const items = [...menu.querySelectorAll('[role="menuitem"]')].map((item) => item.textContent);
              check(items.join('|') === expected.Items.join('|'), 'Menu items: ' + items.join('|'));
              check(document.activeElement === menu.querySelector('[role="menuitem"]'), 'Focus is on ' + document.activeElement.id);
              check(menu.querySelector('.is-danger')?.textContent === 'Delete…', 'Delete is not marked');
              break;
            }
            case 'in-view': {
              const page = byId('profiles-page').getBoundingClientRect();
              const row = document.querySelector('#profile-list .list-row.is-selected').getBoundingClientRect();
              check(row.top >= page.top - 0.5 && row.bottom <= page.bottom + 0.5, 'The selected row is at ' + row.top + '–' + row.bottom + ' in ' + page.top + '–' + page.bottom);
              break;
            }
            case 'badges': {
              const words = [...document.querySelectorAll('#profile-list .list-row')].map((row) => row.querySelector('.governs')?.textContent ?? '');
              check(words.join('|') === expected.Words.join('|'), 'Badges: ' + words.join('|'));
              break;
            }
            case 'first-run': {
              check(byId('create-first-profile').classList.contains('btn-primary') && shown(byId('create-first-profile')), 'No main act in the empty card');
              check(byId('new-profile').classList.contains('btn-primary') === expected.HeaderPrimary, 'New profile: ' + byId('new-profile').className);
              check(/Apex Legends/.test(byId('profile-context').placeholder), 'Placeholder: ' + byId('profile-context').placeholder);
              break;
            }
            case 'note': {
              const note = byId('profile-language-note');
              check(shown(note) && window.standInTextVisible(note), 'The note is not visible');
              const line = parseFloat(getComputedStyle(note).lineHeight) || 16;
              check(note.getBoundingClientRect().height < line * 1.5, 'The note takes ' + note.getBoundingClientRect().height + ' px');
              break;
            }
          }
        }
        """;

    [Fact]
    public void Choosing_is_a_plain_button_and_chosen_is_words_with_a_check_on_Engines_and_Profiles()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        Assert.True(app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "Apex Legends.").IsSaved);
        Assert.True(app.Settings.CreateProfile("Mandarin practice", Language.MandarinChinese, Language.English, "").IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-R5z1"));
        app.Settle();

        var page = RunAtCssViewport(1280, 800, [
            .. app.Sent.Select(Deliver), Click("nav-engines"), Inspect(new { Action = "local-detail" }),
            Click("gemini-engine-row"), Inspect(new { Action = "gemini-detail" }),
            Click(OpenProfiles), Inspect(new { Action = "rows", Select = "Select" }),
            Click("separate-incoming-toggle"), Inspect(new { Action = "rows", Select = "" })], Inspection);

        Assert.Empty(Posts(page, "intent"));
    }

    [Fact]
    public void Choosing_an_engine_by_keyboard_leaves_focus_on_its_Selected_words()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-R5z1"));
        app.Settle();
        var before = app.Sent.Take(app.Sent.Count).ToList();
        var choose = Run([.. before.Select(Deliver), Click("nav-engines"), Click("gemini-engine-row"), PressKey("select-gemini", "Enter")]);
        app.PageSays(Assert.Single(Posts(choose, "intent")).ToJsonString());
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        app.Settle();

        var chosen = Run([.. before.Select(Deliver), Click("nav-engines"), Click("gemini-engine-row"), PressKey("select-gemini", "Enter"), .. app.Sent.Skip(before.Count).Select(Deliver)]);

        Assert.True(chosen.IsHidden("select-gemini"));
        Assert.Equal("Selected", chosen.TextOf("select-gemini-badge"));
        Assert.Equal("select-gemini-badge", chosen.FocusedId);
    }

    [Fact]
    public void A_refused_engine_choice_gives_focus_back_to_its_Select()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-R5z1"));
        app.Settle();
        var before = app.Sent.ToList();
        PageStep[] choose = [.. before.Select(Deliver), Click("nav-engines"), Click("gemini-engine-row"), PressKey("select-gemini", "Enter")];
        var intent = Assert.Single(Posts(Run(choose), "intent"));
        using (app.DenyCreatingSettingsFiles())
        {
            app.PageSays(intent.ToJsonString());
            app.Settle();
        }

        var refused = Run([.. choose, .. app.Sent.Skip(before.Count).Select(Deliver)]);

        Assert.Equal(EngineName.Local, app.Settings.Current.Engine);
        Assert.Equal("select-gemini", refused.FocusedId);
    }

    [Fact]
    public void A_click_anywhere_on_a_row_but_its_buttons_selects_nothing()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(app.Settings.CreateProfile("Mandarin practice", Language.MandarinChinese, Language.English, "Keep it short.").IsSaved);
        app.PageLoaded();

        var page = RunAtCssViewport(1280, 800, [Deliver(app.View.ToJsonString()), Click(OpenProfiles), Inspect(new { Action = "stray-clicks" })], Inspection);

        Assert.Empty(Posts(page, "intent"));
    }

    [Theory]
    [InlineData(1280, 800, true)]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    public void Each_rows_actions_keep_one_line_beside_its_words(int width, int height, bool docked)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var first = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "We are playing Apex Legends.").ProfileId!;
        Assert.True(app.Settings.CreateProfile("Japanese practice", Language.Japanese, Language.Japanese, "").IsSaved);
        Assert.True(app.Settings.CreateProfile("Mandarin evenings – a long profile name for the row", Language.MandarinChinese, Language.English, "Keep callouts short.").IsSaved);
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.PageLoaded();
        PageStep[] entry = [];
        if (docked)
        {
            app.Tap(KeyboardKey.F9);
            app.Hold();
            app.Steps.EndRecognize("テスト");
            app.Steps.EndTranslate("Docked live transcript");
            app.Steps.EndSynthesize();
            app.Settle();
            entry = [Deliver(app.EntriesSent.Last().ToJsonString())];
        }

        RunAtCssViewport(width, height, [
            Deliver(app.View.ToJsonString()), Click(OpenProfiles), .. entry, Inspect(new { Action = "one-line", Docked = docked }),
            Click("separate-incoming-toggle"), Inspect(new { Action = "one-line", Docked = docked })], Inspection);
    }

    [Fact]
    public void The_row_menu_offers_duplicate_incoming_and_delete_by_keyboard_and_gives_focus_back_to_its_button()
    {
        using var app = new AppRig();
        var first = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.CreateProfile("Mandarin practice", Language.MandarinChinese, Language.English, "").IsSaved);
        var third = app.Settings.CreateProfile("English practice", Language.English, Language.Japanese, "").ProfileId!;
        app.PageLoaded();
        PageStep[] open = [Deliver(app.View.ToJsonString()), Click(OpenProfiles)];

        var shared = RunAtCssViewport(1280, 800, [.. open, PressKey("profile-more-2", "Enter"),
            Inspect(new { Action = "menu-open", Menu = "profile-more-2-menu", Items = new[] { "Duplicate", "Delete…" } })], Inspection);
        Assert.False(shared.Has("select-incoming-profile-2"));

        var walked = RunAtCssViewport(1280, 800, [.. open, Click("separate-incoming-toggle"), PressKey("profile-more-2", "Enter"),
            Inspect(new { Action = "menu-open", Menu = "profile-more-2-menu", Items = new[] { "Duplicate", "Use for Outgoing", "Use for Incoming", "Delete…" } }),
            PressKey("duplicate-profile-2", "ArrowDown"), PressKey("select-profile-2", "ArrowDown"), PressKey("select-incoming-profile-2", "ArrowDown")], Inspection);
        Assert.Equal("delete-profile-2", walked.FocusedId);

        var escaped = Run([.. open, PressKey("profile-more-2", "Enter"), PressKey("duplicate-profile-2", "Escape")]);
        Assert.True(escaped.IsHidden("profile-more-2-menu"));
        Assert.Equal("profile-more-2", escaped.FocusedId);

        // The selected row's own menu has no Incoming choice while it governs both directions.
        var selectedRow = Run([.. open, Click("separate-incoming-toggle")]);
        Assert.False(selectedRow.Has("select-incoming-profile-0"));
        Assert.Equal(first, app.Settings.Current.SelectedProfileId);

        var incoming = Run([.. open, Click("separate-incoming-toggle"), Click("profile-more-2"), Click("select-incoming-profile-2")]);
        var intent = Assert.Single(Posts(incoming, "intent"));
        Assert.Equal("select-incoming-profile", (string?)intent["name"]);
        Assert.Equal(third, (string?)intent["arguments"]!["id"]);
        Assert.True(incoming.IsHidden("profile-more-2-menu"));

        var deleting = Run([.. open, Click("profile-more-1"), Click("delete-profile-1"), Click("cancel-profile-deletion")]);
        Assert.Equal("profile-more-1", deleting.FocusedId);
    }

    [Fact]
    public void An_open_row_menu_and_its_focus_survive_a_new_view()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(app.Settings.CreateProfile("Mandarin practice", Language.MandarinChinese, Language.English, "").IsSaved);
        app.PageLoaded();
        var before = app.View.ToJsonString();
        Assert.True(app.Settings.CreateProfile("Made elsewhere", Language.English, Language.Japanese, "").IsSaved);
        app.WaitForView(view => view["profiles"]!["items"]!.AsArray().Count == 3);

        var page = Run(Deliver(before), Click(OpenProfiles), PressKey("profile-more-1", "Enter"), PressKey("duplicate-profile-1", "ArrowDown"),
            Deliver(app.View.ToJsonString()));

        Assert.False(page.IsHidden("profile-more-1-menu"));
        Assert.Equal("delete-profile-1", page.FocusedId);
        Assert.Equal("Made elsewhere", page.TextOf("profile-title-2"));
    }

    [Fact]
    public void A_duplicate_is_saved_right_after_its_source()
    {
        using var app = new AppRig();
        var first = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "Apex Legends.").ProfileId!;
        var second = app.Settings.CreateProfile("Mandarin practice", Language.MandarinChinese, Language.English, "").ProfileId!;
        var third = app.Settings.CreateProfile("English practice", Language.English, Language.Japanese, "").ProfileId!;
        app.PageLoaded();

        var page = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click("profile-more-0"), Click("duplicate-profile-0"), Click("save-profile"));

        var intent = Assert.Single(Posts(page, "intent"));
        Assert.Equal("create-profile", (string?)intent["name"]);
        Assert.Equal(first, (string?)intent["arguments"]!["afterId"]);
        app.PageSays(intent.ToJsonString());
        app.Settle();
        var order = app.Settings.Current.Profiles.Select(profile => profile.Name).ToList();
        Assert.Equal(["Apex – Japanese", "Apex – Japanese (copy)", "Mandarin practice", "English practice"], order);
        Assert.Equal([first, second, third], app.Settings.Current.Profiles.Select(profile => profile.Id).Where(id => id != app.Settings.Current.Profiles[1].Id));

        // A source the host no longer has still saves the copy, at the end.
        var orphan = app.PageAsks(901, "create-profile", new JsonObject
        {
            ["name"] = "Orphan copy",
            ["userLanguage"] = "ja",
            ["callLanguage"] = "en",
            ["context"] = "",
            ["afterId"] = "no-such-profile",
        });
        Assert.True((bool)orphan["accepted"]!);
        Assert.Equal("Orphan copy", app.Settings.Current.Profiles[^1].Name);
    }

    [Theory]
    [InlineData("both", "It is selected for both directions: neither can translate until you select another profile, and conversation memory is cleared.")]
    [InlineData("outgoing", "It is selected for Outgoing: Outgoing cannot translate until you select another profile, and conversation memory is cleared.")]
    [InlineData("incoming", "It is selected for Incoming: Incoming goes back to “Apex – Japanese”, the Outgoing profile, and conversation memory is cleared.")]
    [InlineData("unused", "")]
    public void Deleting_a_profile_in_use_says_what_each_direction_it_governs_is_left_with(string target, string warning)
    {
        using var app = new AppRig();
        var first = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").ProfileId!;
        var second = app.Settings.CreateProfile("Mandarin practice", Language.MandarinChinese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.CreateProfile("English practice", Language.English, Language.Japanese, "").IsSaved);
        if (target is "outgoing" or "incoming")
        {
            Assert.True(app.Settings.SelectIncomingProfile(second).IsSaved);
        }

        app.PageLoaded();
        var row = target switch { "both" or "outgoing" => 0, "incoming" => 1, _ => 2 };

        var page = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles), Click($"profile-more-{row}"), Click($"delete-profile-{row}"));

        var name = app.Settings.Current.Profiles[row].Name;
        Assert.Equal($"This removes “{name}”, including its languages and context.{(warning == "" ? "" : " " + warning)}", page.TextOf("delete-profile-name"));
        Assert.Equal(first, app.Settings.Current.SelectedProfileId);
    }

    [Fact]
    public void The_delete_warning_follows_a_selection_made_while_the_dialog_is_open()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").IsSaved);
        var second = app.Settings.CreateProfile("Mandarin practice", Language.MandarinChinese, Language.English, "").ProfileId!;
        app.PageLoaded();
        var before = app.View.ToJsonString();
        Assert.True(app.Settings.SelectProfile(second).IsSaved);
        app.Settle();

        var page = Run(Deliver(before), Click(OpenProfiles), Click("profile-more-1"), Click("delete-profile-1"), Deliver(app.View.ToJsonString()));

        Assert.False(page.IsHidden("profile-delete"));
        Assert.EndsWith("It is selected for both directions: neither can translate until you select another profile, and conversation memory is cleared.", page.TextOf("delete-profile-name"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_confirmed_deletion_gives_focus_to_New_profile_not_to_the_next_rows_menu()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(app.Settings.CreateProfile("Mandarin practice", Language.MandarinChinese, Language.English, "").IsSaved);
        Assert.True(app.Settings.CreateProfile("English practice", Language.English, Language.Japanese, "").IsSaved);
        app.PageLoaded();
        var before = app.Sent.ToList();
        PageStep[] confirm = [.. before.Select(Deliver), Click(OpenProfiles), PressKey("profile-more-1", "Enter"), PressKey("duplicate-profile-1", "ArrowDown"),
            PressKey("delete-profile-1", "Enter"), Click("confirm-profile-deletion")];
        app.PageSays(Assert.Single(Posts(Run(confirm), "intent")).ToJsonString());
        app.Settle();

        var page = Run([.. confirm, .. app.Sent.Skip(before.Count).Select(Deliver)]);

        Assert.True(page.IsHidden("profile-delete"));
        Assert.Equal(2, app.Settings.Current.Profiles.Count);
        Assert.Equal("new-profile", page.FocusedId);
    }

    [Fact]
    public void Opening_Profiles_brings_the_selected_row_into_view()
    {
        using var app = new AppRig();
        string? last = null;
        for (var i = 0; i < 12; i++)
        {
            last = app.Settings.CreateProfile($"Profile {i:D2} – Team Practice", Language.MandarinChinese, Language.English, "Keep callouts concise.").ProfileId!;
        }

        Assert.True(app.Settings.SelectProfile(last!).IsSaved);
        app.PageLoaded();

        RunAtCssViewport(800, 580, [Deliver(app.View.ToJsonString()), Click(OpenProfiles), Inspect(new { Action = "in-view" }),
            Click("nav-session"), Click(OpenProfiles), Inspect(new { Action = "in-view" })], Inspection);
    }

    [Fact]
    public void A_same_language_profile_says_incoming_is_only_shown_on_its_row_and_in_the_editor()
    {
        using var app = new AppRig();
        var same = app.Settings.CreateProfile("Japanese practice", Language.Japanese, Language.Japanese, "").ProfileId!;
        var pair = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").ProfileId!;
        app.PageLoaded();
        PageStep[] open = [Deliver(app.View.ToJsonString()), Click(OpenProfiles)];

        var both = RunAtCssViewport(800, 580, [.. open, Inspect(new { Action = "badges", Words = new[] { "Outgoing re-voiced · Incoming shown only", "" } }),
            Click("profile-more-1"), Click("duplicate-profile-1"), ChooseOption("profile-call-language", "ja"), Inspect(new { Action = "note" })], Inspection);
        Assert.Equal("It only re-voices: Incoming is shown, not voiced.", both.TextOf("profile-language-note"));

        Assert.True(app.Settings.SelectProfile(pair).IsSaved);
        Assert.True(app.Settings.SelectIncomingProfile(same).IsSaved);
        app.Settle();
        RunAtCssViewport(800, 580, [Deliver(app.View.ToJsonString()), Click(OpenProfiles),
            Inspect(new { Action = "badges", Words = new[] { "Incoming · shown only", "Outgoing" } })], Inspection);

        Assert.True(app.Settings.SelectIncomingProfile(null).IsSaved);
        app.Settle();
        RunAtCssViewport(800, 580, [Deliver(app.View.ToJsonString()), Click(OpenProfiles),
            Inspect(new { Action = "badges", Words = new[] { "", "Both directions" } })], Inspection);
    }

    [Fact]
    public void On_first_run_the_empty_card_creates_the_first_profile_and_the_separate_switch_waits_for_two()
    {
        using var app = new AppRig();
        app.PageLoaded();

        var empty = RunAtCssViewport(1280, 800, [Deliver(app.View.ToJsonString()), Click(OpenProfiles),
            Inspect(new { Action = "first-run", HeaderPrimary = false }), Click("create-first-profile")], Inspection);
        Assert.False(empty.IsHidden("profile-editor"));
        Assert.Equal("profile-name", empty.FocusedId);
        Assert.True(empty.IsHidden("active-profiles-card"));

        Assert.True(app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "").IsSaved);
        app.Settle();
        var one = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles));
        Assert.True(one.IsHidden("profiles-empty"));
        Assert.Matches("<button[^>]*class=\"btn btn-primary\"[^>]*id=\"new-profile\"", one.Dom);
        Assert.False(one.IsHidden("active-profiles-card"));
        Assert.True(one.IsHidden("separate-profile-switch"));

        Assert.True(app.Settings.CreateProfile("Mandarin practice", Language.MandarinChinese, Language.English, "").IsSaved);
        app.Settle();
        var two = Run(Deliver(app.View.ToJsonString()), Click(OpenProfiles));
        Assert.False(two.IsHidden("separate-profile-switch"));
    }

    private static IEnumerable<JsonObject> Posts(PageRun page, string type) =>
        page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(post => (string?)post["type"] == type);
}
