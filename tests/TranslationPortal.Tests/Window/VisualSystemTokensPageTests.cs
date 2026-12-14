using System.Drawing;
using System.Text.RegularExpressions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The shared visual system (G32): dark cards stand off the page by their surface and border; every text colour stays
/// readable and every operable control's edge visible on each surface either theme draws; the native window paints
/// the page's own dark background; and one spacing scale gives every view the same gap between stacked cards without
/// overflow. Through the composed app and headless Edge.
/// </summary>
public sealed partial class VisualSystemTokensPageTests
{
    private static readonly string Page = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "Page");
    private static readonly string[] Views = [
        "outgoing-view", "incoming-view", "hotkeys-view", "voices-view", "general-view",
        "audio-devices-view", "engines-view", "profiles-view",
    ];

    [Fact]
    public void Dark_cards_stand_off_the_page_by_their_surface_and_border()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(ThemeChoice.Dark).IsSaved);
        app.PageLoaded();
        app.Settle();

        var page = Run([.. app.Sent.Select(Deliver), Click("nav-general"),
            ReadStyle("body", "background-color"), ReadStyle(".general-card", "background-color"),
            ReadStyle(".general-card", "border-top-color"), ReadStyle(".rail", "background-color")]);

        Assert.Equal("rgb(15, 19, 24)", page.Styles["body background-color"]);
        Assert.Equal("rgb(27, 35, 48)", page.Styles[".general-card background-color"]);
        Assert.Equal("rgb(46, 56, 70)", page.Styles[".general-card border-top-color"]);
        Assert.Equal("rgb(11, 14, 18)", page.Styles[".rail background-color"]);
    }

    [Theory]
    [InlineData(ThemeChoice.Dark)]
    [InlineData(ThemeChoice.Light)]
    public void Text_stays_readable_and_control_edges_visible_on_every_surface(ThemeChoice theme)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();

        RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Inspect(new { op = "contrast" })], Script);
    }

    [Fact]
    public void The_native_window_the_swatches_and_the_written_check_paint_the_pages_dark_background()
    {
        var css = File.ReadAllText(Path.Combine(Page, "page.css"));
        var sets = ThemeSet().Matches(css).Select(set => set.Value).ToList();
        Assert.Equal(2, sets.Count);
        var dark = Tokens(sets[0]);
        var expected = ColorTranslator.FromHtml(dark["--bg"]);
        Assert.Equal(Color.FromArgb(expected.R, expected.G, expected.B), WindowChrome.BackgroundColor(dark: true));
        foreach (var set in sets.Select(Tokens))
        {
            Assert.Equal(dark["--bg"], set["--swatch-dark-bg"]);
            Assert.Equal(dark["--rail"], set["--swatch-dark-rail"]);
            Assert.Equal(dark["--surface-2"], set["--swatch-dark-surface"]);
        }

        var checks = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "MANUAL_CHECKS.md"));
        Assert.Contains($"the dark `{dark["--bg"]}` background", checks, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1920, 1009, ThemeChoice.Dark)]
    public void Every_view_sets_its_cards_one_gap_apart_without_overflow(int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();
        List<PageStep> steps = [.. app.Sent.Select(Deliver), Inspect(new { op = "scale" })];
        foreach (var view in Views)
        {
            steps.Add(Click("nav-" + view[..^"-view".Length]));
            steps.Add(Inspect(new { op = "gaps", view }));
            steps.Add(NoHorizontalOverflow());
        }

        RunAtCssViewport(width, height, [.. steps], Script);
    }

    private static Dictionary<string, string> Tokens(string set) =>
        Regex.Matches(set, @"(--[\w-]+):\s*(#[0-9a-fA-F]{6})\b").ToDictionary(token => token.Groups[1].Value, token => token.Groups[2].Value);

    [GeneratedRegex(@":root(\[data-theme=""light""\])? \{[^}]*\}")]
    private static partial Regex ThemeSet();

    private const string Script = """
        function channel(value) {
          const c = value / 255;
          return c <= 0.03928 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
        }
        function luminance(hex) {
          const [r, g, b] = [1, 3, 5].map(at => parseInt(hex.slice(at, at + 2), 16));
          return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b);
        }
        function ratio(a, b) {
          const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
          return (hi + 0.05) / (lo + 0.05);
        }
        function token(name) {
          return getComputedStyle(document.documentElement).getPropertyValue(name).trim();
        }
        function inspectPage(expected) {
          if (expected.op === 'contrast') {
            const surfaces = ['--bg', '--rail', '--header-bg', '--surface', '--surface-2', '--surface-3'];
            const needs = { '--text': 4.5, '--text-2': 4.5, '--text-3': 4.5, '--edge': 3 };
            const short = [];
            for (const surface of surfaces) {
              for (const [ink, least] of Object.entries(needs)) {
                const shown = ratio(token(ink), token(surface));
                if (!(shown >= least)) short.push(ink + ' on ' + surface + ' ' + shown.toFixed(2));
              }
            }
            if (short.length) throw Error(document.documentElement.dataset.theme + ': ' + short.join('; '));
          } else if (expected.op === 'scale') {
            const scale = [1, 2, 3, 4, 5, 6].map(step => token('--space-' + step));
            if (scale.join(' ') !== '4px 8px 12px 16px 20px 24px') throw Error('Spacing scale ' + scale.join(' '));
          } else if (expected.op === 'gaps') {
            const panel = document.getElementById(expected.view);
            // Pages and columns stack cards, and card grids do too once they fall to one column.
            const stacks = [...panel.querySelectorAll('.page, .stack, .columns, .columns-wide')].filter(stack => stack.getClientRects().length);
            if (!stacks.length) throw Error('No card stack shown on ' + expected.view);
            for (const stack of stacks) {
              const gap = getComputedStyle(stack).rowGap;
              if (gap !== '16px') throw Error(expected.view + ' ' + stack.className + ' gap ' + gap);
              if (stack.scrollWidth > stack.clientWidth + 1) throw Error(expected.view + ' ' + stack.className + ' overflows sideways');
            }
          }
        }
        """;
}
