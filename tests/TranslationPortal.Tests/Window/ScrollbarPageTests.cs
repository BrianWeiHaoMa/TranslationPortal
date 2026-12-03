using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

public sealed class ScrollbarPageTests
{
    [Fact]
    public void The_shell_and_Session_panes_reserve_the_scrollbar_width()
    {
        using var app = new AppRig();
        app.PageLoaded();
        string[] panes = [".rail", ".setbacks", ".side", ".transcript", ".transcript-empty", "#import-pending .dialog-body"];
        var page = RunAtCssViewport(800, 580, [
            Deliver(app.View.ToJsonString()), .. panes.Select(pane => ReadStyle(pane, "scrollbar-gutter")),
        ]);
        foreach (var pane in panes)
        {
            Assert.Equal("stable", page.Styles[pane + " scrollbar-gutter"]);
        }
    }

    [Fact]
    public void Overflowing_settings_panes_use_thin_buttonless_scrollbars_that_follow_a_live_theme_change()
    {
        using var app = new AppRig(beforeStart: rig => rig.ColourMode.StartIn(isDark: true));
        app.PageLoaded();
        var dark = Deliver(app.View.ToJsonString());
        app.ColourMode.Report(isDark: false);
        app.Settle();
        var light = Deliver(app.View.ToJsonString());

        RunAtCssViewport(800, 580, [
            dark, Click("nav-outgoing"), Inspect(new { theme = "dark", end = "monitor-volume" }),
            Click("nav-incoming"), Inspect(new { theme = "dark", end = "listening" }),
            light, Inspect(new { theme = "light", end = "listening" }),
            Click("nav-outgoing"), Inspect(new { theme = "light", end = "monitor-volume" }),
        ], ScrollOwner + ScrollbarAppearance);
    }

    [Fact]
    public void Crossing_vertical_overflow_in_profiles_keeps_existing_content_in_the_same_columns()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var shortList = Deliver(app.View.ToJsonString());
        for (var index = 1; index < 24; index++)
        {
            Assert.True(app.Settings.CreateProfile($"Example profile {index:D2}", Language.Japanese, Language.English, "").IsSaved);
        }

        app.Settle();
        var longList = Deliver(app.View.ToJsonString());
        RunAtCssViewport(800, 580, [
            shortList, Click("nav-profiles"), Inspect(new { overflowing = false }),
            longList, Inspect(new { overflowing = true }), Reveal("edit-profile-23"),
            shortList, Inspect(new { overflowing = false }), Reveal("edit-profile-0"),
        ], ScrollOwner + OverflowGeometry);
    }

    private const string ScrollOwner = """
        function verticalScrollers(element) {
          const scrollers = [];
          for (let parent = element.parentElement; parent; parent = parent.parentElement) {
            if (['auto', 'scroll'].includes(getComputedStyle(parent).overflowY) && parent.clientHeight > 0) {
              scrollers.push(parent);
            }
          }
          return scrollers;
        }

        """;

    private const string ScrollbarAppearance = """
        const themeThumbs = new Map();
        function inspectPage({ theme, end }) {
          const scroller = verticalScrollers(document.getElementById(end))
            .find(candidate => candidate.scrollHeight > candidate.clientHeight);
          if (!scroller) {
            throw new Error('Expected vertical overflow on the way to #' + end);
          }
          const style = getComputedStyle(scroller);
          const bar = getComputedStyle(scroller, '::-webkit-scrollbar');
          const track = getComputedStyle(scroller, '::-webkit-scrollbar-track');
          const thumb = getComputedStyle(scroller, '::-webkit-scrollbar-thumb');
          const button = getComputedStyle(scroller, '::-webkit-scrollbar-button');
          if (style.colorScheme !== theme || style.scrollbarWidth !== 'auto' || style.scrollbarColor !== 'auto') {
            throw new Error('Wrong colour scheme or native scrollbar overrides near #' + end);
          }
          const border = parseFloat(style.borderLeftWidth) + parseFloat(style.borderRightWidth);
          const gutter = scroller.offsetWidth - scroller.clientWidth - border;
          if (bar.width !== '8px' || bar.height !== '8px' || Math.abs(gutter - 8) > 0.5) {
            throw new Error('Expected an 8px scrollbar near #' + end + ', observed '
              + bar.width + ' by ' + bar.height + ' with a ' + gutter + 'px gutter');
          }
          if (!style.scrollbarGutter.startsWith('stable')) {
            throw new Error('The settings scroll owner near #' + end + ' has no stable gutter');
          }
          if (track.backgroundColor !== 'rgba(0, 0, 0, 0)' || track.backgroundImage !== 'none'
              || !['TopLeft', 'TopRight', 'BottomLeft', 'BottomRight'].every(
                corner => parseFloat(thumb['border' + corner + 'Radius']) > 0)
              || thumb.backgroundColor === 'rgba(0, 0, 0, 0)'
              || (button.display !== 'none' && (button.width !== '0px' || button.height !== '0px'))) {
            throw new Error('Expected a clear track, rounded visible thumb and no buttons near #' + end);
          }
          if (themeThumbs.has(theme) && themeThumbs.get(theme) !== thumb.backgroundColor) {
            throw new Error('Scrollbars disagree in ' + theme + ' near #' + end);
          }
          const otherTheme = theme === 'dark' ? 'light' : 'dark';
          if (themeThumbs.get(otherTheme) === thumb.backgroundColor) {
            throw new Error('Scrollbar thumb did not change colour with the page theme');
          }
          themeThumbs.set(theme, thumb.backgroundColor);
        }
        """;

    private const string OverflowGeometry = """
        let before;
        function inspectPage({ overflowing }) {
          const list = document.getElementById('profile-list');
          const firstRow = list.querySelector('li');
          if (!firstRow || list.children.length !== (overflowing ? 24 : 1)) {
            throw new Error('The page did not render the expected profile list');
          }
          const scrollers = verticalScrollers(list);
          const scrollOwner = scrollers.find(scroller => scroller.scrollHeight > scroller.clientHeight);
          if (Boolean(scrollOwner) !== overflowing) {
            throw new Error('Expected ' + (overflowing ? 'an overflowing' : 'a fitting') + ' profile list');
          }
          const coordinates = [document.getElementById('profiles-title'), firstRow, document.getElementById('new-profile')]
            .flatMap(element => {
              const { left, right } = element.getBoundingClientRect();
              return [left, right];
            });
          if (!before) {
            before = { coordinates, widths: new Map(scrollers.map(scroller => [scroller, scroller.clientWidth])) };
            return;
          }
          if (scrollOwner && (!getComputedStyle(scrollOwner).scrollbarGutter.startsWith('stable')
              || before.widths.get(scrollOwner) !== scrollOwner.clientWidth)) {
            throw new Error('The profile scroll owner did not reserve the same width before and after overflow');
          }
          if (coordinates.some((edge, index) => Math.abs(edge - before.coordinates[index]) > 0.5)) {
            throw new Error('Profile content moved horizontally: ' + before.coordinates + ' to ' + coordinates);
          }
        }
        """;
}
