using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class PaneScrollPageTests
{
    private static readonly (string Name, string[] Samples)[] Views =
    [
        ("session", ["#copy-transcript", "#session-capture-push-to-talk", "#session-monitor-volume", "#empty-conversation"]),
        ("profiles", ["#profiles-title", "#new-profile", "#edit-profile-0", "#separate-profile-label", "#separate-incoming-toggle"]),
        ("engines", ["#local-engine-card h2", "#select-local-badge", "#gemini-engine-row .engine-row-name", "#local-engine-languages", "#local-model-status"]),
        ("audio-devices", ["#microphone-choice", "#headphones-choice", "#headphone-test", "#call-app-choice", "#copy-virtual-mic-name", "#call-app-step-choose-where", "#call-app-check-pass-through"]),
        ("outgoing", ["#capture-title", "#outgoing-capture-push-to-talk", "#outgoing-capture-open-mic", "#monitor-volume", "#outgoing-monitor-hint"]),
        ("incoming", ["#incoming-voice-volume", "#incoming-maximum", "#incoming-lag-limit", "#listening-title", "#listening"]),
        ("hotkeys", ["#assign-push-to-talk-hotkey", "#assign-off-hotkey", "#mode-sounds-switch", "#mode-sounds-hint"]),
        ("voices", ["#voice-languages h2", "#voices-used-now-title", "#voices-used-now-engine"]),
        ("general", ["#appearance-title", "#theme-option-match-windows", "#theme-option-light", "#theme-option-dark", "#recent-conversation-length", "#import-settings"]),
    ];

    [Theory]
    [InlineData(680, 480)]
    [InlineData(700, 580)]
    [InlineData(704, 580)]
    [InlineData(800, 580)]
    [InlineData(960, 720)]
    [InlineData(964, 720)]
    [InlineData(1080, 800)]
    [InlineData(1099, 800)]
    [InlineData(1100, 800)]
    [InlineData(1280, 649)]
    [InlineData(1280, 800)]
    public void All_nine_views_keep_content_reachable_with_one_scroll_owner_per_pane(int width, int height)
    {
        using var app = new AppRig(beforeStart: rig => rig.ColourMode.StartIn(isDark: true));
        PreparePage(app);
        List<PageStep> steps = [.. app.Sent.Select(Deliver), .. Round(live: false, feedback: false)];
        steps.Add(RefuseIncoming(app, 89));
        steps.AddRange(Round(live: false, feedback: true));
        steps.Add(HeadlessPageInspection.PointerClick("#incoming-refusal .message-close"));
        BeginTranslating(app, steps);
        var checkTranscriptGutter = width == 1280 && height == 800;
        steps.AddRange([Click("nav-session"), Entry(1, "Take the next left.", voiced: true)]);
        if (checkTranscriptGutter)
        {
            steps.Add(Inspect(new { check = "gutter-before" }));
        }

        for (var number = 2; number <= 16; number++)
        {
            steps.Add(Entry(number, "Take the next left.", voiced: true));
        }

        if (checkTranscriptGutter)
        {
            steps.Add(Inspect(new { check = "gutter-after" }));
        }

        steps.AddRange(Round(live: true, feedback: false));
        steps.Add(RefuseIncoming(app, 91));
        steps.AddRange(Round(live: true, feedback: true, oversized: width is 680 or 800));
        steps.Add(Inspect(new { check = "finish" }));
        RunAtCssViewport(width, height, [.. steps], Inspection);
    }

    [Fact]
    public void Narrow_General_keeps_the_swatch_radio_and_single_line_label_together_in_both_themes()
    {
        using var app = new AppRig(beforeStart: rig => rig.ColourMode.StartIn(isDark: true));
        PreparePage(app);
        var darkIdle = Deliver(app.View.ToJsonString());
        app.ColourMode.Report(isDark: false);
        app.Settle();
        var lightIdle = Deliver(app.View.ToJsonString());
        List<PageStep> steps = [.. app.Sent.Select(Deliver), Click("nav-settings"), Click("nav-general"),
            darkIdle, CompactTheme("dark", live: false), lightIdle, CompactTheme("light", live: false)];

        BeginTranslating(app, steps);
        steps.AddRange([Entry(1, "Take the next left.", voiced: true), CompactTheme("light", live: true)]);
        app.ColourMode.Report(isDark: true);
        app.Settle();
        steps.AddRange([Deliver(app.View.ToJsonString()), CompactTheme("dark", live: true), Inspect(new { check = "finish" })]);

        RunAtCssViewport(680, 480, [.. steps], Inspection);
    }

    private static void PreparePage(AppRig app)
    {
        app.MakeEverythingPresent();
        // The separate-Incoming card shows from two profiles.
        Assert.True(app.Settings.CreateProfile("Second profile", Language.MandarinChinese, Language.English, "").IsSaved);
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();
    }

    private static void BeginTranslating(AppRig app, List<PageStep> steps)
    {
        Assert.True((bool)app.PageAsks("translating", id: 90)["accepted"]!);
        app.Settle();
        steps.Add(Deliver(app.View.ToJsonString()));
    }

    private static PageStep RefuseIncoming(AppRig app, int id)
    {
        Assert.False((bool)app.PageAsksIncoming("on", id)["accepted"]!);
        app.Settle();
        return Deliver(app.View.ToJsonString());
    }

    private static IEnumerable<PageStep> Round(bool live, bool feedback, bool oversized = false)
    {
        // Multiple save refusals share the banner. These lines apply realistic pressure to the pane below it.
        yield return Deliver(feedback
            ? WindowMessages.SaveFeedback([
                ("The microphone selection could not be saved. The previous microphone is still selected.", "microphone"),
                ("The headphones selection could not be saved. The previous headphones are still selected.", "headphones"),
                ("The call app selection could not be saved. The previous call app is still selected.", "call-app"),
            ], null)
            : WindowMessages.SaveFeedback([], null));

        for (var index = 0; index < Views.Length; index++)
        {
            var (view, samples) = Views[index];
            if (view == "outgoing")
            {
                yield return Click("nav-settings");
            }

            yield return Click("nav-" + view);
            if (live)
            {
                var number = (feedback ? 40 : 20) + index;
                var longText = oversized && view is "session" or "outgoing";
                var text = longText
                    ? string.Join(" ", Enumerable.Repeat("Please keep the hallway clear until the delivery arrives.", 54))
                    : "Take the next left.";
                yield return Entry(number, text, voiced: false);
                yield return Inspect(new { check = "acknowledgment", view, live, feedback, number, text, oversized = longText });
                yield return Entry(number, text, voiced: true, revision: 2);
            }

            yield return Inspect(new { check = "view", view, live, feedback, samples });
        }
    }

    private static PageStep Entry(int number, string translated, bool voiced, int revision = 1) => Deliver(WindowMessages.Entry(
        new TranscriptEntry(number, revision, Direction.Outgoing, "次は左です。", translated, voiced ? UtteranceOutcome.Voiced : null,
            null, voiced ? TimeSpan.FromMilliseconds(220) : null)));

    private static PageStep CompactTheme(string theme, bool live) =>
        Inspect(new { check = "compact-theme", view = "general", theme, live, feedback = false });

    private const string Inspection = """
        const issues = new Set();
        const widthsWithoutFeedback = new Map();
        const transcript = document.getElementById('transcript');
        const dock = document.getElementById('live-transcript-dock');
        const banner = document.getElementById('save-feedback-text');
        const scrollModes = ['auto', 'scroll'];
        const tolerance = 1;
        let context;
        let transcriptWidth;

        function expect(condition, message) {
          if (!condition) issues.add(context + ': ' + message);
        }

        function elementName(element) {
          return element.id ? '#' + element.id : element.tagName.toLowerCase() + '.' + [...element.classList].join('.');
        }

        function ancestorsOf(element) {
          const ancestors = [];
          for (let parent = element.parentElement; parent; parent = parent.parentElement) ancestors.push(parent);
          return ancestors;
        }

        function overflowY(element) {
          return element.scrollHeight - element.clientHeight;
        }

        function scrollContainers(element) {
          return ancestorsOf(element).filter(parent => scrollModes.includes(getComputedStyle(parent).overflowY));
        }

        function checkRoute(element, checkedOwners) {
          const owners = scrollContainers(element).filter(parent => overflowY(parent) > tolerance);
          expect(owners.length <= 1, elementName(element) + ' has nested vertical scrolling in ' + owners.map(elementName).join(', '));
          for (const owner of owners) {
            if (checkedOwners.has(owner)) continue;
            checkedOwners.add(owner);
            expect(getComputedStyle(owner).scrollbarGutter.split(' ').includes('stable'), elementName(owner) + ' has no stable gutter');
          }
          return owners;
        }

        function centerInScroller(owner, box) {
          const clip = owner.getBoundingClientRect();
          const center = clip.top + owner.clientTop + owner.clientHeight / 2;
          owner.scrollTop += (box.top + box.bottom) / 2 - center;
        }

        function fitsClippingAncestors(element, box) {
          return ancestorsOf(element).every(parent => {
            const style = getComputedStyle(parent);
            const edges = parent.getBoundingClientRect();
            const left = edges.left + parent.clientLeft;
            const top = edges.top + parent.clientTop;
            return (style.overflowX === 'visible' || (box.left >= left - tolerance && box.right <= left + parent.clientWidth + tolerance))
              && (style.overflowY === 'visible' || (box.top >= top - tolerance && box.bottom <= top + parent.clientHeight + tolerance));
          });
        }

        function checkSample(element, checkedOwners, text = false) {
          const owners = checkRoute(element, checkedOwners);
          if (owners.length > 1) return;
          const [owner] = owners;
          const savedTop = owner?.scrollTop;
          if (owner) centerInScroller(owner, element.getBoundingClientRect());
          const box = element.getBoundingClientRect();
          const hit = document.elementFromPoint((box.left + box.right) / 2, (box.top + box.bottom) / 2);
          expect(element.contains(hit), elementName(element) + ' is unreachable using its pane scroller');
          expect(box.left >= -tolerance && box.right <= innerWidth + tolerance
            && box.top >= -tolerance && box.bottom <= innerHeight + tolerance && fitsClippingAncestors(element, box),
          elementName(element) + ' clips against the viewport or an ancestor');
          if (text) expect(window.standInTextVisible(element), elementName(element) + ' has clipped or obscured text');
          if (owner) owner.scrollTop = savedTop;
        }

        function checkPaneFit(pane) {
          const elements = [pane, ...pane.querySelectorAll('.page, .page-head, .card, .card-head')];
          const paneBox = pane.getBoundingClientRect();
          for (const element of elements.filter(isRenderedVisible)) {
            const box = element.getBoundingClientRect();
            expect(element.scrollWidth <= element.clientWidth + tolerance
              && box.left >= paneBox.left - tolerance && box.right <= paneBox.right + tolerance,
            elementName(element) + ' clips horizontally (' + element.scrollWidth + '/' + element.clientWidth + ' px)');
          }
        }

        function checkGutterGeometry({ view, live, feedback }, widths) {
          const key = view + '/' + live;
          if (!feedback) {
            widthsWithoutFeedback.set(key, new Map([...widths].map(owner => [owner, owner.clientWidth])));
            return;
          }
          const before = widthsWithoutFeedback.get(key);
          for (const owner of widths) {
            expect(before?.get(owner) === owner.clientWidth,
              elementName(owner) + ' changed usable width with feedback (' + before?.get(owner) + ' to ' + owner.clientWidth + ' px)');
          }
        }

        function inspectView(expected) {
          const { view, live, feedback, samples } = expected;
          const pane = document.getElementById(view + '-view');
          const onSession = view === 'session';
          const docked = live && !onSession;
          expect(isRenderedVisible(pane), 'view did not render');
          expect(isRenderedVisible(dock) === docked, 'dock visibility disagrees with the live state');
          expect(isRenderedVisible(banner) === feedback, 'save feedback visibility disagrees with the fixture');
          const refusal = document.querySelector('#incoming-refusal .refusal-title');
          expect(isRenderedVisible(refusal) === feedback, 'incoming refusal visibility disagrees with the fixture');
          expect(document.documentElement.scrollWidth <= innerWidth && document.body.scrollWidth <= innerWidth,
            'the document overflows horizontally');
          checkPaneFit(pane);
          if (onSession) checkPaneFit(document.querySelector('.side'));

          const owners = new Set();
          const widths = new Set();
          const inspect = (element, text) => {
            checkSample(element, owners, text);
            for (const scroller of scrollContainers(element)) widths.add(scroller);
          };
          for (const selector of samples) {
            const element = document.querySelector(selector);
            expect(element && isRenderedVisible(element), selector + ' did not render');
            if (element && isRenderedVisible(element)) inspect(element, !element.matches('input, select, .switch-track, .choice'));
          }
          const navigation = document.getElementById('nav-' + view);
          checkSample(navigation, owners, Boolean(navigation.closest('.tabs')));
          if (onSession && !live) inspect(document.getElementById('transcript-empty-title'), true);
          if (live) {
            const line = transcript.querySelector('li:last-child .recognized');
            expect(line && isRenderedVisible(line), 'active transcript text did not render');
            if (line && isRenderedVisible(line)) inspect(line, true);
          }
          if (docked) {
            inspect(document.getElementById('dock-open-session'), true);
            const a = pane.getBoundingClientRect();
            const b = dock.getBoundingClientRect();
            expect(a.right <= b.left + tolerance || a.bottom <= b.top + tolerance, 'panel and dock overlap');
          }
          if (feedback) {
            checkSample(banner, owners, true);
            checkSample(refusal, owners, true);
          }
          checkGutterGeometry(expected, widths);
          if (view === 'general') checkThemeChoices(false);
          if (view === 'outgoing') checkCaptureChoices();
        }

        function textRects(element) {
          const range = document.createRange();
          range.selectNodeContents(element);
          return [...range.getClientRects()].filter(box => box.width > 0 && box.height > 0);
        }

        function singleLine(element, text) {
          const range = document.createRange();
          // The theme label has a sibling radio marker whose rectangle is not part of the label.
          const node = [...element.childNodes].find(child => child.nodeType === Node.TEXT_NODE && child.textContent.trim());
          expect(node?.textContent.trim() === text, 'missing label ' + text);
          if (!node) return;
          range.selectNode(node);
          const boxes = [...range.getClientRects()].filter(box => box.width > 0);
          expect(boxes.length === 1, text + ' wraps over ' + boxes.length + ' lines');
        }

        function checkCaptureChoices() {
          const owners = new Set();
          const choices = [['push-to-talk', 'Push-to-talk'], ['open-mic', 'Open mic']];
          for (const [id, label] of choices) {
            const button = document.getElementById('outgoing-capture-' + id);
            const title = button.querySelector('.choice-title');
            const description = button.querySelector('.choice-text');
            expect(!button.disabled && button.getAttribute('role') === 'radio', label + ' is not an enabled capture choice');
            singleLine(title, label);
            const lineHeight = parseFloat(getComputedStyle(description).lineHeight);
            expect(description.getBoundingClientRect().height <= 5 * lineHeight + tolerance,
              label + ' description takes more than five lines');
            checkSample(title, owners, true);
            checkSample(description, owners, true);
          }
        }

        function checkThemeChoices(requireCompact) {
          const group = document.getElementById('theme-choices');
          const buttons = [...group.querySelectorAll('button[role="radio"]')];
          const labels = ['Match Windows', 'Light', 'Dark'];
          const stacked = buttons.length === 3
            && buttons[1].getBoundingClientRect().top > buttons[0].getBoundingClientRect().top + tolerance;
          expect(buttons.length === labels.length, 'the three theme choices did not render');
          expect(buttons.filter(button => button.getAttribute('aria-checked') === 'true').length === 1,
            'exactly one theme choice should be selected');
          const owners = new Set();
          for (const [index, button] of buttons.entries()) {
            const title = button.querySelector('.choice-title');
            const swatch = button.querySelector('.theme-swatch');
            const radio = title.querySelector('.radio');
            expect(!button.disabled && isRenderedVisible(swatch) && isRenderedVisible(radio), labels[index] + ' lacks a visible swatch or radio');
            singleLine(title, labels[index]);
            checkSample(title, owners, true);
            if (requireCompact || stacked) {
              const preview = swatch.getBoundingClientRect();
              const label = radio.getBoundingClientRect();
              const aligned = Math.min(preview.bottom, label.bottom) > Math.max(preview.top, label.top);
              expect(button.getBoundingClientRect().height <= 64 && preview.width <= 80 && preview.height <= 48
                && preview.right <= label.left + tolerance && aligned,
                labels[index] + ' should have a compact swatch beside its radio and label');
            }
          }
        }

        function inspectAcknowledgment({ number, text, oversized }) {
          const index = window.standInPosted.findLastIndex(json => {
            const message = JSON.parse(json);
            return message.type === 'acknowledged' && message.number === number && message.revision === 1;
          });
          const shown = window.standInShown[index];
          const line = document.getElementById('entry-' + number + '-translated');
          expect(line?.textContent === text, 'entry ' + number + ' did not render its exact translation');
          expect(shown?.TranslationStartVisible, 'entry ' + number + ' acknowledged without its translated start visible');
          if (!oversized) {
            expect(shown?.TranslationVisible, 'entry ' + number + ' acknowledged before its fitting translation was fully visible');
            return;
          }
          if (!line) return;
          const owners = checkRoute(line, new Set());
          expect(owners.length === 1, 'oversized translation needs a single scroller to reach its end');
          if (owners.length !== 1) return;
          const owner = owners[0];
          expect(line.getBoundingClientRect().height > owner.clientHeight, 'oversized fixture fits in its scroll pane');
          const lastLine = textRects(line).at(-1);
          expect(lastLine, 'the oversized translation has no rendered text rectangles');
          if (!lastLine) return;
          const saved = owner.scrollTop;
          centerInScroller(owner, lastLine);
          expect(window.standInTextVisible(line, 'last'), 'the final translated line is unreachable');
          owner.scrollTop = saved;
        }

        function inspectPage(expected) {
          const { check, view, live, feedback, theme } = expected;
          context = innerWidth + 'x' + innerHeight + ' ' + (view ?? check) + (theme ? ' ' + theme : '')
            + (live ? ' live' : ' idle') + (feedback ? ' with feedback' : ' without feedback');
          if (check === 'finish') {
            if (issues.size) throw new Error([...issues].join('\n'));
          } else if (check === 'view') {
            inspectView(expected);
          } else if (check === 'acknowledgment') {
            inspectAcknowledgment(expected);
          } else if (check === 'compact-theme') {
            expect(document.documentElement.dataset.theme === theme, 'the host theme was not applied');
            expect(document.getElementById('theme-option-match-windows').getAttribute('aria-checked') === 'true',
              'the saved Match Windows choice changed when Windows switched themes');
            expect(isRenderedVisible(dock) === live, 'dock visibility disagrees with the live state');
            checkThemeChoices(true);
          } else if (check === 'gutter-before') {
            expect(isRenderedVisible(transcript) && overflowY(transcript) <= tolerance, 'one transcript row must fit before growth');
            transcriptWidth = transcript.clientWidth;
          } else if (check === 'gutter-after') {
            expect(overflowY(transcript) > tolerance, 'transcript fixture must cross into overflow');
            expect(transcript.clientWidth === transcriptWidth, 'transcript content width moved when its scrollbar appeared');
          }
        }
        """;
}
