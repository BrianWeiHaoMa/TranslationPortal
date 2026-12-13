using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.VoicesPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A profile holding a language only the cloud engine offers, governing under the local engine (G4, P3, R6): it is saved
/// and shown, every step of the window completes around it, its directions are refused as the one language lack
/// (G21, G25, G29), and nothing in that language reaches the local engine.
/// </summary>
public sealed class KoreanUnderLocalEngineTests
{
    private static AppRig KoreanAndEnglishUnderTheLocalEngine()
    {
        var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.Gemini.SetReady(true);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        var created = app.PageAsks(901, "create-profile", new JsonObject
        {
            ["name"] = "Seoul friends",
            ["userLanguage"] = "ko",
            ["callLanguage"] = "en",
            ["context"] = "",
        });
        Assert.True((bool)created["accepted"]!, (string?)created["reason"]);
        var korean = app.Settings.Current.Profiles.Single(profile => profile.Name == "Seoul friends");
        Assert.True((bool)app.PageAsks(902, "select-profile", new JsonObject { ["id"] = korean.Id })["accepted"]!);
        return app;
    }

    [Fact]
    public void The_profile_is_saved_and_the_view_names_every_language_some_engine_offers()
    {
        using var app = KoreanAndEnglishUnderTheLocalEngine();

        var profile = app.Settings.Current.SelectedProfile!;
        Assert.Equal((Language.Korean, Language.English), (profile.UserLanguage, profile.CallLanguage));
        Assert.Equal(profile.Id, app.Settings.Current.SelectedProfileId);
        Assert.Equal("local", (string?)app.View["engine"]!["name"]);
        var item = app.View["profiles"]!["items"]!.AsArray().Single(shown => (string?)shown!["id"] == profile.Id)!;
        Assert.Equal("ko", (string?)item["userLanguage"]);
        Assert.Equal("Korean → English", (string?)item["languagePair"]);

        var languages = app.View["profiles"]!["languages"]!.AsArray()
            .Select(language => ((string?)language!["id"], (string?)language["label"], (bool)language["offered"]!)).ToList();
        Assert.Equal(
            [
                ("en", "English", true), ("ja", "Japanese", true), ("zh", "Mandarin Chinese", true), ("ko", "Korean", false),
                ("es", "Spanish", false), ("pt", "Brazilian Portuguese", false), ("fr", "French", false), ("de", "German", false),
                ("ru", "Russian", false), ("it", "Italian", false), ("pl", "Polish", false), ("tr", "Turkish", false),
                ("vi", "Vietnamese", false), ("id", "Indonesian", false), ("nl", "Dutch", false), ("hi", "Hindi", false),
                ("yue", "Cantonese", false), ("fil", "Filipino", false),
            ],
            languages);
        var byEngine = app.View["engines"]!.AsArray()
            .ToDictionary(engine => (string)engine!["name"]!, engine => string.Join(" ", engine!["languages"]!.AsArray().Select(code => (string?)code)));
        Assert.Equal("en ja zh", byEngine["local"]);
        Assert.Equal("en ja zh ko es pt fr de ru it pl tr vi id nl hi yue fil", byEngine["gemini"]);
        Assert.Equal((string?)app.View["engine"]!["label"], (string?)app.View["engines"]![0]!["label"]);
    }

    [Fact]
    public void Voices_a_sample_an_edit_and_refused_directions_all_complete_and_nothing_in_Korean_reaches_the_engine()
    {
        using var app = KoreanAndEnglishUnderTheLocalEngine();
        var id = app.Settings.Current.SelectedProfileId!;

        Assert.Equal(["en", "ja", "zh"], Voices(app)["languages"]!.AsArray().Select(language => (string?)language!["language"]));
        Assert.False(Accepted(Sample(app, "local", "ko", "ko-voice-1", id: 903)));
        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-1", id: 904)));
        var sampled = app.Steps.EndSynthesize(new SynthesizedClip([0.25f, 0.25f], 24_000));
        Assert.Equal(Language.English, sampled.Language);

        var edited = app.PageAsks(905, "edit-profile", new JsonObject
        {
            ["id"] = id,
            ["name"] = "Seoul friends",
            ["userLanguage"] = "ko",
            ["callLanguage"] = "en",
            ["context"] = "Friends from Seoul.",
        });
        Assert.True((bool)edited["accepted"]!, (string?)edited["reason"]);
        Assert.Equal("Friends from Seoul.", app.Settings.Current.SelectedProfile!.Context);

        var translating = app.PageAsks("translating", 906);
        Assert.False((bool)translating["accepted"]!);
        Assert.Contains("engine-language", app.View["outgoing"]!["setback"]!["items"]!.AsArray().Select(lack => (string?)lack!["lack"]));
        Assert.Equal("off", (string?)app.View["outgoing"]!["mode"]);
        Assert.False((bool)app.PageAsks(907, "start-headphone-test")["accepted"]!);
        Assert.False((bool)app.PageAsksIncoming("on", 908)["accepted"]!);
        Assert.True((bool)app.PageAsks("pass-through", 909)["accepted"]!);
        app.Settle();

        Assert.DoesNotContain(Language.Korean, app.Steps.Given<RecognizeGiven>().Select(step => step.Language));
        Assert.Empty(app.Steps.Given<TranslateGiven>());
        Assert.All(app.Steps.Given<SynthesizeGiven>(), step => Assert.Equal(Language.English, step.Language));
    }

    [Theory]
    [InlineData(Language.Korean)]
    [InlineData(Language.Cantonese)]
    public void Listening_in_a_cloud_only_language_lacks_it_under_the_local_engine_and_runs_under_Gemini_offering_it(Language callLanguage)
    {
        using var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.Gemini.SetReady(true);
        app.MakeEverythingPresent();
        var created = app.Settings.CreateProfile("Abroad call", Language.English, callLanguage, "");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.PageLoaded();

        Assert.Contains("engine-language", ListeningLacks(app));

        app.PageChoosesEngine(EngineName.Gemini, id: 901);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        Assert.DoesNotContain("engine-language", ListeningLacks(app));
    }

    private static IEnumerable<string?> ListeningLacks(AppRig app) =>
        app.View["incoming"]!["listeningLacks"]!.AsArray().Select(lack => (string?)lack);
}
