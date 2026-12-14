using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The theme in the shipped page (G32, the G32 entry): the page shows the theme the host resolved and never the
/// browser's own colour-scheme preference; every view takes the shown theme's colours; the General control shows the
/// saved choice, whoever saved it, and asks the host to change it. Through the composed app and headless Edge.
/// </summary>
public sealed partial class ThemePageTests
{
    private const string General = "nav-general";
    private const string Choice = "theme-choice";
    private static readonly string Page = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "Page");

    private static readonly Palette Light = new("light", "rgb(243, 245, 248)", "rgb(255, 255, 255)", "rgb(23, 32, 43)");
    private static readonly Palette Dark = new("dark", "rgb(15, 19, 24)", "rgb(27, 35, 48)", "rgb(231, 236, 242)");

    [Theory]
    [InlineData(true, true, ThemeChoice.Light, false)]
    [InlineData(false, false, ThemeChoice.Dark, true)]
    [InlineData(false, true, ThemeChoice.MatchWindows, true)]
    [InlineData(true, false, ThemeChoice.MatchWindows, false)]
    public void The_page_shows_the_theme_the_host_resolved_whatever_the_browser_prefers(
        bool browserPrefersDark, bool windowsDark, ThemeChoice choice, bool shownDark)
    {
        using var app = new AppRig(beforeStart: rig => rig.ColourMode.StartIn(windowsDark));
        Assert.True(app.Settings.ChooseTheme(choice).IsSaved);
        app.PageLoaded();
        app.Settle();
        var expected = shownDark ? Dark : Light;

        var page = RunWithSystemScheme(
            browserPrefersDark,
            [.. app.Sent.Select(Deliver), Click(General),
                ReadStyle(":root", "color-scheme"), ReadStyle("body", "background-color"), ReadStyle("body", "color"),
                ReadStyle("#session-view", "background-color"), ReadStyle(".general-card", "background-color"),
                ReadStyle("#" + Choice, "color-scheme"), ReadStyle("#" + Choice, "color")]);

        // The run's own query says what the browser prefers, so a page following it would show the other theme.
        Assert.Equal(browserPrefersDark, page.SystemPrefersDark);
        Assert.Contains($"data-theme=\"{expected.Name}\"", page.Dom, StringComparison.Ordinal);
        Assert.Equal(expected.Name, page.Styles[":root color-scheme"]);
        Assert.Equal(expected.Name, page.Styles["#theme-choice color-scheme"]);
        Assert.Equal(expected.Background, page.Styles["body background-color"]);
        Assert.Equal(expected.Text, page.Styles["body color"]);
        Assert.Equal(expected.Text, page.Styles["#theme-choice color"]);
        Assert.Equal(expected.Surface, page.Styles["#session-view background-color"]);
        Assert.Equal(expected.Surface, page.Styles[".general-card background-color"]);
    }

    [Fact]
    public void Every_view_takes_each_themes_text_and_surface_colours()
    {
        // Settings takes its panel names from the tabs. Its visible card headings still take the theme's text colour.
        (string View, string Heading)[] views = [
            ("outgoing-view", "#capture-title"),
            ("incoming-view", "#call-app-title"),
            ("audio-devices-view", "#audio-devices-view h1"),
            ("engines-view", "#engines-view h1"),
            ("profiles-view", "#profiles-view h1"),
            ("hotkeys-view", "#hotkey-list-title"),
            ("voices-view", "#voices-used-now-title"),
            ("general-view", "#appearance-title"),
        ];
        string[] surfaces = ["#session-view", ".outgoing-card", ".incoming-card", ".device-card", ".engine-card", ".profile-card", ".hotkeys-card", ".voice-language", ".general-card", ".side-card"];
        var readings = new Dictionary<string, PageRun>();
        foreach (var (choice, name) in new[] { (ThemeChoice.Light, "light"), (ThemeChoice.Dark, "dark") })
        {
            using var app = new AppRig();
            app.MakeEverythingPresent();
            Assert.True(app.Settings.ChooseTheme(choice).IsSaved);
            app.PageLoaded();
            app.Settle();
            List<PageStep> steps = [.. app.Sent.Select(Deliver)];
            foreach (var (view, heading) in views)
            {
                steps.Add(Click("nav-" + view[..^"-view".Length]));
                steps.Add(ReadStyle(heading, "color"));
            }

            steps.AddRange(surfaces.Select(surface => ReadStyle(surface, "background-color")));
            steps.Add(ReadStyle("#cancel", "background-color"));
            steps.Add(ReadStyle("#cancel", "color"));
            readings[name] = RunWithSystemScheme(name == "light", [.. steps]);
        }

        var light = readings["light"].Styles;
        var dark = readings["dark"].Styles;
        foreach (var (_, heading) in views)
        {
            Assert.Equal(Light.Text, light[$"{heading} color"]);
            Assert.Equal(Dark.Text, dark[$"{heading} color"]);
        }

        foreach (var surface in surfaces)
        {
            Assert.Equal(Light.Surface, light[$"{surface} background-color"]);
            Assert.Equal(Dark.Surface, dark[$"{surface} background-color"]);
        }

        Assert.NotEqual(light["#cancel background-color"], dark["#cancel background-color"]);
        Assert.Equal(Light.Text, light["#cancel color"]);
        Assert.Equal(Dark.Text, dark["#cancel color"]);
    }

    [Fact]
    public void No_stylesheet_writes_a_colour_outside_the_two_theme_sets_and_the_light_set_restates_every_colour()
    {
        var outside = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Page, "*.css"))
        {
            var css = File.ReadAllText(path);
            var sets = Path.GetFileName(path) == "page.css" ? ThemeSet().Matches(css).Select(set => (set.Index, set.Length)).ToList() : [];
            // A colour, or a colour scheme fixing the browser's own controls to one theme, belongs only in the two sets.
            outside.AddRange(ColourLiteral().Matches(css).Concat(ColourScheme().Matches(css))
                .Where(literal => !sets.Any(set => literal.Index >= set.Index && literal.Index < set.Index + set.Length))
                .Select(literal => $"{Path.GetFileName(path)}: {literal.Value}"));
            Assert.DoesNotMatch("prefers-color-scheme", css);
            Assert.DoesNotMatch(@"scrollbar-(?:width|color)\s*:", css);
        }

        Assert.Empty(outside);
        var page = File.ReadAllText(Path.Combine(Page, "page.css"));
        var setTexts = ThemeSet().Matches(page).Select(set => set.Value).ToList();
        Assert.Equal(2, setTexts.Count);
        Assert.StartsWith(":root {", setTexts[0], StringComparison.Ordinal);
        Assert.StartsWith(":root[data-theme=\"light\"] {", setTexts[1], StringComparison.Ordinal);
        Assert.Equal(ColourTokens(setTexts[0]), ColourTokens(setTexts[1]));
        foreach (var script in Directory.EnumerateFiles(Page, "*.js"))
        {
            Assert.DoesNotMatch("prefers-color-scheme|matchMedia", File.ReadAllText(script));
        }
    }

    [Fact]
    public void The_General_control_follows_every_saved_document_whoever_saved_it()
    {
        using var app = new AppRig(beforeStart: rig => rig.ColourMode.StartIn(isDark: true));
        app.PageLoaded();
        var first = Run([.. app.Sent.Select(Deliver), Click(General)]);
        Assert.Equal("match-windows", first.SelectedValues[Choice]);
        Assert.False(first.IsDisabled(Choice));
        Assert.Contains("data-theme=\"dark\"", first.Dom, StringComparison.Ordinal);

        // While matching, a change of Windows' mode alone changes the page's theme, the choice still matching.
        app.ColourMode.Report(isDark: false);
        app.Settle();
        var followed = Run([.. app.Sent.Select(Deliver), Click(General), ReadStyle("body", "background-color")]);
        Assert.Equal("match-windows", followed.SelectedValues[Choice]);
        Assert.Contains("data-theme=\"light\"", followed.Dom, StringComparison.Ordinal);
        Assert.Equal(Light.Background, followed.Styles["body background-color"]);
        app.ColourMode.Report(isDark: true);

        foreach (var (choice, name, shown) in new[] { (ThemeChoice.Light, "light", "light"), (ThemeChoice.Dark, "dark", "dark"), (ThemeChoice.MatchWindows, "match-windows", "dark") })
        {
            Assert.True(app.Settings.ChooseTheme(choice).IsSaved);
            app.Settle();
            var page = Run([.. app.Sent.Select(Deliver), Click(General)]);
            Assert.Equal(name, page.SelectedValues[Choice]);
            Assert.Contains($"data-theme=\"{shown}\"", page.Dom, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Choosing_in_General_shows_the_new_theme_once_saved_and_a_refused_save_changes_nothing_shown()
    {
        using var app = new AppRig(beforeStart: rig => rig.ColourMode.StartIn(isDark: true));
        app.PageLoaded();
        app.Settle();

        var saved = Choose(app, "light", id: 1, accepted: true);
        Assert.Equal("light", saved.SelectedValues[Choice]);
        Assert.Contains("data-theme=\"light\"", saved.Dom, StringComparison.Ordinal);
        Assert.True(saved.IsHidden("save-feedback"));

        PageRun refused;
        using (app.DenyCreatingSettingsFiles())
        {
            refused = Choose(app, "dark", id: 2, accepted: false);
        }

        Assert.Equal("light", refused.SelectedValues[Choice]);
        Assert.Contains("data-theme=\"light\"", refused.Dom, StringComparison.Ordinal);
        Assert.Contains("could not be saved", refused.TextOf("save-feedback"), StringComparison.Ordinal);
        Assert.Equal(ThemeChoice.Light, app.Settings.Current.Theme);
    }

    // The page's change of the control, the host's handling of the intent it posts, and the page shown the replies.
    private static PageRun Choose(AppRig app, string choice, long id, bool accepted)
    {
        var at = app.Sent.Count;
        PageStep[] change = [.. app.Sent.Select(Deliver), Click(General), ChooseOption(Choice, choice)];
        var editing = Run(change);
        Assert.NotEqual(choice, editing.SelectedValues[Choice]);
        Assert.True(editing.IsDisabled(Choice));
        var request = JsonNode.Parse(Assert.Single(editing.Posted, posted => posted.Contains("\"intent\"", StringComparison.Ordinal)))!.AsObject();
        Assert.Equal("choose-theme", (string?)request["name"]);
        Assert.Equal(choice, (string?)request["arguments"]!["theme"]);
        var pageId = (long)request["id"]!;
        request["id"] = id;
        app.PageSays(request.ToJsonString());
        app.Settle();

        var replies = app.Sent.Skip(at).Select(text => JsonNode.Parse(text)!.AsObject()).ToList();
        var answer = Assert.Single(replies, message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);
        Assert.Equal(accepted, (bool)answer["accepted"]!);
        answer["id"] = pageId;
        var completed = Run([.. change, .. replies.Select(message => Deliver(message.ToJsonString())), Click(General)]);
        Assert.False(completed.IsDisabled(Choice));
        return completed;
    }

    private static List<string> ColourTokens(string set) =>
        [.. Regex.Matches(set, @"(--[\w-]+):\s*(#|rgba?\()").Select(token => token.Groups[1].Value).Order(StringComparer.Ordinal)];

    [GeneratedRegex(@":root(\[data-theme=""light""\])? \{[^}]*\}")]
    private static partial Regex ThemeSet();

    [GeneratedRegex(@"#[0-9a-fA-F]{3,8}\b|\b(rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\(|(?<![-\w])(white|black|red|green|blue|gray|grey|silver|yellow|orange|purple|navy|teal)(?![-\w])")]
    private static partial Regex ColourLiteral();

    [GeneratedRegex(@"color-scheme\s*:")]
    private static partial Regex ColourScheme();

    private sealed record Palette(string Name, string Background, string Surface, string Text);
}
