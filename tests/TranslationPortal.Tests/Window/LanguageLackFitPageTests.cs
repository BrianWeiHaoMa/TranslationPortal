using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Where Session, the headphone test and Voices say the selected engine lacks a profile's language, they name it (G21,
/// G29, G7): Session's Engine row and both status boxes name the language, whole or cut with an ellipsis and their whole
/// text on hover, and move no control as the lack comes and goes; the test's reason and Voices' Used now name the
/// language and the engine as the banner does. Through the composed app and the shipped page, real pointer and keys.
/// </summary>
public sealed class LanguageLackFitPageTests
{
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    // Each visible control in Session's side cards, by its place in its card: a banner above the cards (Listening's) comes
    // and goes with the lack and moves the cards whole, which is not the words' doing. Unset key reminders are left out:
    // they give way to Clear while any banner shows above Session, a lack's banner among them.
    private const string SideControls = """
        [...document.querySelectorAll('.side button, .side input, .side select')].filter((each) => each.checkVisibility() && !each.matches('.key-unset'))
          .map((each) => { const box = each.getBoundingClientRect(); const card = each.closest('.side-card').getBoundingClientRect();
            return (each.id || each.className) + '@' + Math.round(box.left - card.left) + ',' + Math.round(box.top - card.top); })
        """;

    // The local engine selected, Gemini (ready) offering all ten; Brazilian Portuguese lacked by the outgoing profile and,
    // as its call language, by Incoming's own profile while Listening is on.
    private static AppRig BrazilianPortugueseLacking(TextSize size = TextSize.Standard)
    {
        var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.Gemini.SetReady(true);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseTextSize(size).IsSaved);
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        var outgoing = app.Settings.CreateProfile("São Paulo friends", Language.BrazilianPortuguese, Language.English, "");
        Assert.True(app.Settings.SelectProfile(outgoing.ProfileId!).IsSaved);
        var incoming = app.Settings.CreateProfile("São Paulo call", Language.English, Language.BrazilianPortuguese, "");
        Assert.True(app.Settings.SelectIncomingProfile(incoming.ProfileId!).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.Settle();
        app.PageLoaded();
        return app;
    }

    [Theory]
    [InlineData(776, 468, TextSize.Standard)]
    [InlineData(819, 512, TextSize.Larger)]
    public void Sessions_row_and_boxes_name_the_language_fit_and_move_no_control_as_the_lack_comes_and_goes(int width, int height, TextSize size)
    {
        using var app = BrazilianPortugueseLacking(size);

        var seen = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var words = page.Evaluate<string[]>("""
                ['setup-engine-state', 'session-outgoing-speak-title', 'incoming-summary-activity']
                  .map((id) => document.getElementById(id)).map((each) => each.textContent + ' | ' + each.title)
                """);
            var fit = page.Evaluate<string[]>(LanguageNamesPageTests.Fit + "(true)");
            var lacking = page.Evaluate<string[]>(SideControls);
            var before = app.Sent.Count;
            app.PageChoosesEngine(EngineName.Gemini, id: 901);
            app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
            app.Settle();
            foreach (var message in app.Sent.Skip(before))
            {
                page.Deliver(message);
            }

            var served = page.Evaluate<string[]>(SideControls);
            var titles = page.Evaluate<string[]>("['session-outgoing-speak-title', 'incoming-summary-activity'].map((id) => document.getElementById(id).textContent)");
            return (words, fit, lacking, served, titles);
        });

        Assert.Equal("Local engine lacks Brazilian Portuguese · Gemini offers it", seen.words[0].Split(" | ")[0]);
        Assert.StartsWith("Local engine lacks Brazilian Portuguese | ", seen.words[1], StringComparison.Ordinal);
        Assert.StartsWith("Listening: Local engine lacks Brazilian Portuguese | ", seen.words[2], StringComparison.Ordinal);
        Assert.Contains("Listening: Local engine lacks Brazilian Portuguese", seen.words[2].Split(" | ")[1], StringComparison.Ordinal);
        Assert.True(int.Parse(seen.fit[0], System.Globalization.CultureInfo.InvariantCulture) >= 3, "measured " + seen.fit[0]);
        Assert.Empty(seen.fit[1..]);
        Assert.True(!seen.titles.Any(title => title.Contains("lacks", StringComparison.Ordinal)), string.Join(" / ", seen.titles));
        Assert.Equal(seen.lacking, seen.served);
    }

    [Fact]
    public void The_tests_reason_says_the_engine_lacks_Korean()
    {
        using var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var created = app.Settings.CreateProfile("Seoul friends", Language.Korean, Language.English, "");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.PageLoaded();
        Assert.Contains("engine-language", app.View["headphoneTest"]!["lacks"]!.AsArray().Select(lack => (string?)lack));

        var reasons = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver),
            Deliver(Entry())], "", page => page.Evaluate<string>("document.getElementById('headphone-test-switch').title"));
        var empty = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page => page.TextOf("start-headphone-test-reason"));

        Assert.Equal("Test needs: Local engine lacks Korean", reasons);
        Assert.Equal("Test needs: Local engine lacks Korean", empty);
    }

    [Fact]
    public void Voices_Used_now_names_the_language_and_the_engine_as_the_banner_does()
    {
        using var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.Gemini.SetReady(true);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var created = app.Settings.CreateProfile("Seoul calls", Language.English, Language.Korean, "");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.PageLoaded();
        Assert.False((bool)app.PageAsks("translating", 901)["accepted"]!);

        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var banner = page.Evaluate<string>("document.querySelector('#refusal [data-lack=\"engine-language\"] .says')?.textContent ?? ''");
            page.ClickId("nav-voices");
            return (banner, Used: page.TextOf("voices-used-outgoing"));
        });

        Assert.Equal("Local engine does not offer Korean.", seen.banner);
        Assert.Equal("Korean · not offered by Local engine", seen.Used);
    }

    private static string Entry() => WindowMessages.Entry(new TranscriptEntry(
        1, 4, Direction.Outgoing, "こんにちは", "Hello", UtteranceOutcome.Voiced, null,
        TimeSpan.FromMilliseconds(1500), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English));
}
