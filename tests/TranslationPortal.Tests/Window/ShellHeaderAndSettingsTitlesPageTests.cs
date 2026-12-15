using System.Text.Json;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The persistent shell around every view (G18, G26, G32): the status header's words start below the outgoing mode's
/// band at its thickest without the header growing; a confirmation toast rests wholly between the header's lower edge
/// and the view, its close button's reach included, covering no title, pane or control, from 520 px high; on a shorter
/// client the panes keep their height and the toast keeps to the header's lower edge, operable under a dialog; and every
/// Settings view opens with its own title. Operated in
/// headless Edge with real pointer and keys, the composed app supplying the view.
/// </summary>
public sealed class ShellHeaderAndSettingsTitlesPageTests
{
    private const string Second = "Partner desk in Shanghai";
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    public static TheoryData<string, int, int, bool> HeaderCases() => new()
    {
        { "dark", 1280, 800, false }, { "light", 1080, 720, false }, { "dark", 1000, 640, false }, { "light", 1000, 640, true },
        { "light", 800, 580, false }, { "dark", 800, 580, true }, { "dark", 853, 533, false }, { "light", 960, 600, true },
    };

    [Theory]
    [MemberData(nameof(HeaderCases))]
    public void The_header_words_start_below_the_thickest_mode_band_and_the_header_keeps_its_height(string theme, int width, int height, bool paused)
    {
        using var app = Translating(theme, ownVoice: true, callApp: !paused);
        // The push-to-talk key held down while the user's own voice reaches the call: the band at its thickest.
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(300));
        app.Settle();
        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            Assert.Equal(13.0, page.Evaluate<double>("document.getElementById('mode-band').getBoundingClientRect().height"), 1);
            if (paused)
            {
                // Listening paused shows once the listening warning is dismissed by its close button.
                var close = page.Evaluate<double[]>("tpShellLooks.centre('#listening-missing .message-close')");
                page.Move(close[0], close[1]);
                page.Press(close[0], close[1]);
                page.Release(close[0], close[1]);
                Assert.True(page.Evaluate<bool>("tpShellLooks.shown(document.getElementById('listening-blocked-summary'))"), "Listening paused is not shown");
            }

