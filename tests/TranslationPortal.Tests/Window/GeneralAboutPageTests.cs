using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Settings → General's compact Appearance row and About card in the shipped page, through the composed app and headless
/// Edge: "An About card: version, data folder, notices, how it works", with "Appearance as one compact row so Export and
/// import is not two scrolls down at 800 × 580" (G32, N3).
/// </summary>
public sealed class GeneralAboutPageTests
{
    private const string General = "nav-general";

    private static double Pixels(string length) =>
        double.Parse(length.Replace("px", "", StringComparison.Ordinal), System.Globalization.CultureInfo.InvariantCulture);

    private static List<JsonObject> ParsedIntents(PageRun page) =>
        [.. page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == WindowMessages.IntentType)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Appearance_is_one_row_where_there_is_room_and_Export_and_import_is_in_reach(bool dark)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(dark ? ThemeChoice.Dark : ThemeChoice.Light).IsSaved);
        app.PageLoaded();

        var run = RunAtCssViewport(800, 580, [
            .. app.Sent.Select(Deliver), Click(General),
            NoHorizontalOverflow(),
            FitsWithoutClipping(".theme-choice-card .choice-title"),
            ControlsFit("#theme-choices", ".theme-choice-card"),
            WithinViewport("theme-option-dark"),
            WithinViewport("recent-conversation-length"),
            WithinViewport("export-settings"),
            WithinViewport("import-settings"),
            ReadStyle(".appearance-card", "height"),
            ReadStyle("#theme-choices", "height"),
        ]);
        var roomy = RunAtCssViewport(1280, 800, [
            .. app.Sent.Select(Deliver), Click(General), WithinViewport("export-settings"), WithinViewport("start-mode-pass-through"),
            ReadStyle(".appearance-card", "height"),
        ]);

        // One row where there is room: the heading beside the three choices and the text size. At the smallest window
        // the text size takes a second row, and the three choices still share one line.
        Assert.True(Pixels(roomy.Styles[".appearance-card height"]) <= 90, "Appearance is " + roomy.Styles[".appearance-card height"] + " tall.");
        Assert.True(Pixels(run.Styles[".appearance-card height"]) <= 130, "Appearance is " + run.Styles[".appearance-card height"] + " tall.");
        Assert.True(Pixels(run.Styles["#theme-choices height"]) <= 48, "The choices wrap: " + run.Styles["#theme-choices height"] + " tall.");
        Assert.Equal(3, run.Dom.Split("role=\"radio\" data-theme-choice=").Length - 1);
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void About_says_the_version_the_host_sends_and_where_TranslationPortal_keeps_its_files(int width, int height)
    {
        using var app = new AppRig();
        app.PageLoaded();

        var run = RunAtCssViewport(width, height, [
            .. app.Sent.Select(Deliver), Click(General), Reveal("about-notices"),
            NoHorizontalOverflow(),
            ControlsFit(".about-card", "button"),
            FitsWithoutClipping("#about-title"),
        ]);

        Assert.Equal("Version " + AboutIntents.Version, run.TextOf("about-version"));
        Assert.Equal(
            @"Your settings, cloud key and downloaded models are kept in %LOCALAPPDATA%\TranslationPortal. Nothing said in a call is ever written to a file.",
            run.TextOf("about-storage"));
        Assert.Equal(["How it works", "Set up a call app", "Open data folder", "Third-party notices"],
            new[] { "about-how-it-works", "about-call-app", "about-data-folder", "about-notices" }.Select(run.TextOf));
        // The page holds no version of its own: only what the host sent.
        var page = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "Page");
        Assert.DoesNotContain(AboutIntents.Version, File.ReadAllText(Path.Combine(page, "about.js")), StringComparison.Ordinal);
        Assert.DoesNotContain(AboutIntents.Version, File.ReadAllText(Path.Combine(page, "index.html")), StringComparison.Ordinal);
    }

    [Fact]
    public void Set_up_a_call_app_opens_Audio_on_the_call_app_card()
    {
        using var app = new AppRig();
        app.PageLoaded();

        var run = Run([.. app.Sent.Select(Deliver), Click(General), Click("about-call-app")]);

        Assert.False(run.IsHidden("audio-devices-view"));
        Assert.True(run.IsHidden("general-view"));
        Assert.Equal("call-app-title", run.FocusedId);
        Assert.Empty(ParsedIntents(run));
    }

    [Fact]
    public void Each_open_names_only_its_target_and_a_refusal_stays_on_the_card()
    {
        using var app = new AppRig();
        app.PageLoaded();
        PageStep[] clicks = [.. app.Sent.Select(Deliver), Click(General), Click("about-how-it-works"), Click("about-data-folder"), Click("about-notices")];

        var asked = ParsedIntents(Run(clicks));

        Assert.Equal(
            [AboutIntents.HowItWorks, AboutIntents.DataFolder, AboutIntents.ThirdPartyNotices],
            asked.Select(intent => (string?)intent["arguments"]!["target"]));
        Assert.All(asked, intent => Assert.Equal(AboutIntents.OpenName, (string?)intent["name"]));
        Assert.All(asked, intent => Assert.Single(intent["arguments"]!.AsObject()));

        var at = app.Sent.Count;
        app.PageSays(asked[0].ToJsonString());
        app.Settle();
        var refused = Run([.. clicks, .. app.Sent.Skip(at).Select(Deliver)]);

        Assert.False(refused.IsHidden("about-feedback"));
        Assert.Equal("README.txt is not in the app folder.", refused.TextOf("about-feedback-text"));
        Assert.Contains("is-error", refused.Dom.Split("id=\"about-feedback\"")[0].Split('<')[^1], StringComparison.Ordinal);
        Assert.True(refused.IsHidden("file-feedback"));
    }

    [Fact]
    public void This_pcs_settings_come_before_About_and_the_start_choice_is_in_view_unscrolled()
    {
        using var app = new AppRig();
        app.PageLoaded();

        var places = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click(General)], "", page => page.Evaluate<Dictionary<string, double>>("""
            (() => {
              const box = selector => document.querySelector(selector).getBoundingClientRect();
              const shown = box('#general-page');
              return {
                pageTop: Math.max(shown.top, 0), pageBottom: Math.min(shown.bottom, innerHeight), scrolled: document.getElementById('general-page').scrollTop,
                startTop: box('.start-mode-row').top, startBottom: box('.start-mode-row').bottom,
                onThisPcBottom: box('.on-this-pc-card').bottom, aboutTop: box('.about-card').top,
              };
            })()
            """));

        Assert.Equal(0, places["scrolled"]);
        Assert.True(places["startTop"] >= places["pageTop"] && places["startBottom"] <= places["pageBottom"],
            $"When TranslationPortal starts lies at {places["startTop"]}-{places["startBottom"]}, outside the page's {places["pageTop"]}-{places["pageBottom"]}.");
        Assert.True(places["aboutTop"] >= places["onThisPcBottom"], $"About starts at {places["aboutTop"]}, above the end of On this PC at {places["onThisPcBottom"]}.");
    }
}
