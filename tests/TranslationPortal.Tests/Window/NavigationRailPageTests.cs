using System.Text.Json;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

public sealed class NavigationRailPageTests
{
    private const string RecordingName = "Conference microphone for Accessibility and Interpretation (VB-Audio Virtual Cable)";

    public static TheoryData<int, int, ThemeChoice> RailViewports => new()
    {
        { 560, 480, ThemeChoice.Light }, { 560, 480, ThemeChoice.Dark },
        { 800, 580, ThemeChoice.Light }, { 800, 580, ThemeChoice.Dark },
        { 960, 720, ThemeChoice.Light }, { 960, 720, ThemeChoice.Dark },
        { 1079, 800, ThemeChoice.Light }, { 1079, 800, ThemeChoice.Dark },
        { 1080, 800, ThemeChoice.Light }, { 1080, 800, ThemeChoice.Dark },
        { 1280, 649, ThemeChoice.Light }, { 1280, 649, ThemeChoice.Dark },
        { 1280, 800, ThemeChoice.Light }, { 1280, 800, ThemeChoice.Dark },
    };

    [Theory]
    [MemberData(nameof(RailViewports))]
    public void The_rail_switches_between_named_icons_and_visible_labels_at_1080_css_pixels(
        int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();

        InspectShippedPage(width, height, theme,
            [.. app.Sent.Select(Deliver), Inspect("rail", new { Compact = width < 1080 })]);
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(1280, 649, ThemeChoice.Light)]
    [InlineData(1280, 649, ThemeChoice.Dark)]
    public void The_virtual_microphone_tile_follows_live_changes_and_opens_audio(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();
        List<PageStep> steps = [.. app.Sent.Select(Deliver), Inspect("tile", new { State = "absent" })];

        var playback = app.Edge.AddVirtualCable(recordingName: RecordingName);
        app.Settle();
        steps.AddRange([Deliver(app.View.ToJsonString()), Inspect("view", "Session"),
            Inspect("tile", new { State = "ready", RecordingName })]);

        playback.FailStream();
        app.Settle();
        steps.AddRange([Deliver(app.View.ToJsonString()), Inspect("view", "Session"),
            Inspect("tile", new { State = "unavailable", RecordingName })]);

        app.Edge.CableRecording!.Remove();
        playback.Remove();
        app.Settle();
        steps.AddRange([Deliver(app.View.ToJsonString()), Inspect("view", "Session"),
            Inspect("tile", new { State = "removed", RecordingName })]);

        InspectShippedPage(width, height, theme, [.. steps]);
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(1080, 720, ThemeChoice.Light)]
    [InlineData(1080, 720, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    public void The_virtual_microphone_foot_is_a_quiet_line_once_installed_and_a_tile_while_it_needs_action(int width, int height, ThemeChoice theme)
    {
        const string Transparent = "rgba(0, 0, 0, 0)";
        PageStep[] Read() => [
            ReadStyle(".rail-foot", "border-top-color"), ReadStyle(".rail-foot", "background-color"),
            ReadStyle(".rail-microphone-icon", "display"), ReadStyle(".rail-foot > span:last-child", "position"),
            ReadStyle(".rail-foot > span:last-child", "height"), ReadStyle(".rail-foot > span:last-child", "line-height"),
        ];
        using (var installed = new AppRig())
        {
            Assert.True(installed.Settings.ChooseTheme(theme).IsSaved);
            installed.PageLoaded();
            // From 1080 px the whole installed line, state word included, sits inside the button.
            PageStep[] fit = width < 1080 ? [] : [FitsWithoutClipping("#virtual-microphone-rail")];
            var page = RunAtCssViewport(width, height, [.. installed.Sent.Select(Deliver), .. Read(), .. fit, Click("virtual-microphone-rail")]);
            Assert.Equal(Transparent, page.Styles[".rail-foot border-top-color"]);
            Assert.Equal(Transparent, page.Styles[".rail-foot background-color"]);
            // Below 1080 px the words leave the rail for a label beside the icon; above it they are the whole line.
            Assert.Equal(width < 1080 ? "flex" : "none", page.Styles[".rail-microphone-icon display"]);
            Assert.Equal(width < 1080 ? "fixed" : "static", page.Styles[".rail-foot > span:last-child position"]);
            if (width >= 1080)
            {
                static double Pixels(string css) => double.Parse(css.Replace("px", ""), System.Globalization.CultureInfo.InvariantCulture);
                Assert.True(Pixels(page.Styles[".rail-foot > span:last-child height"]) < 1.5 * Pixels(page.Styles[".rail-foot > span:last-child line-height"]),
                    "The installed foot's words wrap: " + page.Styles[".rail-foot > span:last-child height"]);
            }
            Assert.Equal("Installed", page.TextOf("rail-microphone-state"));
            Assert.Matches("<button[^>]*id=\"virtual-microphone-rail\"[^>]*aria-controls=\"audio-devices-view\"", page.Dom);
            Assert.False(page.IsHidden("audio-devices-view"));
        }

        using var missing = new AppRig(withCable: false);
        Assert.True(missing.Settings.ChooseTheme(theme).IsSaved);
        missing.PageLoaded();
        var tile = RunAtCssViewport(width, height, [.. missing.Sent.Select(Deliver), .. Read()]);
        Assert.Equal("Missing", tile.TextOf("rail-microphone-state"));
        Assert.NotEqual(Transparent, tile.Styles[".rail-foot border-top-color"]);
        Assert.NotEqual(Transparent, tile.Styles[".rail-foot background-color"]);
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(1080, 580, ThemeChoice.Dark)]
    [InlineData(1081, 580, ThemeChoice.Light)]
    [InlineData(1082, 580, ThemeChoice.Dark)]
    [InlineData(1083, 580, ThemeChoice.Light)]
    [InlineData(1084, 580, ThemeChoice.Dark)]
    public void Dismissing_the_listening_warning_leaves_distinct_listening_and_engine_targets(
        int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        if (width >= 1080)
        {
            Assert.True(app.Settings.SetListening(true).IsSaved);
            app.PageLoaded();
            Assert.True((bool)app.PageAsks("pass-through")["accepted"]!);
            const string missing = "No call app is chosen.";
            InspectShippedPage(width, height, theme, [.. app.Sent.Select(Deliver),
                Inspect("dismiss-listening", missing), Inspect("header-targets", missing)]);
            return;
        }

        var choice = new CallAppChoice(@"C:\Apps\ExampleCall.exe", "Example Call", "Example");
        var process = app.Edge.AddProcess(100, 0, 200, choice.Path, choice.ProductName, choice.CompanyName);
        Assert.True(app.Settings.ChooseCallApp(choice).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("pass-through")["accepted"]!);
        app.WaitForView(view => (bool?)view["incoming"]?["listeningActive"] == true);
        var live = app.Sent.Select(Deliver).ToArray();

        app.Edge.RemoveProcess(process);
        // The loopback stream can report failure before the process listing confirms the exit.
        app.WaitForView(view => view["incoming"]?["listeningLacks"]?.AsArray()
            .Any(lack => (string?)lack == "call-app-not-running") == true);
        const string cause = "Example Call is not running";
        InspectShippedPage(width, height, theme,
            [.. live, Inspect("listening", true), Deliver(app.View.ToJsonString()),
                Inspect("dismiss-listening", cause), Inspect("header-targets", cause)]);
    }

    [Fact]
    public void A_short_rail_scrolls_its_last_button_into_keyboard_reach()
    {
        using var app = new AppRig();
        app.PageLoaded();
        RunInFrame(500, 260, [.. app.Sent.Select(Deliver), Inspect("scrolled-rail", true)], Inspection);
    }

    [Theory]
    [InlineData(222)]
    [InlineData(180)]
    public void A_short_monitor_keeps_the_other_chip_reachable_while_a_menu_is_open(int height)
    {
        using var app = new AppRig();
        app.PageLoaded();
        RunInFrame(480, height, [.. app.Sent.Select(Deliver), Click("engine-chip"),
            Inspect("switch-chip-menus", true)], Inspection);
    }

    private static PageStep Inspect(string action, object expected) =>
        new("inspect", JsonSerializer.Serialize(new { Action = action, Expected = expected }));

    private static void InspectShippedPage(int width, int height, ThemeChoice theme, PageStep[] steps)
    {
        var themeName = theme == ThemeChoice.Light ? "light" : "dark";
        PageStep[] checks = [.. steps, Inspect("finish", themeName)];
        if (width < 600)
        {
            RunInFrame(width, height, checks, Inspection);
        }
        else
        {
            RunAtCssViewport(width, height, checks, Inspection);
        }
    }

    private const string Inspection = """
        const indicators = new Map();
        const normalize = (text) => (text ?? '').replace(/\s+/g, ' ').trim();
        const visible = (element) => element && isRenderedVisible(element);
        const referencedText = (element, attribute) => normalize((element.getAttribute(attribute) ?? '')
          .split(/\s+/).map(id => document.getElementById(id)?.textContent).join(' '));
        const name = (element) => normalize(referencedText(element, 'aria-labelledby') || element.getAttribute('aria-label')
          || element.innerText || element.title);
        const validButton = (element) => element?.matches('button:not(:disabled):not([aria-disabled="true"])');
        const rail = () => document.querySelector('nav.rail');
        const nav = () => [...rail().querySelectorAll('.nav-item')];
        const tile = () => rail().querySelector('.rail-foot');
        const heading = (words) => [...document.querySelectorAll('main h1, main h2, main h3')]
          .find(element => visible(element) && normalize(element.innerText) === words);

        function check(condition, message) {
          if (!condition) throw new Error(message);
        }

        function hitButton(element, description) {
          check(visible(element), description + ' is hidden');
          const box = element.getBoundingClientRect();
          const hit = document.elementFromPoint((box.left + box.right) / 2, (box.top + box.bottom) / 2);
          check(element.contains(hit), description + ' does not receive its center hit (' +
            (hit?.closest('button')?.id || hit?.className || 'no hit') + ')');
          return hit;
        }

        function labelWords(control) {
          const label = control.lastElementChild;
          if (!label || Number(getComputedStyle(label).opacity) === 0) return '';
          // Hit-test the caption's paint order without making it intercept real header clicks.
          const previous = label.style.pointerEvents;
          label.style.pointerEvents = 'auto';
          const painted = window.standInTextVisible(label);
          label.style.pointerEvents = previous;
          return painted ? normalize(label.innerText) : '';
        }

        function hoverWords(control) {
          control.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'mouse' }));
          const words = labelWords(control);
          control.dispatchEvent(new PointerEvent('pointerleave', { pointerType: 'mouse' }));
          return words;
        }

        function focusButton(button, label) {
          const appearance = () => {
            const style = getComputedStyle(button);
            return [style.outlineStyle, style.outlineWidth, style.boxShadow,
              style.backgroundColor, style.borderColor, style.color].join('|');
          };
          button.blur();
          const before = appearance();
          button.focus({ preventScroll: true });
          check(document.activeElement === button && button.tabIndex >= 0, label + ' cannot take keyboard focus');
          check(button.matches(':focus-visible') && appearance() !== before, label + ' has no visible keyboard focus');
        }

        function currentView(label) {
          const current = nav().filter(button => button.getAttribute('aria-current') === 'page');
          check(current.length === 1 && name(current[0]) === label, 'Current rail item should be ' + label);
          const panel = document.getElementById(current[0]?.getAttribute('aria-controls'));
          check(visible(panel), label + ' does not point to an open view');
        }

        function inspectRail(compact) {
          const width = rail().getBoundingClientRect().width;
          check(compact ? Math.abs(width - 56) < 0.5 : width > 56,
            (compact ? 'Compact rail should be 56 CSS px' : 'Labeled rail should be wider than 56 CSS px') + ', measured ' + width);
          runInspectionStep('no-horizontal-overflow', '');
          if (rail().scrollHeight > rail().clientHeight) {
            // A short rail scrolls: each item and the foot comes whole into sight when brought there.
            for (const control of rail().querySelectorAll('.nav-item, .rail-foot')) {
              control.scrollIntoView({ block: 'nearest', container: 'nearest' });
              const box = control.getBoundingClientRect();
              const outer = rail().getBoundingClientRect();
              check(box.top >= outer.top - 0.5 && box.bottom <= Math.min(innerHeight, outer.bottom) + 0.5 && box.right <= innerWidth + 0.5,
                (control.id || 'The foot') + ' does not come whole into sight in the scrolled rail');
            }
            rail().scrollTop = 0;
          } else {
            runInspectionStep('controls-fit', JSON.stringify(['.rail', '.nav-item, .rail-foot']));
          }
          runInspectionStep('controls-fit', JSON.stringify(['.status', '.seg, .chip']));
          if (!compact) runInspectionStep('fits-without-clipping', '.rail .nav-item');
          // Nine items and the foot fit from the smallest admitted window up; below a full-width header on a clamped
          // monitor the rail scrolls instead, and each item reaches sight (RailSettingsViewsPageTests).
          if (innerWidth >= 600) check(rail().scrollHeight <= rail().clientHeight, 'Navigation rail has vertical overflow');
          if (innerWidth === 800) check(document.querySelector('main').clientWidth >= 732, 'Rail did not free 100px for the view');
          if (innerWidth < 600) check(rail().getBoundingClientRect().top >= document.querySelector('header.status').getBoundingClientRect().bottom,
            'Rail must sit below the full-width header on a clamped monitor');
          const buttons = nav();
          const labels = ['Session', 'Profiles', 'Engines', 'Audio', 'Outgoing', 'Incoming', 'Hotkeys & sounds', 'Voices', 'General'];
          check(buttons.length === labels.length, 'Expected nine navigation buttons, found ' + buttons.length);
          currentView('Session');
          buttons.slice(0, labels.length).forEach((button, index) => {
            const label = labels[index];
            check(validButton(button) && name(button) === label, 'Expected a button named ' + label + ', found ' + name(button));
            button.scrollIntoView({ block: 'nearest', container: 'nearest' });
            runInspectionStep('icon-rendered', '#' + CSS.escape(button.id) + ' .icon');
            if (compact) {
              const icon = button.querySelector('.icon').getBoundingClientRect();
              const center = rail().getBoundingClientRect().width / 2;
              check(Math.abs((icon.left + icon.right) / 2 - center) <= 1, label + ' icon is off center');
            }
            const words = labelWords(button);
            check(compact ? !words : words === label, label + (compact ? ' should be icon-only' : ' needs a visible label') +
              ', rendered words: ' + JSON.stringify(words));
            if (compact) check(hoverWords(button).includes(label), label + ' is unnamed on hover');
            focusButton(button, label);
            check(labelWords(button) === label, label + ' keyboard label is clipped or covered');
            runInspectionStep('controls-fit', JSON.stringify(['.status', '.seg, .chip']));
            hitButton(button, label)?.click();
            currentView(label);
            button.blur();
          });
          check(rail().querySelectorAll('.rail-foot').length === 1 && validButton(tile()), 'Expected one enabled rail-foot button');
          // From 1080 px the installed foot is one quiet line of words, which leaves no room for its icon.
          if (compact || tile().dataset.state !== 'Installed') runInspectionStep('icon-rendered', '.rail-foot .icon');
          if (compact) {
            document.getElementById('engine-chip').focus();
            const session = buttons[0];
            session.dispatchEvent(new PointerEvent('pointerenter', { pointerType: 'mouse' }));
            document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
            check(!labelWords(session), 'Escape did not dismiss the hovered label from outside the rail');
            session.dispatchEvent(new PointerEvent('pointerleave', { pointerType: 'mouse' }));
            document.getElementById('engine-chip').click();
            runInspectionStep('controls-fit', JSON.stringify(['.rail', '.nav-item']));
            hitButton(document.getElementById('nav-audio-devices'), 'Audio').click();
            currentView('Audio');
            const foot = tile();
            foot.scrollIntoView({ block: 'nearest', container: 'nearest' });
            check(hoverWords(foot) === name(foot), 'Incomplete microphone hover label');
            focusButton(foot, name(foot));
            check(labelWords(foot) === name(foot), 'Incomplete microphone focus label');
          }
        }

        function inspectTile({ State: state, RecordingName: recordingName }) {
          const foot = tile();
          const title = 'Virtual microphone tile (' + state + ')';
          currentView('Session');
          check(validButton(foot), title + ' should be a native button');
          runInspectionStep('controls-fit', JSON.stringify(['.rail', '.nav-item, .rail-foot']));
          check(!foot.querySelector('a[href], button, input, select, [role="button"], [tabindex="0"]'), title + ' contains another target');
          check(rail().scrollHeight <= rail().clientHeight, title + ' makes the rail scroll');
          const status = { absent: 'Missing', ready: 'Installed', unavailable: 'Not working', removed: 'Missing' }[state];
          const expected = 'Virtual microphone ' + status;
          // From 1080 px the installed foot is one line of words and shows no icon; its words name the state.
          if (innerWidth < 1080 || status !== 'Installed') {
            const icon = foot.querySelector('.rail-microphone-icon');
            const indicator = getComputedStyle(icon, '::after');
            check(icon.getBoundingClientRect().width > 0 && indicator.content !== 'none' && parseFloat(indicator.width) > 0 && parseFloat(indicator.height) > 0,
              title + ' lacks its status indicator');
            if (status !== 'Installed') {
              check(!indicator.borderRadius.includes('%') && parseFloat(indicator.borderRadius) < parseFloat(indicator.width) / 2,
                title + ' must keep its square or diamond silhouette');
            }
            const appearance = [indicator.backgroundColor, indicator.borderRadius, indicator.transform].join('|');
            for (const [previous, style] of indicators) {
              check((status === previous) === (appearance === style), title + ' indicator disagrees with ' + previous);
            }
            indicators.set(status, appearance);
          }
          check(name(foot) === expected, title + ' accessible name: ' + name(foot));
          check(hoverWords(foot) === expected, title + ' hover label differs from current device state');
          focusButton(foot, title);
          check(labelWords(foot) === expected, title + ' keyboard label differs from current device state');
          hitButton(foot, title).click();

          const detail = heading('Virtual microphone');
          check(detail && detail === document.activeElement && window.standInTextVisible(detail),
            title + ' did not bring the device details into keyboard focus');
          const openedAudio = Boolean(heading('Audio') && detail);
          check(openedAudio, title + ' did not open Audio');
          currentView('Audio');
          check(!foot?.hasAttribute('aria-current'), 'Only the Audio destination is current');
          if (state === 'ready') {
            const endpoint = document.getElementById('audio-virtual-mic-name');
            check(visible(endpoint) && endpoint.textContent.trim() === recordingName && window.standInTextVisible(endpoint),
              'Audio does not show the exact Windows recording endpoint name ' + recordingName);
          } else if (state === 'unavailable') {
            const says = document.getElementById('audio-virtual-mic-missing-says');
            const remedy = document.getElementById('audio-virtual-mic-remedy');
            check(visible(says) && says.textContent.includes(recordingName), 'Audio lost the name of the listed cable');
            check(visible(remedy) && remedy.innerText.includes('playback and recording') && !remedy.querySelector('a'),
              'Audio should advise checking both endpoints of the listed cable');
          } else {
            const remedy = document.getElementById('audio-virtual-mic-remedy');
            check(visible(remedy) && /install VB-CABLE/i.test(remedy.innerText) &&
                remedy.querySelector('a[href="https://vb-audio.com/Cable/"]'),
              'Audio should name VB-CABLE and show its download address');
          }
        }

        function inspectHeaderTargets(cause) {
          const header = document.querySelector('header.status');
          const controls = [...header.querySelectorAll('button')];
          const paused = controls.find(button => /^Listening paused\b/i.test(name(button)));
          const engine = controls.find(button => button.getAttribute('aria-haspopup') === 'menu' && /\bengine\b/i.test(name(button)));
          check(validButton(paused) && name(paused).includes(cause), 'Listening paused does not name the cause after dismissal');
          check(validButton(engine), 'Engine menu button is missing');
          if (visible(paused) && visible(engine)) {
            const a = paused.getBoundingClientRect();
            const b = engine.getBoundingClientRect();
            const x = Math.min(a.right, b.right) - Math.max(a.left, b.left);
            const y = Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top);
            check(x <= 0 || y <= 0, `Listening paused overlaps Engine by ${x.toFixed(1)} x ${y.toFixed(1)} CSS px`);
          }
          runInspectionStep('controls-fit', JSON.stringify(['.status', '.seg, .chip, #' + CSS.escape(paused?.id || 'listening-blocked-summary')]));
          check(window.standInTextVisible(paused), 'Listening paused is clipped or covered');

          const engineHit = hitButton(engine, 'Engine');
          const pausedHit = hitButton(paused, 'Listening paused');
          engineHit?.click();
          const menu = [...header.querySelectorAll('[role="menu"]')].find(element => name(element) === 'Engine menu');
          check(visible(menu) && engine?.getAttribute('aria-expanded') === 'true', 'Engine hit did not open the Engine menu');
          currentView('Session');
          if (visible(menu)) engineHit?.click();
          check(!visible(menu), 'Engine menu did not close');

          pausedHit?.click();
          check(!visible(menu), 'Listening paused opened the Engine menu');
          // The missing call app is chosen on Audio, so that is where the summary leads.
          check(heading('Audio') && nav().some(button => name(button) === 'Audio' &&
              button.getAttribute('aria-current') === 'page'), 'Listening paused did not open Audio');
          const chooser = document.getElementById('call-app-choice');
          const status = document.getElementById('call-app-status');
          const expected = cause === 'No call app is chosen.' ? 'No call app chosen.'
            : 'Not running · start ' + cause.replace(/ is not running\.?$/, '');
          check(visible(chooser) && visible(status) && normalize(status.innerText).includes(expected),
            'Audio does not show the call app chooser and what it lacks after dismissal');
          check(/Open Audio\.$/.test(paused?.getAttribute('aria-label') ?? ''), 'Listening paused does not say it opens Audio');
        }

        function inspectPage({ Action: action, Expected: expected }) {
          switch (action) {
            case 'switch-chip-menus': {
              const profile = document.getElementById('profile-chip');
              hitButton(profile, 'Profile').click();
              check(profile.getAttribute('aria-expanded') === 'true', 'Open Engine menu intercepted Profile');
              break;
            }
            case 'scrolled-rail': {
              const foot = tile();
              foot.focus();
              foot.scrollIntoView({block: 'end'});
              check(rail().scrollTop > 0 && document.activeElement === foot, 'Footer is out of keyboard reach');
              hitButton(foot, 'Virtual microphone').click();
              currentView('Audio');
              break;
            }
            case 'rail': inspectRail(expected.Compact); break;
            case 'tile': inspectTile(expected); break;
            case 'view':
              nav().find(button => name(button) === expected)?.click();
              currentView(expected);
              break;
            case 'listening':
              check(window.standInTextVisible(document.getElementById('listening-indicator')), 'Live Listening indicator is not visible');
              break;
            case 'dismiss-listening': {
              const banner = document.getElementById('listening-missing');
              check(visible(banner) && normalize(banner.innerText).includes(expected), 'Listening warning did not name the lost call app');
              const close = [...banner.querySelectorAll('button')].find(button => /^(close|dismiss)\b/i.test(name(button)));
              check(validButton(close), 'Listening warning has no dismiss button');
              close?.click();
              check(!visible(banner), 'Listening warning did not dismiss');
              break;
            }
            case 'header-targets': inspectHeaderTargets(expected); break;
            case 'finish':
              check(getComputedStyle(document.documentElement).colorScheme === expected, 'The page did not render the ' + expected + ' theme');
              break;
          }
        }
        """;
}
