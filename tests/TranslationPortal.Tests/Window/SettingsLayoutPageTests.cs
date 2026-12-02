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
    public void Settings_tabs_stay_on_one_reachable_row(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();
        RunAtCssViewport(width, height, [
            Show(app), Click("nav-settings"),
            .. SettingsViews.SelectMany(view => new[] {
                Click("nav-" + view),
                ControlsFit("#settings-tabs", "button"),
                Inspect(new { view }),
            }),
        ], SettingsTabs);
    }

    [Theory]
    [InlineData(384, 384)]
    [InlineData(512, 384)]
    public void Each_settings_tab_can_be_reached_on_a_more_tightly_clamped_monitor(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();
        RunInFrame(width, height, [
            Show(app), Click("nav-settings"),
            .. SettingsViews.SelectMany(view => new[] { PressKey("nav-" + view, "Enter"), TextInView("nav-" + view), Inspect(view) }),
            NoHorizontalOverflow(),
        ], """
            function inspectPage(view) {
              const nav = document.getElementById('settings-tabs');
              const tabs = [...nav.querySelectorAll('button')];
              if (tabs.some(tab => tab.tabIndex !== 0 || tab.disabled || tab.offsetTop !== tabs[0].offsetTop)
                  || document.activeElement.id !== 'nav-' + view || document.getElementById(view + '-view').hidden) {
                throw new Error('Keyboard navigation did not reveal ' + view + ' on a single row');
              }
              const needsScroll = innerWidth === 384;
              if ((nav.scrollWidth > nav.clientWidth) !== needsScroll || getComputedStyle(nav).overflowX !== 'auto') {
                throw new Error('Settings tabs should scroll only at the narrower viewport');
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

    [Theory]
    [InlineData(800, 580, true)]
    [InlineData(1280, 580, true)]
    [InlineData(1280, 800, false)]
    public void Only_the_Session_switch_uses_the_compact_size(int width, int height, bool compact)
    {
        using var app = new AppRig();
        app.PageLoaded();
        RunAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver), Click("nav-session"), Inspect(new { id = "session-listening", compact }),
            Click("nav-incoming"), Inspect(new { id = "listening", compact = false }),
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

    [Fact]
    public void Settings_disclosures_are_reachable_and_their_control_hints_have_accessible_connections()
    {
        using var app = new AppRig();
        app.PageLoaded();
        RunAtCssViewport(800, 580, [
            Show(app), Click("nav-outgoing"),
            Hint(Original, "microphone.*translation.*(key|push-to-talk).*open mic"),
            Hint(MonitorVolume, "translation.*headphones"),
            Hint(Pause, "pause.*ends?.*utterance"),
            Hint(Maximum, "utterance ends.*capture.*new one"),
            Hint(LagLimit, "translation.*skipped.*not voiced"),
            Click("nav-incoming"),
            Hint("call-app-choice", "sound.*unchanged"),
            Hint("incoming-pause", "pause.*ends?.*utterance"),
            Hint("incoming-maximum", "capture.*new utterance"),
            Hint("incoming-lag-limit", "stale speech.*skipped"),
            Hint("listening", "recent conversation.*without voicing.*first direction switch"),
            Click("nav-hotkeys"),
            Hint("mode-sounds-switch", "warning and failure always play"),
            Click("nav-general"),
            Hint("recent-conversation-length", "both sides.*engine.*0.*empty"),
            Inspect(new { id = "export-settings", words = "(never|no).*cloud key.*(call|transcript)", disclosure = true }),
        ], AccessibleHints);
    }

    private static PageStep Hint(string id, string words) => Inspect(new { id, words });

    private const string SettingsTabs = """
        function inspectPage({ view }) {
          const nav = document.getElementById('settings-tabs');
          const tabs = [...nav.querySelectorAll('button')];
          const active = document.getElementById('nav-' + view);
          const panel = document.getElementById(view + '-view');
          const bottom = nav.getBoundingClientRect().bottom;
          if (tabs.length !== 5 || nav.querySelectorAll('[aria-current="page"]').length !== 1
              || active.getAttribute('aria-current') !== 'page' || !isRenderedVisible(panel)) {
            throw new Error('The five Settings tabs do not show #' + panel.id + ' as current');
          }
          if (tabs.some(tab => Math.abs(tab.getBoundingClientRect().bottom - bottom) > 1
              || !window.standInTextVisible(tab))) {
            throw new Error('A Settings tab left the bottom row or clipped its label at ' + innerWidth + 'px');
          }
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
          if (!isRenderedVisible(track) || height !== (compact ? 15 : 20)
              || width !== (compact ? 28 : id === 'mode-sounds-switch' ? 36 : 34)) {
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