            var found = page.Evaluate<List<string>>("tpShellLooks.header('at rest')");
            var chip = page.Evaluate<double[]>("tpShellLooks.centre('#engine-chip')");
            page.Move(chip[0], chip[1]);
            found.AddRange(page.Evaluate<List<string>>("tpShellLooks.header('hovering Engine')"));
            page.ClickId("profile-chip");
            Assert.False(page.Evaluate<bool>("document.getElementById('profile-menu').hidden"), "The profile menu did not open");
            page.Key("Escape", 27);
            Assert.True(page.Evaluate<bool>("document.getElementById('profile-menu').hidden"), "Escape left the profile menu open");
            found.AddRange(page.Evaluate<List<string>>("tpShellLooks.header('after Escape')"));
            return found;
        });

        Assert.True(faults.Count == 0, $"{theme} {width}x{height} paused {paused}:\n" + string.Join("\n", faults));
    }

    public static TheoryData<string, int, int, string> BandCases() => new()
    {
        { "dark", 1280, 800, "nav-session" }, { "light", 1280, 800, "nav-profiles" }, { "dark", 1280, 800, "nav-outgoing" },
        { "light", 800, 580, "nav-session" }, { "dark", 800, 580, "nav-profiles" }, { "light", 800, 580, "nav-general" },
        { "dark", 853, 533, "nav-session" }, { "light", 853, 533, "nav-voices" },
        { "light", 1024, 520, "nav-session" }, { "dark", 800, 520, "nav-hotkeys" },
    };

    [Theory]
    [MemberData(nameof(BandCases))]
    public void From_520_high_a_resting_toast_lies_wholly_between_the_header_and_the_view_covering_nothing(string theme, int width, int height, string view)
    {
        using var app = Translating(theme, ownVoice: false, callApp: true);
        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ClickId(view);
            RaiseToast(page, app);
            var away = page.Evaluate<double[]>("tpShellLooks.away()");
            page.Move(away[0], away[1]);
            var found = page.Evaluate<List<string>>("tpShellLooks.band()");

            // The close button takes a real click across its reach, nearest the header, and nothing under it does.
            var reach = page.Evaluate<double[]>("tpShellLooks.closeReachTop()");
            page.Move(reach[0], reach[1]);
            page.Press(reach[0], reach[1]);
            page.Release(reach[0], reach[1]);
            if (page.Evaluate<int>("document.querySelectorAll('#toasts .toast').length") != 0)
            {
                found.Add($"a click at {reach[0]},{reach[1]}, the top of the close button's reach, left the toast open");
            }

            return found;
        });

        Assert.True(faults.Count == 0, $"{theme} {width}x{height} {view}:\n" + string.Join("\n", faults));
    }

    public static TheoryData<string, int, int, string> ShortCases() => new()
    {
        { "dark", 776, 468, "nav-session" }, { "light", 739, 457, "nav-profiles" }, { "light", 533, 387, "nav-session" },
        { "dark", 533, 387, "nav-general" }, { "light", 680, 480, "nav-voices" }, { "light", 533, 387, "nav-hotkeys" },
    };

    [Theory]
    [MemberData(nameof(ShortCases))]
    public void Below_520_high_the_panes_keep_their_height_and_a_toast_keeps_to_the_header_edge(string theme, int width, int height, string view)
    {
        using var app = Translating(theme, ownVoice: false, callApp: true);
        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ClickId(view);
            RaiseToast(page, app);
            var away = page.Evaluate<double[]>("tpShellLooks.away()");
            page.Move(away[0], away[1]);
            var found = page.Evaluate<List<string>>("tpShellLooks.short()");
            var padding = page.Evaluate<double>("tpShellLooks.viewTopPadding()");
            if (padding > 8)
            {
                found.Add($"the view's top padding is {padding} px under 520 px high");
            }

            return found;
        });

        Assert.True(faults.Count == 0, $"{theme} {width}x{height} {view}:\n" + string.Join("\n", faults));
    }

    public static TheoryData<string, int, int, string> WideShortCases() => new()
    {
        { "dark", 800, 519, "nav-session" }, { "light", 853, 512, "nav-hotkeys" }, { "dark", 960, 480, "nav-general" },
        { "light", 1024, 519, "nav-profiles" }, { "dark", 1280, 500, "nav-session" }, { "light", 961, 470, "nav-voices" },
    };

    [Theory]
    [MemberData(nameof(WideShortCases))]
    public void From_800_wide_below_520_high_a_toast_leaves_the_header_controls_their_clicks_and_the_panes_their_height(string theme, int width, int height, string view)
    {
        using var app = Translating(theme, ownVoice: false, callApp: true);
        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ClickId(view);
            RaiseToast(page, app);
            var away = page.Evaluate<double[]>("tpShellLooks.away()");
            page.Move(away[0], away[1]);
            var found = page.Evaluate<List<string>>("tpShellLooks.wideShort()");

            // Each chip's lowest row still opens its menu under a real click while the toast rests below it.
            foreach (var (chip, menu) in new[] { ("engine-chip", "engine-menu"), ("profile-chip", "profile-menu") })
            {
                var point = page.Evaluate<double[]>($"tpShellLooks.lowestRow('#{chip}')");
                page.Move(point[0], point[1]);
                page.Press(point[0], point[1]);
                page.Release(point[0], point[1]);
                if (page.Evaluate<bool>($"document.getElementById('{menu}').hidden"))
                {
                    found.Add($"a click at {point[0]},{point[1]}, #{chip}'s lowest row, left #{menu} closed at {width}x{height}");
                }

                page.Key("Escape", 27);
            }

            var reach = page.Evaluate<double[]>("tpShellLooks.closeReachTop()");
            page.Move(reach[0], reach[1]);
            page.Press(reach[0], reach[1]);
            page.Release(reach[0], reach[1]);
            if (page.Evaluate<int>("document.querySelectorAll('#toasts .toast').length") != 0)
            {
                found.Add($"a click at {reach[0]},{reach[1]}, the top of the close button's reach, left the toast open at {width}x{height}");
            }

            return found;
        });

        Assert.True(faults.Count == 0, $"{theme} {width}x{height} {view}:\n" + string.Join("\n", faults));
    }

    [Theory]
    [InlineData("light", 533, 387)]
    [InlineData("dark", 776, 468)]
    [InlineData("dark", 799, 519)]
    [InlineData("dark", 800, 580)]
    public void Under_an_open_dialog_a_toast_stays_operable_and_clear_of_the_dialogs_buttons(string theme, int width, int height)
    {
        using var app = Translating(theme, ownVoice: false, callApp: true);
        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            page.ClickId("nav-profiles");
            RaiseToast(page, app);
            page.ClickId("new-profile");
            Assert.True(page.Evaluate<bool>("tpShellLooks.shown(document.getElementById('profile-editor'))"), "New profile did not open the editor");
            var found = page.Evaluate<List<string>>("tpShellLooks.underDialog()");

            // Its close button still takes a real click.
            var close = page.Evaluate<double[]>("tpShellLooks.centre('#toasts .toast-close')");
            page.Move(close[0], close[1]);
            page.Press(close[0], close[1]);
            page.Release(close[0], close[1]);
            if (page.Evaluate<int>("document.querySelectorAll('#toasts .toast').length") != 0)
            {
                found.Add($"a click on the close button at {close[0]},{close[1]} under the dialog left the toast open");
            }

            return found;
        });

        Assert.True(faults.Count == 0, $"{theme} {width}x{height}:\n" + string.Join("\n", faults));
    }

    public static TheoryData<string, int, int> TitleSizes() => new()
    {
        { "dark", 1280, 800 }, { "light", 800, 580 }, { "dark", 853, 533 }, { "light", 533, 387 },
    };

    [Theory]
    [MemberData(nameof(TitleSizes))]
    public void Every_Settings_view_opens_with_its_own_title_and_scrolls_to_its_last_control(string theme, int width, int height)
    {
        (string Rail, string Panel)[] views =
        [
            ("nav-profiles", "profiles-view"), ("nav-engines", "engines-view"), ("nav-audio-devices", "audio-devices-view"),
            ("nav-outgoing", "outgoing-view"), ("nav-incoming", "incoming-view"), ("nav-hotkeys", "hotkeys-view"),
            ("nav-voices", "voices-view"), ("nav-general", "general-view"),
        ];
        using var app = Translating(theme, ownVoice: false, callApp: true);
        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], Script, page =>
        {
            var found = new List<string>();
            foreach (var (rail, panel) in views)
            {
                page.ClickId(rail);
                var away = page.Evaluate<double[]>("tpShellLooks.away()");
                page.Move(away[0], away[1]);
                // Profiles reveals the selected profile on entry; the wheel brings any view back to its top first.
                var over = page.Evaluate<double[]>($"tpShellLooks.centre('#{panel} .page')");
                for (var turn = 0; turn < 8 && !page.Evaluate<bool>($"tpShellLooks.atTop({Js(panel)})"); turn++)
                {
                    page.Wheel(over[0], over[1], -600);
                    page.Evaluate<bool>($"tpShellLooks.settled({Js(panel)})");
                }

                found.AddRange(page.Evaluate<List<string>>($"tpShellLooks.title({Js(rail)}, {Js(panel)})"));

                // Where the title is new, the wheel over the page still reaches its lowest control, whole inside the page.
                if (panel is "profiles-view" or "engines-view" or "audio-devices-view")
                {
                    continue;
                }

                for (var turn = 0; turn < 8 && !page.Evaluate<bool>($"tpShellLooks.atEnd({Js(panel)})"); turn++)
                {
                    page.Wheel(over[0], over[1], 600);
                    page.Evaluate<bool>($"tpShellLooks.settled({Js(panel)})");
                }

                found.AddRange(page.Evaluate<List<string>>($"tpShellLooks.lastControl({Js(panel)})"));
            }

            return found;
        });

        Assert.True(faults.Count == 0, $"{theme} {width}x{height}:\n" + string.Join("\n", faults));
    }

    // A second profile picked from the header's menu by pointer is confirmed in a toast; Escape closes the menu, so the
    // toast rests in its place for the window's size.
    private static void RaiseToast(PointerSession page, AppRig app)
    {
        page.ClickId("profile-chip");
        page.ClickId("profile-menu-item-1");
        page.Relay(app, 0);
        page.Key("Escape", 27);
        Assert.True(page.Evaluate<bool>("document.getElementById('profile-menu').hidden"), "Escape left the profile menu open");
        Assert.Equal(1, page.Evaluate<int>("document.querySelectorAll('#toasts .toast').length"));
    }

    /// <summary>
    /// Everything present in <paramref name="theme"/>, Listening on (active when <paramref name="callApp"/> chooses a
    /// running call app), a second profile, and the outgoing direction translating, with the user's own voice audible
    /// when <paramref name="ownVoice"/>.
    /// </summary>
    private static AppRig Translating(string theme, bool ownVoice, bool callApp)
    {
        var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTheme(theme == "dark" ? ThemeChoice.Dark : ThemeChoice.Light).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        if (callApp)
        {
            Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
            app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        }

        Assert.True(app.Settings.SetOutgoingOriginalVolume(ownVoice ? 0.5 : 0).IsSaved);
        app.Settings.CreateProfile(Second, Language.MandarinChinese, Language.English, "");
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        app.Settle();
        return app;
    }

    private static string Js(string text) => JsonSerializer.Serialize(text);

    private const string Script = """
        window.tpShellLooks = (() => {
          const where = () => innerWidth + 'x' + innerHeight;
          const shown = element => !!element && element.getClientRects().length > 0 && element.checkVisibility({ visibilityProperty: true });
          const box = element => element.getBoundingClientRect();
          const name = element => element.id ? '#' + element.id : element.tagName.toLowerCase() + '.' + [...element.classList].join('.');
          const overlaps = (a, b) => a.left < b.right - 0.5 && b.left < a.right - 0.5 && a.top < b.bottom - 0.5 && b.top < a.bottom - 0.5;
          const header = () => document.querySelector('header.status');
          const view = () => document.querySelector('main.view, .view');
          // The part of an element its scrolling and clipping ancestors leave in sight.
          function seen(element) {
            const rect = box(element);
            let left = Math.max(rect.left, 0), top = Math.max(rect.top, 0), right = Math.min(rect.right, innerWidth), bottom = Math.min(rect.bottom, innerHeight);
            for (let above = element.parentElement; above; above = above.parentElement) {
              const style = getComputedStyle(above);
              if (/(auto|scroll|hidden|clip)/.test(style.overflowX + ' ' + style.overflowY)) {
                const outer = box(above);
                left = Math.max(left, outer.left); top = Math.max(top, outer.top); right = Math.min(right, outer.right); bottom = Math.min(bottom, outer.bottom);
              }
            }
            return right - left > 0.5 && bottom - top > 0.5 ? { left, top, right, bottom } : null;
          }
          function textTop(element) {
            const range = document.createRange();
            range.selectNodeContents(element);
            const lines = [...range.getClientRects()].filter(rect => rect.width > 0);
            return lines.length ? Math.min(...lines.map(rect => rect.top)) : Infinity;
          }
          function headerFaults(state) {
            const faults = [];
            const fail = message => faults.push(state + ': ' + message + ' at ' + where());
            const status = header();
            const tall = box(status).height;
            const allowed = innerWidth > 960 ? 69 : 68;
            if (tall > allowed + 0.01) fail('the header is ' + tall + ' px tall, more than ' + allowed);
            const controls = [...status.querySelectorAll('.segmented, .chip')].filter(shown);
            for (const control of controls) {
              if (Math.abs(box(control).height - 36) > 0.5) fail(name(control) + ' is ' + box(control).height + ' px tall');
            }
            const band = box(document.getElementById('mode-band'));
            if (Math.abs(band.height - 13) > 0.5) fail('the mode band is ' + band.height + ' px, not at its thickest');
            const words = [...status.querySelectorAll('.status-label')].filter(shown).map(label => [name(label), textTop(label)]);
            const listening = document.getElementById('listening-indicator');
            if (shown(listening)) words.push(['#listening-indicator', box(listening).top]);
            const paused = document.getElementById('listening-blocked-summary');
            if (shown(paused)) words.push(['#listening-blocked-summary', textTop(paused)]);
            for (const [label, top] of words) {
              if (top < band.bottom - 0.01) fail(label + ' starts at ' + top + ' under the ' + band.height + ' px mode band');
            }
            // Nothing in the header's words row lies over its controls row.
            const row = Math.min(...controls.map(control => box(control).top));
            for (const label of [...status.querySelectorAll('.status-label')].filter(shown)) {
              if (box(label).bottom > row + 0.5) fail(name(label) + ' ends at ' + box(label).bottom + ' over the controls from ' + row);
            }
            return faults;
          }
          // The top of the view's own content: the first shown part under its top padding, the toasts aside.
          function contentTop() {
            const parts = [...view().querySelectorAll(':scope > :not(#toasts), :scope > .view-chrome > *')]
              .filter(part => shown(part) && getComputedStyle(part).display !== 'contents' && box(part).height > 0);
            return Math.min(...parts.map(part => box(part).top));
          }
          function toastCard() {
            const cards = [...document.querySelectorAll('#toasts .toast')].filter(shown);
            return cards.length === 1 ? cards[0] : null;
          }
          function covering(rects, fail) {
            const covered = [...document.querySelectorAll('h1, button, input, select, textarea, a[href], [tabindex]:not([tabindex="-1"]), #transcript, #live-transcript-dock, .transcript-pane')]
              .filter(element => shown(element) && !element.closest('#toasts'));
            for (const element of covered) {
              const part = seen(element);
              for (const [what, rect] of rects) {
                if (part && overlaps(rect, part)) fail(what + ' covers ' + name(element));
              }
            }
          }
          function band() {
            const faults = [];
            const fail = message => faults.push(message + ' at ' + where());
            const card = toastCard();
            if (!card) return ['expected one toast at ' + where()];
            const rect = box(card);
            const reach = box(card.querySelector('.toast-close'));
            const headerBottom = box(header()).bottom;
            const top = contentTop();
            if (rect.top < headerBottom - 0.01) fail('the toast starts at ' + rect.top + ', over the header ending at ' + headerBottom);
            if (rect.bottom > top + 0.01) fail('the toast ends at ' + rect.bottom + ', below the view content starting at ' + top);
            if (Math.abs(reach.height - 24) > 0.5 || Math.abs(reach.width - 24) > 0.5) fail('the close button\'s reach is ' + reach.width + 'x' + reach.height);
            if (reach.top < headerBottom - 0.01) fail('the close button\'s reach starts at ' + reach.top + ', over the header ending at ' + headerBottom);
            if (reach.bottom > top + 0.01) fail('the close button\'s reach ends at ' + reach.bottom + ', below the view content starting at ' + top);
            // Escape returned focus to the Profile chip with its ring shown; every header chip draws that ring alike.
            const focused = document.activeElement;
            if (!focused?.matches('.status .chip:focus-visible')) {
              fail('the Profile chip shows no focus ring after Escape');
            } else {
              const style = getComputedStyle(focused);
              const out = parseFloat(style.outlineOffset) + parseFloat(style.outlineWidth);
              for (const chip of [...header().querySelectorAll('.chip')].filter(shown)) {
                const ring = box(chip);
                const outer = { left: ring.left - out, top: ring.top - out, right: ring.right + out, bottom: ring.bottom + out };
                if (overlaps(rect, outer) || overlaps(reach, outer)) fail('the toast or its close button\'s reach lies over ' + name(chip) + '\'s focus ring');
              }
            }
            covering([['the toast', rect], ['the close button\'s reach', reach]], fail);
            const side = document.querySelector('.view-content > .side');
            if (shown(side) && ['800x580', '1280x800'].includes(where()) && side.scrollHeight > side.clientHeight + 1) fail('Session\'s side cards scroll: ' + side.scrollHeight + ' > ' + side.clientHeight);
            return faults;
          }
          // Too narrow and short for the band, the view keeps its top padding and the card lies over the header's lower edge,
          // reaching no further into the view than that padding and clear of the direction switches above.
          function short() {
            const faults = [];
            const fail = message => faults.push(message + ' at ' + where());
            const card = toastCard();
            if (!card) return ['expected one toast at ' + where()];
            const rect = box(card);
            const top = box(view()).top;
            if (rect.bottom > top + 13.01) fail('the toast ends at ' + rect.bottom + ', more than 13 px into the view from ' + top);
            for (const control of [...header().querySelectorAll('.segmented')].filter(shown)) {
              if (overlaps(rect, box(control))) fail('the toast covers ' + name(control));
            }
            return faults;
          }
          // From 800 px wide the header has no room below its controls, so on a short client the card starts at or below
          // their lowest edge, its close button's reach too, and covers no title or control in the view; the view's top
          // and bottom padding together stay what they were before the band (32 px over 960 px wide, 16 at 960 and under).
          function wideShort() {
            const faults = [];
            const fail = message => faults.push(message + ' at ' + where());
            const card = toastCard();
            if (!card) return ['expected one toast at ' + where()];
            const rect = box(card);
            const reach = box(card.querySelector('.toast-close'));
            for (const control of [...header().querySelectorAll('.segmented, .chip')].filter(shown)) {
              const edge = box(control);
              if (overlaps(rect, edge)) fail('the toast covers ' + name(control) + ' ending at ' + edge.bottom + ' from ' + rect.top);
              if (overlaps(reach, edge)) fail('the close button\'s reach covers ' + name(control) + ' ending at ' + edge.bottom + ' from ' + reach.top);
            }
            const covered = [...document.querySelectorAll('h1, button, input, select, textarea, a[href], [tabindex]:not([tabindex="-1"])')]
              .filter(element => shown(element) && !element.closest('#toasts, header.status'));
            for (const element of covered) {
              const part = seen(element);
              if (part && overlaps(rect, part)) fail('the toast covers ' + name(element));
              if (part && overlaps(reach, part)) fail('the close button\'s reach covers ' + name(element));
            }
            const style = getComputedStyle(view());
            const padding = parseFloat(style.paddingTop) + parseFloat(style.paddingBottom);
            const kept = innerWidth > 960 ? 32 : 16;
            if (Math.abs(padding - kept) > 0.01) fail('the view\'s top and bottom padding take ' + padding + ' px, not ' + kept);
            // Over 960 px wide what rests at the view's foot, such as the dock's Restore button, stays clear of a low toast.
            if (innerWidth > 960 && Math.abs(parseFloat(style.paddingBottom) - 16) > 0.01) fail('the view\'s bottom padding is ' + style.paddingBottom + ', not 16 px');
            // The panes take everything the padding leaves: the workspace reaches down to the view's bottom padding.
            const floor = box(view()).bottom - parseFloat(style.paddingBottom);
            const workspace = box(view().querySelector(':scope > .view-workspace'));
            if (Math.abs(workspace.bottom - floor) > 0.5) fail('the workspace ends at ' + workspace.bottom + ', not at the view\'s padding from ' + floor);
            const side = document.querySelector('.view-content > .side');
            if (shown(side) && box(side).bottom > innerHeight + 0.5) fail('the window cuts Session\'s side column at ' + box(side).bottom);
            return faults;
          }
          function lowestRow(selector) {
            const rect = box(document.querySelector(selector));
            return [rect.left + rect.width / 2, rect.bottom - 1];
          }
          function underDialog() {
            const faults = [];
            const fail = message => faults.push(message + ' at ' + where());
            const card = toastCard();
            if (!card) return ['expected one toast at ' + where()];
            const rect = box(card);
            const reach = box(card.querySelector('.toast-close'));
            if (rect.bottom > box(view()).top + 21.01) fail('the toast ends at ' + rect.bottom + ', down in the view');
            for (const button of [...document.querySelectorAll('#profile-editor .dialog-actions button')].filter(shown)) {
              const part = seen(button);
              if (part && (overlaps(rect, part) || overlaps(reach, part))) fail('the toast covers the dialog\'s ' + name(button));
            }
            return faults;
          }
          function closeReachTop() {
            const reach = box(toastCard().querySelector('.toast-close'));
            return [reach.left + reach.width / 2, reach.top + 1];
          }
          function viewTopPadding() { return parseFloat(getComputedStyle(view()).paddingTop); }
          function title(rail, panel) {
            const faults = [];
            const fail = message => faults.push(panel + ': ' + message + ' at ' + where());
            const section = document.getElementById(panel);
            if (!shown(section)) return [panel + ' is not shown at ' + where()];
            const heading = document.getElementById(section.getAttribute('aria-labelledby'));
            const wanted = document.querySelector('#' + rail + ' > span').textContent.trim();
            if (!heading || heading.tagName !== 'H1' || !section.contains(heading) || !heading.closest('.page-head')) {
              return [panel + ' is labelled by ' + (heading ? name(heading) : 'nothing') + ', not its page title, at ' + where()];
            }
            if (heading.textContent.trim() !== wanted) fail('the title says "' + heading.textContent.trim() + '", the rail "' + wanted + '"');
            const part = seen(heading);
            const rect = box(heading);
            if (!shown(heading) || !part || part.top > rect.top + 0.5 || part.bottom < rect.bottom - 0.5 || heading.scrollWidth > heading.clientWidth + 0.5) {
              fail('the title is not whole in sight: ' + JSON.stringify(rect));
            } else {
              const hit = document.elementFromPoint((part.left + Math.min(part.right, rect.left + 40)) / 2, (rect.top + rect.bottom) / 2);
              if (!heading.contains(hit)) fail('the title is covered by ' + (hit ? name(hit) : 'nothing'));
            }
            return faults;
          }
          const page = panel => document.querySelector('#' + panel + ' .page');
          const atTop = panel => page(panel).scrollTop <= 0;
          const atEnd = panel => { const scroller = page(panel); return scroller.scrollTop + scroller.clientHeight >= scroller.scrollHeight - 1; };
          function settled(panel) {
            const scroller = page(panel);
            return new Promise(resolve => {
              let last = -1, still = 0, frames = 0;
              const tick = () => {
                if (scroller.scrollTop === last) { if (++still >= 3) { resolve(true); return; } } else { still = 0; last = scroller.scrollTop; }
                if (++frames >= 120) { resolve(false); return; }
                requestAnimationFrame(tick);
              };
              requestAnimationFrame(tick);
            });
          }
          function lastControl(panel) {
            const scroller = page(panel);
            if (!atEnd(panel)) return [panel + ': the wheel did not reach the page end at ' + where()];
            const controls = [...scroller.querySelectorAll('button, input:not([type="hidden"]), select, textarea, a[href]')].filter(shown);
            if (controls.length === 0) return [];
            const lowest = controls.reduce((last, control) => box(control).bottom > box(last).bottom ? control : last);
            const rect = box(lowest), room = box(scroller);
            return rect.top >= room.top - 0.5 && rect.bottom <= room.bottom + 0.5 ? []
              : [panel + ': ' + name(lowest) + ' spans ' + rect.top + '-' + rect.bottom + ' outside the page ' + room.top + '-' + room.bottom + ' at ' + where()];
          }
          function centre(selector) {
            const rect = box(document.querySelector(selector));
            return [rect.left + rect.width / 2, rect.top + rect.height / 2];
          }
          // A point over the view's empty bottom padding, where no control or tooltip trigger lies.
          function away() {
            const area = box(view());
            return [area.right - 4, area.bottom - 1];
          }
          return { shown, header: headerFaults, band, short, wideShort, lowestRow, underDialog, closeReachTop, viewTopPadding, title, atTop, atEnd, settled, lastControl, centre, away };
        })();
        """;
}
