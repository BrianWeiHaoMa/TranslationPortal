using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// "The chip sizes to its name, 208 to 400 px; below 1080 px the chips drop their caption lines and join the switches
/// on one row", and "one left edge for every view when the window is wide": through the composed app and the shipped
/// page, with Listening and Listening paused shown beside one and two profiles. From the smallest admitted window up
/// the header is one toolbar on its own surface in both themes, its chips as tall as the switches and level with them,
/// at rest, hovered, opened by a real click and closed by Escape (G32).
/// </summary>
public sealed class HeaderRowAndLeftEdgePageTests
{
    private const string Separate = "Work calls – Mandarin";
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    [Theory]
    [InlineData(800, 580, false, false)]
    [InlineData(800, 580, false, true)]
    [InlineData(800, 580, true, false)]
    [InlineData(800, 580, true, true)]
    [InlineData(1080, 580, false, true)]
    [InlineData(1080, 580, true, false)]
    [InlineData(1080, 580, true, true)]
    public void Below_and_at_1080_the_header_is_one_row_of_separate_targets_inside_the_window(int width, int height, bool separate, bool paused)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        if (separate)
        {
            var other = app.Settings.CreateProfile(Separate, Language.MandarinChinese, Language.English, "").ProfileId!;
            Assert.True(app.Settings.SelectIncomingProfile(other).IsSaved);
        }

        Assert.True(app.Settings.SetListening(true).IsSaved);
        if (!paused)
        {
            Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
            app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        }

        app.PageLoaded();
        Assert.True((bool)app.PageAsks("pass-through", 1)["accepted"]!);
        app.Settle();
        Assert.Equal(!paused, (bool)app.View["incoming"]!["listeningActive"]!);

