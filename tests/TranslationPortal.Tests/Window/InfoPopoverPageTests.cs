using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The explanations behind info buttons on Outgoing, Incoming and Hotkeys: opened by click or keyboard, closed by Escape,
/// a second click, a click or focus elsewhere and a chip menu; whole inside the window and clear of the rail; following
/// or leaving a scrolling pane; closed before a translation is acknowledged (G18); and the promise-bearing lines kept
/// in view (G9, G14, G15, G25, G26, G27, E1, G2, G3, G31, P5).
/// </summary>
public sealed class InfoPopoverPageTests
{
    // Tab, info button, popover, the control it explains (if any), and the point its words must keep.
    public static TheoryData<string, string, string, string?, string> Explanations => new()
    {
        { "nav-outgoing", "outgoing-lag-info", "outgoing-lag-hint", "outgoing-lag-limit", "skipped.*not voiced.*does not make translating faster" },
        { "nav-incoming", "incoming-lag-info", "incoming-lag-hint", "incoming-lag-limit", "skipped.*not voiced.*does not make translating faster" },
        { "nav-hotkeys", "hotkeys-administrator-info", "hotkeys-administrator-note", null, "runs as administrator.*TranslationPortal.*administrator too" },
    };

    private static readonly (string Tab, string Button)[] Buttons =
    [
        ("nav-outgoing", "outgoing-lag-info"),
        ("nav-incoming", "incoming-lag-info"), ("nav-hotkeys", "hotkeys-administrator-info"),
    ];

    [Theory]
    [MemberData(nameof(Explanations))]
    public void An_info_button_opens_its_explanation_by_keyboard_or_click_and_every_way_of_leaving_closes_it(
        string tab, string button, string popover, string? control, string point)
    {
        var expected = new { Button = button, Popover = popover, Control = control, Point = point };
        RunAtCssViewport(1280, 800, [
            .. PageState(), Click(tab), Reveal(button),
            Inspect(new { Action = "closed", expected.Button, expected.Popover, expected.Control, expected.Point }),
            PressKey(button, "Enter"), Inspect(new { Action = "open", expected.Button, expected.Popover, expected.Point }),
            PressKey(button, "Escape"), Inspect(new { Action = "closed", expected.Button, expected.Popover, Focus = button }),
            PressKey(button, " "), Inspect(new { Action = "open", expected.Button, expected.Popover, expected.Point }),
            Click(button), Inspect(new { Action = "closed", expected.Button, expected.Popover, Focus = button }),
            Click(button), Inspect(new { Action = "open", expected.Button, expected.Popover, expected.Point }),
            PointerClick("#rail-settings-label"), Inspect(new { Action = "closed", expected.Button, expected.Popover, Focus = "" }),
            PressKey(button, "Enter"), Inspect(new { Action = "open", expected.Button, expected.Popover, expected.Point }),
            FocusId(tab), Inspect(new { Action = "closed", expected.Button, expected.Popover, Focus = tab }),
        ], Inspection);
    }

    [Theory]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    public void Every_explanation_opens_whole_inside_the_window_clear_of_the_rail_and_on_the_roomier_side(
        int width, int height, bool translating)
    {
        // Translating docks the transcript: a strip under the view at 800 wide, a column beside it at 1280.
        var dock = !translating ? "none" : width < 1080 ? "strip" : "beside";
        List<PageStep> steps = [.. PageState(translating), Click("nav-outgoing"), Inspect(new { Action = "dock", Dock = dock })];
        foreach (var (tab, button) in Buttons)
        {
            foreach (var edge in new[] { "start", "end" })
            {
                steps.AddRange([Click(tab), Inspect(new { Action = "placement", Button = button, Edge = edge })]);
            }
        }

        RunAtCssViewport(width, height, [.. steps], Inspection);
    }

    [Fact]
    public void A_scrolling_pane_carries_the_open_explanation_with_its_button_and_closes_it_once_the_button_leaves()
    {
        RunAtCssViewport(800, 580, [
            .. PageState(), Click("nav-outgoing"),
            Inspect(new { Action = "scroll", Button = "outgoing-lag-info", Popover = "outgoing-lag-hint" }),
        ], Inspection);
    }

