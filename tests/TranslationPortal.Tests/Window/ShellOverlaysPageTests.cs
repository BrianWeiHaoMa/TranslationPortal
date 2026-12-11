using System.Text.Json.Nodes;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class ShellOverlaysPageTests
{
    [Theory]
    [InlineData(440)]
    [InlineData(580)]
    public void The_profile_editor_scrolls_its_fields_between_a_fixed_title_and_buttons(int height)
    {
        RunAtCssViewport(800, height, [
            .. PageState(translating: true), Click("nav-profiles"), Click("edit-profile-0"),
            Inspect(new
            {
                Action = "dialog-fit", Dialog = "profile-editor", First = "profile-name", Last = "profile-context-limit",
                Buttons = new[] { "cancel-profile-edit", "save-profile" },
            }),
        ], Inspection);
    }

    [Theory]
    [InlineData(440)]
    [InlineData(580)]
    public void The_import_dialog_scrolls_its_comparison_between_a_fixed_title_and_buttons(int height)
    {
        RunAtCssViewport(800, height, [
            .. PageState(translating: true), Click("nav-general"), PendingImport(30),
            Inspect(new
            {
                Action = "dialog-fit", Dialog = "import-pending",
                First = "#import-differences tbody:first-of-type tr:nth-child(2)", Last = "#import-differences tbody:last-child tr:last-child",
                Buttons = new[] { "cancel-import", "confirm-import" },
            }),
        ], Inspection);
    }

    [Theory]
    [InlineData(440)]
    [InlineData(580)]
    public void The_delete_dialog_keeps_the_full_profile_name_readable_between_its_title_and_buttons(int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var name = string.Concat(Enumerable.Repeat("Long profile name ", 200));
        Assert.True(app.Settings.CreateProfile(name, Language.Japanese, Language.English, "").IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        app.Settle();
        RunInFrame(800, height, [.. app.Sent.Select(Deliver), Click("nav-profiles"), Click("delete-profile-1"),
            Inspect(new { Action = "delete-fit" }), Click("nav-session"), Click("nav-profiles"), Click("delete-profile-1"),
            Inspect(new { Action = "fresh-confirmation" })], Inspection);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_import_comparison_line_is_readable_on_a_short_monitor(bool translating)
    {
        RunInFrame(667, 250, [.. PageState(translating: translating), Click("nav-general"), PendingImport(30),
            Inspect(new { Action = "read-line" }), Inspect(new { Action = "import-controls" })], Inspection);
    }

    [Theory]
    [InlineData(800, 401, false, false)]
    [InlineData(800, 580, true, false)]
    [InlineData(800, 580, true, true)]
    [InlineData(680, 480, true, false)]
    [InlineData(680, 480, true, true)]
    [InlineData(384, 310, true, false)]
    [InlineData(384, 310, true, true)]
    [InlineData(384, 310, true, true, false)]
    [InlineData(667, 250, true, false, false)]
    [InlineData(667, 325, true, false, false, true)]
    [InlineData(667, 250, true, false, false, true)]
    [InlineData(384, 310, true, true, false, true)]
    public void A_translation_is_readable_at_acknowledgment_on_Session_General_and_during_import(
        int width, int height, bool headphoneTest, bool oversized, bool compare = true, bool session = false)
    {
        using var app = new AppRig(withCable: !headphoneTest);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        if (headphoneTest)
        {
            Assert.True(app.Settings.SetListening(true).IsSaved);
            Assert.False((bool)app.PageAsksIncoming("on", 1)["accepted"]!);
            Assert.False((bool)app.PageAsks("translating", 2)["accepted"]!);
            Assert.True((bool)app.PageAsks(3, "start-headphone-test")["accepted"]!);
        }
        else
        {
            Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        }
        app.Hold();
        app.Settle();
        var beforeTranslation = app.Sent.Count;
        app.Steps.EndRecognize("Test speech");
        var translation = oversized ? string.Join("\n", Enumerable.Repeat("See you on the call.", 40)) : "See you on the call.";
        app.Steps.EndTranslate(translation);
        app.Steps.EndSynthesize();
        app.Settle();
        PageStep[] comparison = compare ? [PendingImport(30)] : [];
        PageStep[] chrome = compare ? [Inspect(new { Action = "import-controls" })] : [];
        var page = RunInFrame(width, height, [.. app.Sent.Take(beforeTranslation).Select(Deliver),
            Click(session ? "nav-session" : "nav-general"), .. comparison, .. app.Sent.Skip(beforeTranslation).Select(Deliver), .. chrome,
            HeadlessPageInspection.ScrollToTranslationEnd("entry-1-translated")], Inspection);
        var ack = page.AcknowledgmentIndex(1, (int)app.Entry(1)["revision"]!);
        Assert.True(page.TranslationStartVisibleWhenPosted[ack]);
        if (!oversized) Assert.True(page.TranslationVisibleWhenPosted[ack]);
    }

    [Theory]
    [InlineData(384, 310)]
    [InlineData(667, 250)]
    public void Starting_capture_keeps_the_open_comparison_readable(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        Assert.False((bool)app.PageAsksIncoming("on", 2)["accepted"]!);
        app.Settle();
        var beforeCapture = app.Sent.Count;
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(100));
        var page = RunInFrame(width, height, [.. app.Sent.Take(beforeCapture).Select(Deliver),
            Click("nav-general"), PendingImport(30), .. app.Sent.Skip(beforeCapture).Select(Deliver),
            Inspect(new { Action = "read-wrapped-comparison" }), Inspect(new { Action = "import-controls" })], Inspection);
        Assert.True(page.IsShown("session-microphone-level"));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(800, 440)]
    [InlineData(560, 320)]
    public void An_import_stays_readable_beside_warnings_and_a_headphone_test(int width, int height)
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.PageLoaded();
        Assert.False((bool)app.PageAsksIncoming("on", 1)["accepted"]!);
        Assert.False((bool)app.PageAsks("translating", 2)["accepted"]!);
        Assert.True((bool)app.PageAsks(3, "start-headphone-test")["accepted"]!);
        app.Hold();
        app.Settle();
        const string file = "Quarterly translation settings from the rehearsal laptop backup - mine.tpsettings";
        RunInFrame(width, height, [.. app.Sent.Select(Deliver), Click("nav-general"), PendingImport(30, file),
            Inspect(new { Action = "read-comparison", File = file })], Inspection);
    }

    [Theory]
    [InlineData("edit-profile-0", "profile-editor")]
    [InlineData("delete-profile-0", "profile-delete")]
    public void A_profile_dialog_is_gone_when_the_user_returns_to_its_view(string opener, string dialog)
    {
        var run = RunAtCssViewport(800, 580, [
            .. PageState(), Click("nav-profiles"), Click(opener),
            Inspect(new { Action = "dialog-open", Dialog = dialog }),
            PressKey("nav-session", "Enter"), Inspect(new { Action = "session-shown" }),
            PressKey("nav-profiles", "Enter"),
            Inspect(new { Action = "profile-dismissed", Dialog = dialog, Focus = "nav-profiles" }),
            Click(opener), Inspect(new { Action = "dialog-open", Dialog = dialog }),
        ], Inspection);
        Assert.Empty(Intents(run));
    }

    [Theory]
    [InlineData("edit-profile-0", "profile-editor", "edit-profile-0")]
    [InlineData("delete-profile-0", "profile-delete", "profile-more-0")]
    public void Escape_from_the_rail_dismisses_the_profile_dialog(string opener, string dialog, string returnTo)
    {
        var run = RunAtCssViewport(800, 580, [
            .. PageState(), Click("nav-profiles"), .. (opener == returnTo ? Array.Empty<PageStep>() : [Click(returnTo)]), Click(opener),
            Inspect(new { Action = "dialog-open", Dialog = dialog }),
            Inspect(new { Action = "escape-from", Focus = "nav-session" }),
            // Delete… sits in the row's ⋯ menu, whose button takes focus back.
            Inspect(new { Action = "profile-dismissed", Dialog = dialog, Focus = returnTo }),
        ], Inspection);
        Assert.Empty(Intents(run));
    }

    [Fact]
    public void Escape_from_the_header_requests_cancellation_of_the_visible_import_dialog()
    {
        var run = RunAtCssViewport(800, 580, [
            .. PageState(), Click("nav-general"), PendingImport(1),
            Inspect(new { Action = "dialog-open", Dialog = "import-pending" }),
            Inspect(new { Action = "escape-from", Focus = "engine-chip" }),
        ], Inspection);
        Assert.Equal("cancel-import", (string?)JsonNode.Parse(Assert.Single(Intents(run)))!["name"]);
    }

    [Fact]
    public void Escape_dismisses_the_open_menu_before_the_dialog_under_it()
    {
        var run = RunAtCssViewport(800, 580, [
            .. PageState(), Click("nav-profiles"), Click("edit-profile-0"),
            Inspect(new { Action = "dialog-open", Dialog = "profile-editor" }),
            PressKey("engine-chip", "Enter"), Inspect(new { Action = "menu-open", Chip = "engine" }),
            Inspect(new { Action = "escape" }),
            Inspect(new { Action = "menu-dismissed", Chip = "engine" }),
            Inspect(new { Action = "dialog-open", Dialog = "profile-editor" }),
            Inspect(new { Action = "escape" }),
            Inspect(new { Action = "profile-dismissed", Dialog = "profile-editor", Focus = "edit-profile-0" }),
        ], Inspection);
        Assert.Empty(Intents(run));
    }

    [Theory]
    // The ready local engine in effect is disabled; the arrows pass over it.
    [InlineData("engine", "engine-menu-gemini", "engine-menu-local", "engine-menu-manage")]
    [InlineData("profile", "profile-menu-item-0", "profile-menu-item-1", "profile-menu-item-2")]
    public void Chip_menu_arrows_move_focus_between_enabled_items(string chip, string first, string? disabled, string next)
    {
        var run = RunAtCssViewport(800, 580, [
            .. PageState(profileCount: 3), PressKey(chip + "-chip", "Enter"),
            Inspect(new { Action = "menu-arrows", Chip = chip, First = first, Disabled = disabled, Next = next }),
        ], Inspection);
        Assert.Empty(Intents(run));
    }

    [Theory]
    [InlineData("engine", false)]
    [InlineData("engine", true)]
    [InlineData("profile", false)]
    [InlineData("profile", true)]
    public void Leaving_a_menu_preserves_the_destination_and_Escape_inside_returns_to_the_chip(string chip, bool focusOnRail)
    {
        RunAtCssViewport(800, 580, [
            .. PageState(), PressKey(chip + "-chip", "Enter"), Inspect(new { Action = "menu-open", Chip = chip }),
            focusOnRail ? PressKey("nav-session", "Escape") : Inspect(new { Action = "escape" }),
            Inspect(new { Action = "menu-dismissed", Chip = chip, Focus = focusOnRail ? "nav-session" : chip + "-chip" }),
        ], Inspection);
    }

    [Theory]
    [InlineData(480, 180, true)]
    [InlineData(560, 480, false)]
    [InlineData(800, 580, false)]
    [InlineData(960, 720, false)]
    [InlineData(1080, 800, false)]
    [InlineData(1280, 800, false)]
    public void Both_header_menus_clear_the_rail_and_use_the_roomier_side(int width, int height, bool above)
    {
        // The app can be clamped by a monitor. The frame reproduces that client size below Edge's window minimum.
        RunInFrame(width, height, [
            .. PageState(profileCount: 12), Click("engine-chip"),
            Inspect(new { Action = "menu-placement", Chip = "engine", Above = above }),
            Click("profile-chip"), Inspect(new { Action = "menu-placement", Chip = "profile", Above = above }),
        ], Inspection);
    }

    private static PageStep[] PageState(int profileCount = 1, bool translating = false)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        for (var number = 2; number <= profileCount; number++)
        {
            var profile = app.Settings.CreateProfile($"Profile {number}", Language.Japanese, Language.English, "");
            Assert.True(profile.IsSaved);
            if (number == 2)
            {
                Assert.True(app.Settings.SelectProfile(profile.ProfileId!).IsSaved);
            }
        }

        app.PageLoaded();
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        }

        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    // Only deliver the host's comparison state. The file and the result of cancellation are outside these UI checks.
    private static PageStep PendingImport(int count, string file = "backup.tpsettings") => Deliver(SettingsImportMessages.State(new(
        file,
        [.. Enumerable.Range(1, count).Select(number => new SettingsDifference("Profiles", $"Profile {number}", "Not on this PC", "Added, Japanese to English"))],
        Notice: null)));

    private const string Inspection = """
        const byId = id => document.getElementById(id);
        const rect = element => element.getBoundingClientRect();
        const target = value => value.startsWith('#') ? document.querySelector(value) : byId(value);

        function check(condition, message) {
          if (!condition) throw new Error(message);
        }

        function hit(element) {
          const box = rect(element);
          return element.contains(document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2));
        }

        function focusIs(id) {
          check(document.activeElement === byId(id), 'Expected focus on #' + id + ', found #' + document.activeElement.id);
        }

        function press(key) {
          return !document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true, cancelable: true }));
        }

        function dialogIsOpen(id) {
          check(isRenderedVisible(byId(id)), '#' + id + ' should be open');
        }

        function inspectDialogFit({ Dialog: id, First: first, Last: last, Buttons: buttons }) {
          dialogIsOpen(id);
          const dialog = byId(id);
          const title = byId(dialog.getAttribute('aria-labelledby'));
          const endpoints = [target(first), target(last)];
          const chrome = [title, ...buttons.map(byId)];
          const positions = chrome.map(element => rect(element).top);
          check(hit(title) && window.standInTextVisible(title), '#' + id + ' title is clipped at the start');
          check(buttons.every(button => hit(byId(button))), '#' + id + ' buttons cannot be hit before scrolling');
          check(hit(byId('nav-session')) && hit(byId('engine-chip')) && hit(byId('dock-open-session')),
            '#' + id + ' blocks the rail, header or live transcript dock');

          // Find the scrolling area from its content, so the test does not prescribe its markup or class name.
          let middle = endpoints[1].parentElement;
          while (middle && middle !== dialog &&
              !(middle.contains(endpoints[0]) && middle.scrollHeight > middle.clientHeight + 1 &&
                /^(auto|scroll)$/.test(getComputedStyle(middle).overflowY))) {
            middle = middle.parentElement;
          }
          check(middle && middle !== dialog, '#' + id + ' has no independently scrolling middle');
          check(!dialog.hasAttribute('aria-modal') && getComputedStyle(middle).scrollbarGutter.includes('stable'),
            '#' + id + ' must keep the shell available and reserve its scrollbar space');
          endpoints[0].scrollIntoView({ block: 'center', container: 'nearest' });
          check(hit(endpoints[0]), '#' + id + ' cannot reach its first field or comparison');
          middle.scrollTop = middle.scrollHeight;
          check(middle.scrollTop > 0 && hit(endpoints[1]), '#' + id + ' cannot scroll to its final content');
          chrome.forEach((element, index) => {
            check(Math.abs(rect(element).top - positions[index]) < 1 && hit(element),
              '#' + element.id + ' moved or was covered when dialog content scrolled');
          });
          check(window.standInTextVisible(title), '#' + id + ' title is clipped at the end');
        }

        function menuIsOpen(chip) {
          const button = byId(chip + '-chip');
          const menu = byId(button.getAttribute('aria-controls'));
          check(button.getAttribute('aria-expanded') === 'true' && isRenderedVisible(menu), chip + ' menu did not open');
          return menu;
        }

        function inspectMenuArrows({ Chip: chip, First: first, Disabled: disabled, Next: next }) {
          const menu = menuIsOpen(chip);
          check(!disabled || byId(disabled).disabled, chip + ' fixture needs a disabled menu item');
          focusIs(first);
          const downHandled = press('ArrowDown');
          const downFocus = document.activeElement.id;
          const downVisible = hit(document.activeElement);
          byId(next).focus();
          focusIs(next);
          const upHandled = press('ArrowUp');
          const upFocus = document.activeElement.id;
          check(downHandled && downFocus === next && upHandled && upFocus === first,
            chip + ' arrows focused #' + downFocus + ' and #' + upFocus + ', expected #' + next + ' and #' + first);
          check(downVisible && isRenderedVisible(menu) && hit(byId(first)),
            chip + ' arrow navigation left the focused item out of view');
        }

        function inspectMenuPlacement(chip, above) {
          const menu = menuIsOpen(chip);
          const chipBox = rect(byId(chip + '-chip'));
          const railBox = rect(document.querySelector('nav.rail'));
          const box = rect(menu);
          const roomAbove = chipBox.top;
          const roomBelow = innerHeight - chipBox.bottom;
          check((roomAbove > roomBelow) === above, 'Unexpected room around ' + chip + ' chip: ' + roomAbove + ' above, ' + roomBelow + ' below');
          check(!above || menu.scrollHeight > roomBelow, chip + ' menu would fit below in the upward-placement fixture');
          check(box.left >= 0 && box.right <= innerWidth && box.top >= 0 && box.bottom <= innerHeight,
            chip + ' menu is outside the viewport: ' + JSON.stringify(box));
          const overlapsRail = Math.min(box.right, railBox.right) - Math.max(box.left, railBox.left) > 0 &&
            Math.min(box.bottom, railBox.bottom) - Math.max(box.top, railBox.top) > 0;
          check(!overlapsRail && hit(byId('nav-session')), chip + ' menu covers the navigation rail');
          check(above ? box.bottom <= chipBox.top : box.top >= chipBox.bottom,
            chip + ' menu opened on the wrong side of its chip: ' + JSON.stringify(box));
        }

        function inspectPage(expected) {
          switch (expected.Action) {
            case 'read-comparison': {
              check(!byId('headphone-test-status').hidden && !byId('refusal').hidden && !byId('incoming-refusal').hidden,
                'Expected the active test and both refusal messages');
              inspectPage({ Action: 'read-line' });
              const filename = [...byId('import-pending').querySelectorAll('h2, strong, span')]
                .find(element => element.textContent.includes(expected.File));
              check(filename, 'Missing full backup filename');
              filename.scrollIntoView({ block: 'start' });
              check(window.standInTextVisible(filename, 'first'), 'Cannot read the start of the backup filename');
              filename.scrollIntoView({ block: 'end' });
              check(window.standInTextVisible(filename, 'last'), 'Cannot read the distinguishing end of the backup filename');
              break;
            }
            case 'read-wrapped-comparison': {
              const line = byId('import-differences').querySelector('tbody tr:not(.import-group)');
              line.scrollIntoView({ block: 'start' });
              check(window.standInTextVisible(line, 'first'), 'Capture clips the first comparison line');
              line.scrollIntoView({ block: 'end' });
              check(window.standInTextVisible(line, 'last'), 'Capture clips the last comparison line');
              break;
            }
            case 'read-line': {
              // Each cell of a comparison row (what changes, this PC now, from the file) reads whole once scrolled to.
              for (const line of byId('import-differences').querySelector('tbody tr:not(.import-group)').cells) {
                line.scrollIntoView({ block: 'center' });
                check(window.standInTextVisible(line), 'Cannot read a full comparison cell: ' +
                  JSON.stringify({ line: rect(line), body: rect(line.closest('.dialog-body')) }));
              }
              break;
            }
            case 'import-controls':
              check(window.standInTextVisible(byId('import-pending-title')) &&
                ['cancel-import', 'confirm-import'].every(id => hit(byId(id))), 'Import title or actions clipped');
              break;
            case 'fresh-confirmation':
              check(byId('profile-delete').querySelector('.dialog-body').scrollTop === 0, 'New confirmation opened mid-name');
              break;
            case 'delete-fit': {
              const dialog = byId('profile-delete');
              const middle = dialog.querySelector('.dialog-body');
              const words = byId('delete-profile-name').firstChild;
              const chrome = [byId('profile-delete-title'), byId('cancel-profile-deletion'), byId('confirm-profile-deletion')];
              const positions = chrome.map(element => rect(element).top);
              check(middle && middle.scrollHeight > middle.clientHeight && middle.clientHeight > 0, 'Long name needs a scrolling body');
              check(!dialog.hasAttribute('aria-modal') && getComputedStyle(middle).scrollbarGutter.includes('stable'), 'Wrong dialog scope or gutter');
              for (const edge of [0, words.length - 1]) {
                middle.scrollTop = edge === 0 ? 0 : middle.scrollHeight;
                const range = document.createRange();
                range.setStart(words, edge);
                range.setEnd(words, edge + 1);
                const letter = range.getBoundingClientRect();
                check(letter.top >= rect(middle).top && letter.bottom <= rect(middle).bottom, 'Cannot read the full deletion prompt');
                check(chrome.every((element, index) => hit(element) && Math.abs(rect(element).top - positions[index]) < 1),
                  'Delete dialog title or actions clipped while reading the profile name');
              }
              break;
            }
            case 'dialog-fit': inspectDialogFit(expected); break;
            case 'dialog-open': dialogIsOpen(expected.Dialog); break;
            case 'session-shown':
              check(byId('nav-session').getAttribute('aria-current') === 'page' && isRenderedVisible(byId('session-view')),
                'Session did not open');
              break;
            case 'profile-dismissed':
              check(isRenderedVisible(byId('profiles-view')), 'Profiles is not the current view');
              check(!isRenderedVisible(byId(expected.Dialog)), '#' + expected.Dialog + ' is still open');
              check(!byId('profiles-page').inert && hit(byId('edit-profile-0')), 'Profiles remains blocked after dismissal');
              focusIs(expected.Focus);
              break;
            case 'escape-from':
              byId(expected.Focus).focus();
              focusIs(expected.Focus);
              press('Escape');
              break;
            case 'escape': press('Escape'); break;
            case 'menu-open':
              check(menuIsOpen(expected.Chip).contains(document.activeElement), 'Opening the menu did not move focus into it');
              break;
            case 'menu-dismissed':
              check(!isRenderedVisible(byId(expected.Chip + '-menu')) &&
                byId(expected.Chip + '-chip').getAttribute('aria-expanded') === 'false',
                expected.Chip + ' menu stayed open after Escape');
              focusIs(expected.Focus ?? expected.Chip + '-chip');
              break;
            case 'menu-arrows': inspectMenuArrows(expected); break;
            case 'menu-placement': inspectMenuPlacement(expected.Chip, expected.Above); break;
            default: throw new Error('Unknown overlay inspection ' + expected.Action);
          }
        }
        """;
}
