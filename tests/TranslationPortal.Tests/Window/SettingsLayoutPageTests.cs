using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

public sealed class SettingsLayoutPageTests
{
    private static readonly string[] SettingsViews = ["outgoing", "incoming", "hotkeys", "voices", "general"];

    [Theory]
    [InlineData(620, 580)]
    [InlineData(800, 580)]
    [InlineData(1280, 649)]
    [InlineData(1920, 1009)]
    public void Each_Settings_item_in_the_rail_shows_its_view_as_the_one_current(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();
        RunAtCssViewport(width, height, [
            Show(app),
            .. SettingsViews.SelectMany(view => new[] {
                Click("nav-" + view),
                ControlsFit(".rail", ".nav-item"),
                Inspect(new { view }),
            }),
        ], SettingsItems);
    }

    [Theory]
    [InlineData(384, 384)]
    [InlineData(512, 384)]
    public void Each_Settings_item_can_be_reached_on_a_more_tightly_clamped_monitor(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();
        RunInFrame(width, height, [
            Show(app),
            .. SettingsViews.SelectMany(view => new[] { PressKey("nav-" + view, "Enter"), Inspect(view) }),
            NoHorizontalOverflow(),
        ], """
            function inspectPage(view) {
              const item = document.getElementById('nav-' + view);
              const rail = document.querySelector('.rail').getBoundingClientRect();
              const box = item.getBoundingClientRect();
              if (item.tabIndex !== 0 || item.disabled || document.activeElement !== item || document.getElementById(view + '-view').hidden) {
                throw new Error('Keyboard navigation did not reveal ' + view);
              }
              if (box.top < Math.max(0, rail.top) - 0.5 || box.bottom > Math.min(innerHeight, rail.bottom) + 0.5) {
                throw new Error('The rail did not bring ' + item.id + ' into sight: ' + box.top + '..' + box.bottom);
              }
            }
            """);
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1920, 1009)]
    public void Settings_panes_fill_the_view_while_cards_have_a_readable_maximum_width(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        RunAtCssViewport(width, height, [
            Show(app),
            .. SettingsViews.SelectMany(view => new[] {
                Click("nav-" + view), NoHorizontalOverflow(), FullViewWidth(view + "-view"),
                Inspect(new { pane = view + "-view" }),
            }),
        ], CardWidths);
    }

    // From the smallest admitted window up, the Settings switches have their full size. Session has none: listening is set
    // in Settings → Incoming alone.
    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 580)]
    [InlineData(1280, 800)]
    public void Settings_switches_keep_their_full_size(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();
        RunAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver), Click("nav-incoming"), Inspect(new { id = "listening", compact = false }),
            Click("nav-hotkeys"), Inspect(new { id = "mode-sounds-switch", compact = false }),
        ], SwitchSizes);
    }

    [Fact]
    public void The_page_omits_repeated_instructions_and_keeps_engine_disclosures()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = Run(Show(app), Click("nav-engines"));
        string[] obsolete = [
            "Changes apply immediately", "Press Enter or leave a number field to save",
            "How loud the synthesized voice is on the virtual microphone", "How loud the translation is in your headphones",
            "Match Windows follows the app colour mode set in Windows", "The selected engine translates in both directions",
            "Choose the running app whose speech you want to translate or listen to",
            "Outgoing starts translating", "Outgoing carries your own voice", "Outgoing virtual microphone silenced",
            "Incoming translation turned on", "Incoming translation turned off",
        ];
        Assert.All(obsolete, words => Assert.DoesNotContain(words, page.Dom, StringComparison.Ordinal));
        Assert.Contains("stay on this PC", page.TextOf("local-engine-card"), StringComparison.Ordinal);
        Assert.Contains("goes only to Google", page.TextOf("gemini-engine-card"), StringComparison.Ordinal);
        Assert.Contains("charges", page.TextOf("gemini-engine-card"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("outgoing", LagLimit, "none", "2000")]
    [InlineData("incoming", "incoming-lag-limit", "none", "2000")]
    [InlineData("general", "recent-conversation-length", "8", "9")]
    public void A_native_stepper_select_posts_its_choice_without_showing_the_browser_arrow(
        string tab, string id, string confirmed, string proposed)
    {
        using var app = new AppRig();
        app.PageLoaded();
        var selector = "select#" + id + ".stepper-select";
        var page = Run(Show(app), Click("nav-" + tab), Reveal(id), WithinViewport(id),
            ReadStyle(selector, "appearance"), ReadStyle(selector, "text-align"), ReadStyle(selector, "width"), ChooseOption(id, proposed));
        var intent = JsonNode.Parse(Assert.Single(Intents(page)))!;
        Assert.Equal("set-" + id, (string?)intent["name"]);
        Assert.Equal(proposed, (string?)intent["arguments"]!["value"]);
        Assert.Equal(confirmed, page.SelectedValues[id]);
        Assert.Equal("none", page.Styles[selector + " appearance"]);
        Assert.Equal("center", page.Styles[selector + " text-align"]);

        // A saved custom lag limit can have a longer label than any of the presets.
        var longest = tab == "general" ? "20" : "59999";
        Assert.True((bool)app.PageAsks(101, "set-" + id, new JsonObject { ["value"] = longest })["accepted"]!);
        var restored = Run(Show(app), Click("nav-" + tab), ReadStyle(selector, "width"));
        Assert.Equal(longest, restored.SelectedValues[id]);
        Assert.Equal(page.Styles[selector + " width"], restored.Styles[selector + " width"]);
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void Volume_readouts_stay_compact_and_unboxed_as_their_values_change(int width, int height)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetOutgoingVoiceVolume(0.01).IsSaved);
        Assert.True(app.Settings.SetIncomingVoiceVolume(0.01).IsSaved);
        app.PageLoaded();
        (string Tab, string Id, string Label, string Minimum)[] fields = [
            (Outgoing, Voice, "Translated voice", "1"),
            (Outgoing, Original, "Your mic in the call", "0"),
            (Outgoing, MonitorVolume, "Hear the translation", "0"),
            ("nav-incoming", "incoming-voice-volume", "Translated voice", "1"),
        ];
        List<PageStep> steps = [Show(app)];
        foreach (var (tab, id, label, minimum) in fields)
        {
            var slider = "slider-" + id;
            steps.AddRange([
                Click(tab),
                Inspect(new { id, label, minimum, value = minimum }),
                TypeIn(slider, "9"), Inspect(new { id, label, minimum, value = "9" }),
                TypeIn(slider, "100"), Inspect(new { id, label, minimum, value = "100" }),
                FocusId(id), TypeIn(id, "37.5"), Inspect(new { id, label, minimum, value = "37.5", draft = true }),
                TypeIn(id, "99.9959"), Inspect(new { id, label, minimum, value = "99.9959", draft = true }),
                TypeIn(id, "37.52551"), Inspect(new { id, label, minimum, value = "37.52551", draft = true }),
                TypeIn(slider, "100"), CommitValue(id),
            ]);
        }
        var page = RunAtCssViewport(width, height, [.. steps], VolumeReadouts);
        Assert.Empty(Intents(page));
    }

    [Fact]
    public void Settings_disclosures_are_reachable_and_their_control_hints_have_accessible_connections()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var page = RunAtCssViewport(800, 580, [
            Show(app), Click("nav-outgoing"),
            Hint(Original, "microphone.*translation.*(key|push-to-talk).*open mic"),
            Hint(MonitorVolume, "Hear each translation when it plays to the call, at your own headphone volume"),
            Hint(Pause, "default 0.8 s \\(0.1–5 s\\).*sentences cut off.*longer.*slow to start.*shorter"),
            Hint(Maximum, "default 15 s \\(1–60 s\\).*utterance ends.*capture.*new one"),
            .. OpenedHint("outgoing-lag-info", LagLimit, "translation.*skipped.*not voiced"),
            Click("nav-audio-devices"),
            Hint("call-app-choice", "sound.*unchanged"),
            Click("nav-incoming"),
            Hint("incoming-pause", "default 0.8 s \\(0.1–5 s\\).*sentences cut off.*longer.*slow to start.*shorter"),
            Hint("incoming-maximum", "default 15 s \\(1–60 s\\).*capture.*new utterance"),
            .. OpenedHint("incoming-lag-info", "incoming-lag-limit", "stale speech.*skipped"),
            Hint("listening", "conversation memory.*heard and never voiced.*first direction switch"),
            Click("nav-hotkeys"),
            Hint("sound-effects-switch", "headphones only.*never sent to the call"),
            Hint("mode-sounds-switch", "translating.*pass-through.*off.*incoming.*cancel"),
            Hint("warning-sounds-switch", "refused switches.*failed utterances"),
            Click("nav-general"),
            Hint("recent-conversation-length", "both sides.*engine.*0.*keep conversation memory empty.*default: 8"),
            Inspect(new { id = "export-settings", words = "(never|no).*cloud key.*(call|transcript)", disclosure = true }),
        ], AccessibleHints);

        Assert.Equal("Conversation memory", page.TextOf("recent-conversation-title"));
    }

    private static PageStep Hint(string id, string words) => Inspect(new { id, words });

    // The lag-limit explanations are kept behind an info button, "opened by click or keyboard", instead of standing as
    // permanent paragraphs: their control's description is read in the opened popover. Listening's stands inline (G25).
    private static PageStep[] OpenedHint(string button, string id, string words) => [Reveal(button), Click(button), Hint(id, words), Click(button)];

    private const string SettingsItems = """
        function inspectPage({ view }) {
          const group = document.querySelector('.rail [role="group"]');
          const items = [...group.querySelectorAll('button')];
          const active = document.getElementById('nav-' + view);
          const panel = document.getElementById(view + '-view');
          if (items.length !== 5 || document.querySelectorAll('.rail [aria-current="page"]').length !== 1
              || active.getAttribute('aria-current') !== 'page' || !isRenderedVisible(panel)) {
            throw new Error('The five Settings items do not show #' + panel.id + ' as current');
          }
          // The panel takes its name from its own page title, in the item's words, and no other heading repeats them.
          const itemWords = active.textContent.trim();
          const title = document.getElementById(panel.getAttribute('aria-labelledby'));
          if (active.getAttribute('aria-controls') !== panel.id || title?.tagName !== 'H1' || !title.closest('.page-head')
              || !panel.contains(title) || !isRenderedVisible(title) || title.textContent.trim() !== itemWords) {
            throw new Error('#' + panel.id + ' is not named by its page title in the words of #' + active.id);
          }
          const repeated = [...panel.querySelectorAll('h1, h2, h3, h4, h5, h6, [role="heading"]')].find(heading =>
            heading !== title && isRenderedVisible(heading) && (heading.textContent.trim() === itemWords
              || heading.textContent.trim().startsWith(itemWords + ' ·')));
          if (repeated) throw new Error('Repeated Settings title in #' + panel.id + ': ' + repeated.textContent);
          // Where the rail shows words, each item's are whole; as icons, its label shows on hover and focus.
          const words = active.lastElementChild;
          if (getComputedStyle(words).position !== 'fixed' && items.some(item => !window.standInTextVisible(item.lastElementChild))) {
            throw new Error('A Settings item clipped its label at ' + innerWidth + 'px');
          }
        }
        """;

    private const string VolumeReadouts = """
        const volumeWidths = new Map();

        function inspectPage({ id, label, minimum, value, draft }) {
          const input = document.getElementById(id);
          const slider = document.getElementById('slider-' + id);
          const caption = input.labels[0];
          const readout = input.closest('.slider-readout');
          const unit = readout.querySelector('.slider-unit');
          const group = caption.closest('.field-label');
          if (input.type !== 'text' || input.inputMode !== 'decimal' || !input.matches('.slider-num') || input.disabled || input.readOnly
              || slider.type !== 'range' || slider.disabled || caption.textContent.trim() !== label
              || slider.getAttribute('aria-labelledby') !== caption.id
              || input.min !== minimum || slider.min !== minimum || input.max !== '100' || slider.max !== '100'
              || input.value !== value || slider.value !== (draft ? '100' : value) || unit.textContent.trim() !== '%'
              || !isRenderedVisible(input) || !isRenderedVisible(unit)) {
            throw new Error('Expected a named, editable percentage of ' + value + '% for #' + id);
          }
          if (value === '0' && (group.innerText.trim() !== label || readout.innerText.trim() !== '%')) {
            throw new Error('The field for #' + id + ' should show 0% with no additional zero-state words');
          }

          const inputWidth = input.getBoundingClientRect().width;
          const width = readout.getBoundingClientRect().width;
          const inputStyle = getComputedStyle(input);
          if (draft && !(document.activeElement === input && [input, readout].some(element => {
            const style = getComputedStyle(element);
            return style.outlineStyle !== 'none' && parseFloat(style.outlineWidth) > 0;
          }))) throw new Error('No visible keyboard focus on #' + id);
          const canvas = document.createElement('canvas').getContext('2d');
          canvas.font = inputStyle.fontWeight + ' ' + inputStyle.fontSize + ' ' + inputStyle.fontFamily;
          const available = input.clientWidth - parseFloat(inputStyle.paddingLeft) - parseFloat(inputStyle.paddingRight);
          if (canvas.measureText(value).width > available + 0.5 || width > 70
              || (!draft && (hasBox(getComputedStyle(readout)) || hasBox(inputStyle)))) {
            throw new Error('Expected a compact unboxed percentage for #' + id + ', got ' + inputWidth + 'px in ' + width + 'px');
          }
          const prior = volumeWidths.get(id);
          if (prior && (prior.width !== width || prior.inputWidth !== inputWidth)) {
            throw new Error('The percentage for #' + id + ' changed widths at ' + value + '%');
          }
          volumeWidths.set(id, { width, inputWidth });
        }

        function hasBox(style) {
          const transparent = 'rgba(0, 0, 0, 0)';
          return style.backgroundColor !== transparent
              || ['Top', 'Right', 'Bottom', 'Left'].some(side =>
                parseFloat(style['border' + side + 'Width']) > 0 && style['border' + side + 'Color'] !== transparent);
        }
        """;

    private const string CardWidths = """
        function inspectPage({ pane }) {
          const panel = document.getElementById(pane);
          const frame = panel.getBoundingClientRect();
          const cards = [...panel.querySelectorAll('.card')].filter(isRenderedVisible);
          if (cards.length === 0) {
            throw new Error('No settings cards rendered in #' + pane);
          }
          const boxes = cards.map(card => card.getBoundingClientRect());
          const left = Math.min(...boxes.map(box => box.left));
          const right = Math.max(...boxes.map(box => box.right));
          const span = right - left;
          const maximum = Math.min(1120, panel.clientWidth);
          if (left < frame.left - 0.5 || right > frame.right + 0.5 || span > maximum + 1 || span < maximum * 0.9) {
            throw new Error('Settings cards in #' + pane + ' span ' + span + 'px in a ' + frame.width + 'px pane');
          }
        }
        """;

    private const string SwitchSizes = """
        function inspectPage({ id, compact }) {
          const control = document.getElementById(id);
          const track = control.parentElement.querySelector('.switch-track') ?? control;
          const { width, height } = track.getBoundingClientRect();
          if (!isRenderedVisible(track) || height !== (compact ? 15 : 24)
              || width !== (compact ? 28 : 40)) {
            throw new Error('Expected ' + (compact ? 'a compact' : 'a full-size') + ' switch for #' + id
              + ', observed ' + width + ' by ' + height);
          }
        }
        """;

    private const string AccessibleHints = """
        function inspectPage({ id, words, disclosure }) {
          for (const element of document.querySelectorAll('[aria-describedby]')) {
            for (const target of element.getAttribute('aria-describedby').split(/\s+/)) {
              if (!document.getElementById(target)) throw new Error('Missing description #' + target);
            }
          }
          const control = document.getElementById(id);
          const candidates = disclosure ? [...control.closest('.field').querySelectorAll('p')]
            : (control.getAttribute('aria-describedby') || '').split(/\s+/).map(target => document.getElementById(target));
          const meaning = new RegExp(words, 'i');
          revealHint(candidates.find(item => item && isRenderedVisible(item)
            && meaning.test(item.textContent.replace(/\s+/g, ' '))), id);
        }

        function revealHint(hint, id) {
          if (!hint) {
            throw new Error('Missing visible disclosure for #' + id);
          }
          hint.scrollIntoView({ block: 'center' });
          if (!window.standInTextVisible(hint)) {
            throw new Error('Cannot scroll to the disclosure for #' + id);
          }
        }
        """;
}