        // Listening paused shows once the listening warning is dismissed.
        PageStep[] dismiss = paused ? [Inspect(new { dismiss = "listening-missing" })] : [];
        RunAtCssViewport(width, height, [.. app.Sent.Select(Deliver), .. dismiss, Inspect(new { row = true, listening = paused ? "listening-blocked-summary" : "listening-indicator", separate })], Inspection);
    }

    [Theory]
    [InlineData(1100, 720, false)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    [InlineData(1920, 1009, false)]
    [InlineData(1920, 1009, true)]
    public void From_1100_the_Profile_chip_grows_to_show_its_names_whole_up_to_400(int width, int height, bool separate)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        if (separate)
        {
            var other = app.Settings.CreateProfile(Separate, Language.MandarinChinese, Language.English, "").ProfileId!;
            Assert.True(app.Settings.SelectIncomingProfile(other).IsSaved);
        }

        app.PageLoaded();
        var longName = app.Settings.CreateProfile("International customer support with simultaneous interpretation in Mandarin", Language.Japanese, Language.English, "").ProfileId!;
        app.Settle();
        var named = app.Sent.Count;
        Assert.True(app.Settings.SelectProfile(longName).IsSaved);
        app.Settle();

        RunAtCssViewport(width, height,
            [
                .. app.Sent.Take(named).Select(Deliver),
                Inspect(new { whole = true, separate }),
                .. app.Sent.Skip(named).Select(Deliver),
                Inspect(new { capped = true }),
            ], Inspection);
    }

    public static TheoryData<string, int, int, bool> ToolbarCases()
    {
        TheoryData<string, int, int, bool> cases = new();
        foreach (var (width, height) in new[] { (1280, 800), (1080, 720), (800, 580), (853, 533) })
        {
            cases.Add("dark", width, height, false);
            cases.Add("light", width, height, true);
        }

        cases.Add("light", 800, 580, false);
        cases.Add("dark", 800, 580, true);
        return cases;
    }

    [Theory]
    [MemberData(nameof(ToolbarCases))]
    public void From_800_the_header_is_a_toolbar_whose_chips_match_the_switches_height_and_row(string theme, int width, int height, bool separate)
    {
        using var app = Translating(theme, separate);
        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Toolbar, page =>
        {
            Assert.Equal(theme, page.Evaluate<string>("document.documentElement.dataset.theme"));
            Assert.Equal(separate, page.Evaluate<bool>("!!document.querySelector('#profile-chip .name.is-split')"));
            var found = page.Evaluate<List<string>>("tpToolbar.faults('at rest')");
            var chip = page.Evaluate<double[]>("tpToolbar.centre('#engine-chip')");
            page.Move(chip[0], chip[1]);
            found.AddRange(page.Evaluate<List<string>>("tpToolbar.faults('hovering Engine')"));
            page.ClickId("profile-chip");
            Assert.False(page.Evaluate<bool>("document.getElementById('profile-menu').hidden"), "The profile menu did not open");
            found.AddRange(page.Evaluate<List<string>>("tpToolbar.faults('Profile open')"));
            page.Key("Escape", 27);
            Assert.True(page.Evaluate<bool>("document.getElementById('profile-menu').hidden"), "Escape left the profile menu open");
            found.AddRange(page.Evaluate<List<string>>("tpToolbar.faults('after Escape')"));
            found.AddRange(page.Evaluate<List<string>>("tpToolbar.focusRing('#profile-chip')"));
            return found;
        });

        Assert.True(faults.Count == 0, $"{theme} {width}x{height} separate {separate}:\n" + string.Join("\n", faults));
    }

    [Theory]
    [InlineData("dark", 1280, 800)]
    [InlineData("light", 800, 580)]
    [InlineData("dark", 853, 533)]
    public void A_resting_confirmation_leaves_every_header_control_its_whole_box_under_the_pointer(string theme, int width, int height)
    {
        using var app = Translating(theme, separate: false);
        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Toolbar, page =>
        {
            // A profile picked from the header's menu by pointer is confirmed in a toast; Escape closes the menu, so the
            // toast rests in its band at the header's lower edge.
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-item-1");
            page.Relay(app, 0);
            page.Key("Escape", 27);
            Assert.Equal(1, page.Evaluate<int>("document.querySelectorAll('#toasts .toast').length"));
            var found = page.Evaluate<List<string>>("tpToolbar.uncovered()");

            // The Engine chip's lowest row, where the toast lies nearest, opens its menu and leaves the toast alone.
            var low = page.Evaluate<double[]>("tpToolbar.lowEdge('#engine-chip')");
            page.Move(low[0], low[1]);
            page.Press(low[0], low[1]);
            page.Release(low[0], low[1]);
            if (page.Evaluate<bool>("document.getElementById('engine-menu').hidden"))
            {
                found.Add($"a click at {low[0]},{low[1]} on the Engine chip's lowest row did not open its menu");
            }

            if (page.Evaluate<int>("document.querySelectorAll('#toasts .toast').length") != 1)
            {
                found.Add("a click on the Engine chip closed the confirmation");
            }

            return found;
        });

        Assert.True(faults.Count == 0, $"{theme} {width}x{height}:\n" + string.Join("\n", faults));
    }

    /// <summary>
    /// Everything present in <paramref name="theme"/>, Listening active for a call app, a second profile (Incoming's own
    /// when <paramref name="separate"/>), and the outgoing direction translating.
    /// </summary>
    private static AppRig Translating(string theme, bool separate)
    {
        var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTheme(theme == "dark" ? ThemeChoice.Dark : ThemeChoice.Light).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        var other = app.Settings.CreateProfile(Separate, Language.MandarinChinese, Language.English, "").ProfileId!;
        if (separate)
        {
            Assert.True(app.Settings.SelectIncomingProfile(other).IsSaved);
        }

        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        app.Settle();
        return app;
    }

    [Fact]
    public void A_wide_window_gives_headings_tabs_and_cards_one_left_edge()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        RunAtCssViewport(1920, 1009, [.. app.Sent.Select(Deliver), Inspect(new { edges = true })], Inspection);
    }

    private const string Inspection = """
        function inspectPage({ dismiss, row, listening, separate, whole, capped, edges }) {
          const fail = (message) => { throw new Error(message + ' at ' + innerWidth + 'x' + innerHeight); };
          const box = (element) => element.getBoundingClientRect();
          const shown = (element) => Boolean(element && element.getClientRects().length && !element.closest('[hidden]'));
          if (dismiss) {
            document.querySelector('#' + dismiss + ' .message-close').click();
            return;
          }
          const header = document.querySelector('header.status');
          if (row) {
            const indicator = document.getElementById(listening);
            if (!shown(indicator) || !window.standInTextVisible(indicator)) fail('#' + listening + ' is not shown whole');
            const main = ['.mode', '.incoming-mode', '#engine-chip', '#profile-chip'].map((selector) => box(header.querySelector(selector)));
            for (let i = 1; i < main.length; i++) {
              if (Math.min(main[i - 1].bottom, main[i].bottom) <= Math.max(main[i - 1].top, main[i].top) || main[i - 1].right > main[i].left) {
                fail('The switches and chips are not one row in order: ' + JSON.stringify(main.map((each) => [each.left, each.top, each.width])));
              }
            }
            if (innerWidth < 1080 && box(header).height > 72) fail('The header is ' + box(header).height + 'px tall');
            const targets = [...header.querySelectorAll('button')].filter(shown);
            for (const target of targets) {
              const rect = box(target);
              if (rect.left < 0 || rect.right > innerWidth || rect.top < 0) fail((target.id || target.textContent) + ' is outside the window');
              const hit = document.elementFromPoint(rect.left + rect.width / 2, rect.top + rect.height / 2);
              if (!target.contains(hit)) fail((target.id || target.textContent) + ' is covered by ' + (hit?.id || hit?.className));
              for (const other of targets) {
                if (other === target) continue;
                const second = box(other);
                if (Math.min(rect.right, second.right) > Math.max(rect.left, second.left) && Math.min(rect.bottom, second.bottom) > Math.max(rect.top, second.top)) {
                  fail((target.id || target.textContent) + ' overlaps ' + (other.id || other.textContent));
                }
              }
            }
            if (separate && document.querySelectorAll('#active-profile .profile-direction').length !== 2) fail('The chip does not show both profiles');
            // A keyboard focus ring on Listening paused is drawn whole inside the window and over no other target.
            const summary = document.getElementById('listening-blocked-summary');
            if (listening === 'listening-blocked-summary') {
              summary.focus({ focusVisible: true });
              const style = getComputedStyle(summary);
              if (!summary.matches(':focus-visible') || style.outlineStyle === 'none') fail('Listening paused shows no focus ring');
              const reach = parseFloat(style.outlineOffset) + parseFloat(style.outlineWidth);
              const rect = box(summary);
              const ring = { left: rect.left - reach, top: rect.top - reach, right: rect.right + reach, bottom: rect.bottom + reach };
              if (ring.top < 0 || ring.right > innerWidth) fail('Listening paused\'s focus ring leaves the window: ' + JSON.stringify(ring));
              for (const other of targets.filter((target) => target !== summary)) {
                const second = box(other);
                if (Math.min(ring.right, second.right) > Math.max(ring.left, second.left) && Math.min(ring.bottom, second.bottom) > Math.max(ring.top, second.top)) {
                  fail('Listening paused\'s focus ring lies over ' + (other.id || other.textContent));
                }
              }
              summary.blur();
            }
          }
          const chip = document.getElementById('profile-chip');
          if (whole) {
            const width = box(chip).width;
            if (width < 208 || width > 400) fail('The Profile chip is ' + width + 'px wide');
            const names = separate ? [...chip.querySelectorAll('.direction-name')] : [document.getElementById('active-profile')];
            if (names.length !== (separate ? 2 : 1)) fail('Expected ' + (separate ? 2 : 1) + ' names');
            for (const name of names) {
              if (name.scrollWidth > name.clientWidth || !window.standInTextVisible(name)) fail('"' + name.textContent + '" is clipped');
            }
          }
          if (capped) {
            const width = box(chip).width;
            if (Math.abs(width - Math.min(400, box(chip.parentElement).width)) > 0.5) fail('A long name leaves the chip ' + width + 'px wide');
            if (box(chip).right > box(header).right) fail('The Profile chip leaves the header');
          }
          if (edges) {
            const lefts = {};
            for (const nav of ['nav-profiles', 'nav-engines', 'nav-audio-devices', 'nav-outgoing']) {
              document.getElementById(nav).click();
              const panel = [...document.querySelectorAll('[data-panel]')].find(shown);
              const page = panel.matches('.page') ? panel : panel.querySelector('.page');
              const parts = [...page.children].filter(shown).slice(0, 3);
              lefts[nav] = parts.map((part) => Math.round(box(part).left * 10) / 10);
              if (parts.some((part) => box(part).width > 1120.5)) fail(nav + ' content is wider than 1120px');
            }
            const all = Object.values(lefts).flat();
            if (all.some((left) => left !== all[0])) fail('The views do not share one left edge: ' + JSON.stringify(lefts));
          }
        }
        """;

    private const string Toolbar = """
        window.tpToolbar = (() => {
          const box = element => element.getBoundingClientRect();
          const shown = element => !!element && element.getClientRects().length > 0 && element.checkVisibility({ visibilityProperty: true });
          const name = element => element.id ? '#' + element.id : element.tagName.toLowerCase() + '.' + [...element.classList].join('.');
          function resolved(token) {
            const probe = document.createElement('div');
            probe.style.backgroundColor = 'var(' + token + ')';
            document.querySelector('.window').append(probe);
            const value = getComputedStyle(probe).backgroundColor;
            probe.remove();
            return value;
          }
          function faults(state) {
            const found = [];
            const fail = message => found.push(state + ': ' + message + ' at ' + innerWidth + 'x' + innerHeight);
            const header = document.querySelector('header.status');
            const background = getComputedStyle(header).backgroundColor;
            const page = getComputedStyle(document.body).backgroundColor;
            if (background !== resolved('--header-bg') || !/^rgb\(/.test(background) || background === page) {
              fail('the header paints ' + background + ' over the page\'s ' + page + ', not its own opaque surface');
            }
            const controls = [...header.querySelectorAll('.segmented, .chip')].filter(shown);
            if (controls.length !== 4) fail('expected two switches and two chips, saw ' + controls.map(name).join(', '));
            const first = box(controls[0]);
            for (const control of controls) {
              const rect = box(control);
              if (Math.abs(rect.height - 36) > 0.5) fail(name(control) + ' is ' + rect.height + ' px tall');
              if (Math.abs(rect.top - first.top) > 0.5 || Math.abs(rect.bottom - first.bottom) > 0.5) {
                fail(name(control) + ' spans ' + rect.top + '-' + rect.bottom + ', the Outgoing switch ' + first.top + '-' + first.bottom);
              }
            }
            return found;
          }
          function centre(selector) {
            const rect = box(document.querySelector(selector));
            return [rect.left + rect.width / 2, rect.top + rect.height / 2];
          }
          // Every shown header button answers the pointer along its lowest row, edge to edge.
          function uncovered() {
            const found = [];
            for (const button of [...document.querySelectorAll('header.status button')].filter(shown)) {
              const rect = box(button);
              // Inside the rounded corners: the lowest row's ends belong to the frame around it.
              for (const x of [rect.left + 10, (rect.left + rect.right) / 2, rect.right - 10]) {
                const hit = document.elementFromPoint(x, rect.bottom - 1);
                if (!button.contains(hit)) found.push(name(button) + ' at ' + x + ',' + (rect.bottom - 1) + ' is covered by ' + (hit ? name(hit) : 'nothing') + ' at ' + innerWidth + 'x' + innerHeight);
              }
            }
            return found;
          }
          // The chip's lowest row, under the toast's close button where the two share a column.
          function lowEdge(selector) {
            const rect = box(document.querySelector(selector));
            const close = document.querySelector('#toasts .toast-close');
            const middle = close ? (box(close).left + box(close).right) / 2 : (rect.left + rect.right) / 2;
            return [Math.min(Math.max(middle, rect.left + 10), rect.right - 10), rect.bottom - 1];
          }
          function focusRing(selector) {
            const element = document.querySelector(selector);
            const style = getComputedStyle(element);
            if (document.activeElement !== element) return [selector + ' does not hold focus after Escape'];
            return style.outlineStyle === 'solid' && parseFloat(style.outlineWidth) >= 2 ? [] : [selector + ' shows no focus ring after Escape'];
          }
          return { faults, centre, uncovered, lowEdge, focusRing };
        })();
        """;
}