    [Fact]
    public void The_dock_arriving_under_an_open_explanation_moves_it_with_its_button_or_closes_it()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        var beforeSwitch = app.Sent.Count;
        Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        app.Settle();
        RunAtCssViewport(1280, 800, [
            .. app.Sent.Take(beforeSwitch).Select(Deliver), Click("nav-incoming"), Reveal("incoming-lag-info"),
            Click("incoming-lag-info"), Inspect(new { Action = "dock", Dock = "none" }),
            .. app.Sent.Skip(beforeSwitch).Select(Deliver),
            Inspect(new { Action = "dock", Dock = "beside" }), Inspect(new { Action = "anchored", Button = "incoming-lag-info" }),
        ], Inspection);
    }

    [Fact]
    public void A_chip_menu_and_an_explanation_close_each_other_and_Escape_closes_only_the_explanation()
    {
        RunAtCssViewport(800, 580, [
            .. PageState(), Click("nav-incoming"), Reveal("incoming-lag-info"),
            Click("incoming-lag-info"), Click("engine-chip"),
            Inspect(new { Action = "exchanged", Open = "engine-menu", Closed = "incoming-lag-hint" }),
            Click("incoming-lag-info"), Inspect(new { Action = "exchanged", Open = "incoming-lag-hint", Closed = "engine-menu" }),
            PressKey("incoming-lag-info", "Escape"),
            Inspect(new { Action = "closed", Button = "incoming-lag-info", Popover = "incoming-lag-hint", Focus = "incoming-lag-info" }),
            Inspect(new { Action = "view", Panel = "incoming-view" }),
        ], Inspection);
    }

    [Fact]
    public void An_open_explanation_clear_of_the_docked_line_stays_open_while_the_translation_shows_at_acknowledgment()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Tap(KeyboardKey.F9);
        app.Hold();
        app.Steps.EndRecognize("Test speech");
        app.Steps.EndTranslate("Test translation");
        app.Steps.EndSynthesize();
        app.Settle();

        var entry = app.Entry(1);
        var page = RunAtCssViewport(800, 580, [
            Deliver(app.View.ToJsonString()), Click("nav-outgoing"), Reveal("outgoing-lag-info"),
            Click("outgoing-lag-info"), Inspect(new { Action = "open-at-acknowledgment", Popover = "outgoing-lag-hint" }),
            Deliver(entry.ToJsonString()),
        ], Inspection);

        var ack = page.AcknowledgmentIndex(1, (int)entry["revision"]!);
        Assert.Contains("Test translation", page.ShownWhenPosted[ack], StringComparison.Ordinal);
        Assert.True(page.TranslationVisibleWhenPosted[ack]);
        Assert.False(page.IsHidden("outgoing-lag-hint"));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void The_lines_a_promise_rests_on_stay_in_view_without_a_click(int width, int height)
    {
        RunAtCssViewport(width, height, [
            .. PageState(), Click("nav-outgoing"),
            Inspect(new { Action = "inline", Selector = "#outgoing-original-hint", Words = "microphone beside the translation" }),
            Click("nav-incoming"),
            Inspect(new { Action = "inline", Selector = "#call-app-unchanged-note", Words = "own sound always plays unchanged" }),
            Inspect(new { Action = "inline", Selector = "#listening-hint", Words = "marked Heard and never voiced.*after your first direction switch" }),
            Inspect(new { Action = "row-toggles", Control = "listening" }),
            Click("nav-general"),
            Inspect(new { Action = "inline", Selector = "#general-view p.dim", Words = "never holds your cloud key" }),
            Click("nav-engines"),
            Inspect(new { Action = "inline", Selector = "#local-engine-card > p.dim", Words = "stay on this PC" }),
            Inspect(new { Action = "inline", Selector = "#local-model-hardware", Words = "RTX 4080.*Ryzen 9 9950X3D.*96 GB" }),
            Click("gemini-engine-row"),
            Inspect(new { Action = "inline", Selector = "#gemini-engine-card > p.dim", Words = "only to Google.*charges" }),
        ], Inspection);
    }

    private static PageStep[] PageState(bool translating = false)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        if (translating)
        {
            Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        }

        app.Settle();
        return [.. app.Sent.Select(Deliver)];
    }

    private const string Inspection = """
        const byId = id => document.getElementById(id);
        const box = element => element.getBoundingClientRect();

        function check(condition, message) {
          if (!condition) throw new Error(message);
        }

        function words(element) {
          return element.textContent.replace(/\s+/g, ' ').trim();
        }

        // Points inside the rounded corners, since hit testing follows the border radius.
        function wholeOnTop(element) {
          const r = box(element);
          return [r.left + 10, r.right - 10].every(x => [r.top + 10, r.bottom - 10].every(y => element.contains(document.elementFromPoint(x, y))));
        }

        function checkClosed({ Button, Popover, Control, Point, Focus }) {
          const button = byId(Button);
          const popover = byId(Popover);
          check(button.tagName === 'BUTTON' && button.type === 'button' && button.tabIndex >= 0 && !button.disabled
            && isRenderedVisible(button), '#' + Button + ' is not an enabled button in the tab order');
          check(/^About \S/.test(button.getAttribute('aria-label') || ''), '#' + Button + ' has no name saying what it explains');
          check(!button.hasAttribute('title') && !popover.hasAttribute('title'), '#' + Button + ' explains through a title tooltip');
          check(button.getAttribute('aria-controls') === Popover, '#' + Button + ' does not control #' + Popover);
          check(popover.hidden && !isRenderedVisible(popover) && button.getAttribute('aria-expanded') === 'false',
            '#' + Popover + ' should be closed');
          if (Point) check(new RegExp(Point, 'i').test(words(popover)), '#' + Popover + ' lost its point: ' + words(popover));
          if (Control) {
            const described = (byId(Control).getAttribute('aria-describedby') || '').split(/\s+/);
            check(described.includes(Popover), '#' + Control + ' is not described by #' + Popover);
            for (const id of described) check(byId(id), '#' + Control + ' names a missing description #' + id);
          }
          if (Focus !== undefined) {
            check((document.activeElement?.id || '') === Focus || (Focus === '' && document.activeElement === document.body),
              'Expected focus on #' + Focus + ', found #' + (document.activeElement?.id || document.activeElement?.tagName));
          }
        }

        function checkOpen({ Button, Popover, Point }) {
          const button = byId(Button);
          const popover = byId(Popover);
          check(!popover.hidden && isRenderedVisible(popover) && button.getAttribute('aria-expanded') === 'true',
            '#' + Popover + ' did not open');
          check(!popover.closest('[aria-hidden="true"], [inert]'), '#' + Popover + ' is hidden from a screen reader while open');
          check(new RegExp(Point, 'i').test(words(popover)), '#' + Popover + ' lost its point');
          check(window.standInTextVisible(popover), '#' + Popover + ' words are not all readable');
          check(document.activeElement === button, 'Opening #' + Popover + ' moved focus off its button');
        }

        function checkPlacement({ Button, Edge }) {
          const button = byId(Button);
          const popover = byId(button.getAttribute('aria-controls'));
          button.scrollIntoView({ block: Edge, container: 'nearest' });
          button.click();
          check(!popover.hidden, '#' + Button + ' did not open its popover');
          const p = box(popover);
          const b = box(button);
          const rail = box(document.querySelector('.rail'));
          check(p.left >= 0 && p.top >= 0 && p.right <= innerWidth && p.bottom <= innerHeight,
            '#' + popover.id + ' leaves the ' + innerWidth + 'x' + innerHeight + ' window at ' + JSON.stringify(p));
          check(p.left >= rail.right, '#' + popover.id + ' overlaps the rail');
          check(wholeOnTop(popover) && window.standInTextVisible(popover), '#' + popover.id + ' is clipped or covered');
          check(popover.scrollHeight <= popover.clientHeight + 1, '#' + popover.id + ' cuts its words at ' + innerHeight + 'px');
          // A lag limit's stepper under the button stays uncovered by its explanation.
          const stepper = button.closest('.field')?.querySelector('.stepper-input');
          if (stepper) {
            const s = box(stepper);
            check(p.bottom <= s.top + 1 || p.top >= s.bottom - 1, '#' + popover.id + ' covers its own stepper');
          }
          const roomAbove = b.top;
          const roomBelow = innerHeight - (stepper ? Math.max(b.bottom, box(stepper).bottom) : b.bottom);
          const above = p.bottom <= b.top + 1;
          check(above || p.top >= b.bottom - 1, '#' + popover.id + ' covers its own button');
          if (above) check(roomAbove > roomBelow, '#' + popover.id + ' opened above with more room below');
          else check(popover.scrollHeight + 12 <= roomBelow || roomBelow >= roomAbove, '#' + popover.id + ' stayed below, cut short, with more room above');
          if (Edge === 'end' && roomBelow < p.height + 12) check(above, '#' + popover.id + ' did not flip above its button');
          button.click();
          check(popover.hidden, '#' + Button + ' did not close on a second click');
        }

        function checkScroll({ Button, Popover }) {
          const button = byId(Button);
          const popover = byId(Popover);
          const pane = button.closest('.page');
          check(pane.scrollHeight > pane.clientHeight, 'The pane holding #' + Button + ' does not scroll at ' + innerHeight + 'px');
          button.scrollIntoView({ block: 'center', container: 'nearest' });
          button.click();
          const gap = box(popover).top - box(button).top;
          const before = box(button).top;
          // Scroll whichever way the pane has room: a centred button may sit near either end of a short scroll range.
          pane.scrollTop += pane.scrollTop + pane.clientHeight + 40 <= pane.scrollHeight ? 40 : -40;
          pane.dispatchEvent(new Event('scroll'));
          check(Math.abs(box(button).top - before) > 20, 'The pane did not move #' + Button);
          check(!popover.hidden && Math.abs(box(popover).top - box(button).top - gap) < 1,
            '#' + Popover + ' stayed behind when the pane scrolled');
          pane.scrollTop = 0;
          if (box(button).top < box(pane).bottom) pane.scrollTop = pane.scrollHeight;
          pane.dispatchEvent(new Event('scroll'));
          check(box(button).bottom <= box(pane).top || box(button).top >= box(pane).bottom, '#' + Button + ' is still in the pane');
          check(popover.hidden && button.getAttribute('aria-expanded') === 'false',
            '#' + Popover + ' stayed open after its button scrolled out of the pane');
        }

        function inspectPage(expected) {
          const { Action } = expected;
          if (Action === 'closed') {
            checkClosed(expected);
          } else if (Action === 'open') {
            checkOpen(expected);
          } else if (Action === 'placement') {
            checkPlacement(expected);
          } else if (Action === 'scroll') {
            checkScroll(expected);
          } else if (Action === 'dock') {
            const dock = byId('live-transcript-dock');
            const pane = box(document.querySelector('[data-panel]:not([hidden]) > .page'));
            const placed = !isRenderedVisible(dock) ? 'none' : box(dock).left >= pane.right - 1 ? 'beside' : box(dock).top >= pane.bottom - 1 ? 'strip' : 'over';
            check(placed === expected.Dock, 'Expected the transcript dock ' + expected.Dock + ', found ' + placed);
          } else if (Action === 'anchored') {
            const button = byId(expected.Button);
            const popover = byId(button.getAttribute('aria-controls'));
            if (!popover.hidden) {
              const p = box(popover);
              const b = box(button);
              check(p.left >= 0 && p.top >= 0 && p.right <= innerWidth && p.bottom <= innerHeight && b.top >= 0 && b.bottom <= innerHeight,
                '#' + popover.id + ' or its button left the window after the layout changed');
              const stepper = button.closest('.field')?.querySelector('.stepper-input');
              const under = Math.max(b.bottom, stepper ? box(stepper).bottom : b.bottom);
              check(Math.abs(p.top - under - 4) < 1 || Math.abs(p.bottom - b.top + 4) < 1, '#' + popover.id + ' stayed behind its button');
            }
          } else if (Action === 'exchanged') {
            check(!byId(expected.Open).hidden, '#' + expected.Open + ' did not open');
            check(byId(expected.Closed).hidden, '#' + expected.Closed + ' stayed open beside #' + expected.Open);
          } else if (Action === 'row-toggles') {
            // The blank between the switch's title and the switch still belongs to the switch's label, as the whole row does.
            const label = document.querySelector('label[for="' + expected.Control + '"]');
            label.scrollIntoView({ block: 'center' });
            const b = box(label);
            const control = byId(expected.Control).closest('.switch-wrap');
            const x = (b.right + box(control).left) / 2;
            const hit = document.elementFromPoint(x, b.top + b.height / 2);
            check(hit?.closest('label')?.htmlFor === expected.Control, 'The row beside #' + label.textContent + ' no longer toggles #' + expected.Control);
          } else if (Action === 'view') {
            check(isRenderedVisible(byId(expected.Panel)), 'Escape left #' + expected.Panel);
          } else if (Action === 'open-at-acknowledgment') {
            const popover = byId(expected.Popover);
            check(!popover.hidden, '#' + expected.Popover + ' did not open before the translation');
            const webview = window.chrome.webview;
            const post = webview.postMessage.bind(webview);
            webview.postMessage = message => {
              if (message.type === 'acknowledged') check(!popover.hidden, '#' + expected.Popover + ' closed for a translation it does not cover');
              post(message);
            };
          } else if (Action === 'inline') {
            const meaning = new RegExp(expected.Words, 'i');
            const line = [...document.querySelectorAll(expected.Selector)].find(item => meaning.test(words(item)));
            check(line && isRenderedVisible(line) && !line.closest('.info-popover'), 'No line in view says ' + expected.Words);
            line.scrollIntoView({ block: 'center', container: 'nearest' });
            check(window.standInTextVisible(line), 'The line saying ' + expected.Words + ' cannot be read without a click');
          } else {
            throw new Error('Unknown inspection ' + Action);
          }
        }
        """;
}
