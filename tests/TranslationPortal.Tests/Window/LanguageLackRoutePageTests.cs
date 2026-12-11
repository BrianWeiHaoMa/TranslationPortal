using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A language the selected engine lacks leads to the engine offering it (G21, "what the user does to resume"): Session's
/// Engine row and a banner's act each open Engines with the focus on the control that selects that engine, inside the
/// viewport, and on Engines the act focuses it in place; pressing it selects the engine and the lack is gone. With that
/// engine not ready, the landing is its key field. Real pointer and keys, through the composed app and the shipped page.
/// </summary>
public sealed class LanguageLackRoutePageTests
{
    private const long Total = 4 * 1024 * 1024;
    private static readonly string LocalReady = WindowMessages.LocalModels(new LocalModelsState(true, true, Total, null, null), removing: false);
    private static readonly string KeyStored = EngineMessages.CloudKey(EngineName.Gemini, GeminiKeyStatus.Saved("synthetic-route-key-R7Q2", true), false, null);
    private static readonly string NoKey = EngineMessages.CloudKey(EngineName.Gemini, default, false, null);

    private const string InSight = """
        (() => { const box = document.activeElement.getBoundingClientRect();
          return box.width > 0 && box.top >= 0 && box.left >= 0 && box.bottom <= innerHeight && box.right <= innerWidth; })()
        """;

    // The banner's act for the lack, given an id so a real pointer can find it.
    private const string MarkBannerAct = """
        (() => { const acts = [...document.querySelectorAll('#setbacks button[data-fix-lack="engine-language"]')]
          .filter((act) => act.checkVisibility());
          if (acts.length !== 1) return 'acts: ' + acts.length;
          acts[0].id = 'language-lack-act';
          return acts[0].textContent; })()
        """;

    // The local engine selected, a Korean and English profile governing, Translating refused; Gemini offers Korean.
    private static (AppRig App, PageStep[] Steps) Refused(bool geminiReady = true, bool withEntry = false)
    {
        var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.Gemini.SetReady(geminiReady);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var created = app.Settings.CreateProfile("Seoul friends", Language.Korean, Language.English, "");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.PageLoaded();
        Assert.False((bool)app.PageAsks("translating", 901)["accepted"]!);
        PageStep[] entry = withEntry
            ? [Deliver(WindowMessages.Entry(new TranscriptEntry(1, 4, Direction.Outgoing, "こんにちは", "Hello", UtteranceOutcome.Voiced, null,
                TimeSpan.FromMilliseconds(1500), RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English)))]
            : [];
        return (app, [.. app.Sent.Select(Deliver), Deliver(geminiReady ? KeyStored : NoKey), Deliver(LocalReady), .. entry, Deliver(app.View.ToJsonString())]);
    }

    // The page's intents handed to the app, and everything the app then sent handed to the page.
    private static void Answer(AppRig app, PointerSession page)
    {
        var before = app.Sent.Count;
        foreach (var intent in page.Intents())
        {
            app.PageSays(intent);
        }

        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        app.Settle();
        foreach (var message in app.Sent.Skip(before))
        {
            page.Deliver(message);
        }
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(776, 468)]
    public void The_Engine_row_opens_Engines_on_Geminis_Select_and_pressing_it_ends_the_lack(int width, int height)
    {
        var (app, steps) = Refused();
        using (app)
        {
            var seen = OperateAtCssViewport(width, height, steps, "", page =>
            {
                var row = page.TextOf("setup-engine-state");
                var button = page.TextOf("setup-engine");
                page.ClickId("setup-engine");
                var landed = (View: page.Evaluate<string>("shownViewName()"), Focus: page.Evaluate<string>("document.activeElement?.id ?? ''"),
                    InSight: page.Evaluate<bool>(InSight));
                page.KeyWithText("Enter", 0x0D, "\r");
                Answer(app, page);
                return (row, button, landed, Row: page.Evaluate<string>("(state => state?.checkVisibility() ? state.textContent : '')(document.getElementById('setup-engine-state'))"),
                    Banner: page.Evaluate<int>("[...document.querySelectorAll('#setbacks [data-lack=\"engine-language\"] .remedy')].filter((each) => each.checkVisibility()).length"));
            });

            Assert.Equal("Local engine lacks Korean · Gemini offers it", seen.row);
            Assert.Equal("Engines", seen.button);
            Assert.Equal(("engines-view", "select-gemini", true), seen.landed);
            Assert.Equal("gemini", (string?)app.View["engine"]!["name"]);
            Assert.Null(app.View["languageLacks"]!["outgoing"]);
            Assert.DoesNotContain("engine-language", app.View["outgoing"]!["translatingLacks"]!.AsArray().Select(lack => (string?)lack));
            Assert.DoesNotContain("lacks Korean", seen.Row, StringComparison.Ordinal);
            Assert.Equal(0, seen.Banner);
        }
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(776, 468)]
    public void Sessions_banner_opens_Engines_on_Geminis_Select_and_on_Engines_the_act_focuses_it_in_place(int width, int height)
    {
        var (app, steps) = Refused(withEntry: true);
        using (app)
        {
            var seen = OperateAtCssViewport(width, height, steps, "", page =>
            {
                var says = page.Evaluate<string>("document.querySelector('#setbacks [data-lack=\"engine-language\"]')?.textContent ?? ''");
                var act = page.Evaluate<string>(MarkBannerAct);
                page.ClickId("language-lack-act");
                var fromSession = (View: page.Evaluate<string>("shownViewName()"), Focus: page.Evaluate<string>("document.activeElement?.id ?? ''"),
                    InSight: page.Evaluate<bool>(InSight));
                page.ClickId("engines-title");
                var onEngines = page.Evaluate<string>(MarkBannerAct);
                page.ClickId("language-lack-act");
                var inPlace = (View: page.Evaluate<string>("shownViewName()"), Focus: page.Evaluate<string>("document.activeElement?.id ?? ''"),
                    InSight: page.Evaluate<bool>(InSight));
                page.ClickId("select-gemini");
                Answer(app, page);
                return (says, act, fromSession, onEngines, inPlace,
                    Missing: page.Evaluate<int>("[...document.querySelectorAll('#setbacks .lack .remedy')].filter((each) => each.checkVisibility()).length"));
            });

            Assert.Contains("Local engine does not offer Korean.", seen.says, StringComparison.Ordinal);
            Assert.Contains("Select Gemini in Engines, which offers it", seen.says, StringComparison.Ordinal);
            Assert.Equal("Open Engines", seen.act);
            Assert.Equal(("engines-view", "select-gemini", true), seen.fromSession);
            Assert.Equal("Go to fix", seen.onEngines);
            Assert.Equal(("engines-view", "select-gemini", true), seen.inPlace);
            Assert.Equal("gemini", (string?)app.View["engine"]!["name"]);
            Assert.Equal(0, seen.Missing);
        }
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(776, 468)]
    public void With_Gemini_not_ready_the_act_lands_on_its_key_field_with_its_not_ready_words(int width, int height)
    {
        var (app, steps) = Refused(geminiReady: false, withEntry: true);
        using (app)
        {
            var seen = OperateAtCssViewport(width, height, steps, "", page =>
            {
                page.Evaluate<string>(MarkBannerAct);
                page.ClickId("language-lack-act");
                return (View: page.Evaluate<string>("shownViewName()"), Focus: page.Evaluate<string>("document.activeElement?.id ?? ''"),
                    InSight: page.Evaluate<bool>(InSight), Status: page.TextOf("gemini-key-status"), Intents: page.Intents());
            });

            Assert.Equal(("engines-view", "gemini-key", true), (seen.View, seen.Focus, seen.InSight));
            Assert.Equal("No API key stored.", seen.Status);
            Assert.Empty(seen.Intents);
        }
    }

    [Fact]
    public void With_no_engine_offering_the_language_the_act_leads_to_the_governing_profiles_Edit()
    {
        var (app, _) = Refused();
        using (app)
        {
            app.Gemini.SetLanguages([Language.English, Language.Japanese, Language.MandarinChinese]);
            Assert.False((bool)app.PageAsks("translating", 902)["accepted"]!);
            app.WaitForView(view => view["languageLacks"]!["outgoing"] is { } lack && lack["offeredBy"] is null);
            PageStep[] steps = [.. app.Sent.Select(Deliver), Deliver(KeyStored), Deliver(LocalReady), Deliver(app.View.ToJsonString())];
            var seen = OperateAtCssViewport(1280, 800, steps, "", page =>
            {
                var row = page.TextOf("setup-engine-state");
                page.ClickId("setup-engine");
                return (row, View: page.Evaluate<string>("shownViewName()"), Focus: page.Evaluate<string>("document.activeElement?.id ?? ''"));
            });

            Assert.Equal("Local engine lacks Korean", seen.row);
            Assert.Equal(("profiles-view", "edit-profile-" + app.Settings.Current.Profiles.FindIndex(profile => profile.Id == app.Settings.Current.SelectedProfileId)), (seen.View, seen.Focus));
        }
    }
}
