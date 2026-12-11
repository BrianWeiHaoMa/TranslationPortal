using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A direction whose governing profile holds a language the selected engine lacks is named by that language, and by the
/// engine that offers it, with what resumes it (G4, G21, G25): each route names only the languages it needs of its own
/// profile, the engine named is one the view lists offering them, and with none offering them the words send the user to
/// another profile. Through the composed app as the page receives it.
/// </summary>
public sealed class LanguageLackWordsTests
{
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    // Gemini offers all ten and is ready; the local engine, selected, offers three; every device and the call app present.
    private static AppRig UnderTheLocalEngine()
    {
        var app = new AppRig();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.Gemini.SetReady(true);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.ChooseCallApp(CallApp).IsSaved);
        app.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName, format: new AudioFormat(CapturedBlock.SampleRate, 1));
        return app;
    }

    private static string Profile(AppRig app, string name, Language user, Language call)
    {
        var created = app.Settings.CreateProfile(name, user, call, "");
        Assert.True(created.IsSaved);
        return created.ProfileId!;
    }

    private static JsonObject LanguageItem(JsonNode? setback) =>
        setback!["items"]!.AsArray().Single(item => (string?)item!["lack"] == "engine-language")!.AsObject();

    private static string KoreanOfferedBy(string? engine) =>
        new JsonObject { ["languages"] = new JsonArray(new JsonObject { ["id"] = "ko", ["label"] = "Korean" }), ["offeredBy"] = engine }.ToJsonString();

    private static string Words(JsonObject item) => (string?)item["says"] + " " + (string?)item["remedy"];

    // The engine the words name is one the view lists as offering every language the route lacks, and the one they select.
    private static void NamesAnEngineOffering(AppRig app, JsonObject item, params string[] lacking)
    {
        var offeredBy = (string?)item["offeredBy"];
        var engine = app.View["engineLanguages"]!.AsArray().Single(engine => (string?)engine!["name"] == offeredBy)!;
        Assert.NotEqual((string?)app.View["engine"]!["name"], offeredBy);
        Assert.All(lacking, code => Assert.Contains(code, engine["languages"]!.AsArray().Select(language => (string?)language)));
        Assert.Contains($"Select {(string?)engine["label"]} in Engines", (string?)item["remedy"], StringComparison.Ordinal);
    }

    [Fact]
    public void A_Korean_and_English_profile_has_Translating_and_Incoming_name_Korean_alone_and_Gemini()
    {
        using var app = UnderTheLocalEngine();
        Assert.True(app.Settings.SelectProfile(Profile(app, "Seoul friends", Language.Korean, Language.English)).IsSaved);
        app.PageLoaded();

        Assert.False((bool)app.PageAsks("translating", 901)["accepted"]!);
        Assert.False((bool)app.PageAsksIncoming("on", 902)["accepted"]!);

        foreach (var item in new[] { LanguageItem(app.View["outgoing"]!["setback"]), LanguageItem(app.View["incoming"]!["setback"]) })
        {
            Assert.Equal("Local engine does not offer Korean.", (string?)item["says"]);
            Assert.Equal("Select Gemini in Engines, which offers it, or choose another profile in Profiles.", (string?)item["remedy"]);
            Assert.DoesNotContain("English", Words(item), StringComparison.Ordinal);
            NamesAnEngineOffering(app, item, "ko");
        }

        var lacks = app.View["languageLacks"]!;
        Assert.Equal(KoreanOfferedBy("gemini"), lacks["outgoing"]!.ToJsonString());
        Assert.Equal(KoreanOfferedBy("gemini"), lacks["incoming"]!.ToJsonString());
        Assert.Null(lacks["listening"]);
    }

    [Fact]
    public void A_Korean_and_Spanish_profile_names_each_language_once()
    {
        using var app = UnderTheLocalEngine();
        Assert.True(app.Settings.SelectProfile(Profile(app, "Two lacking", Language.Korean, Language.Spanish)).IsSaved);
        app.PageLoaded();

        Assert.False((bool)app.PageAsks("translating", 901)["accepted"]!);
        var item = LanguageItem(app.View["outgoing"]!["setback"]);
        Assert.Equal("Local engine does not offer Korean and Spanish.", (string?)item["says"]);
        Assert.Equal("Select Gemini in Engines, which offers them, or choose another profile in Profiles.", (string?)item["remedy"]);
        NamesAnEngineOffering(app, item, "ko", "es");
    }

    [Fact]
    public void Incomings_own_Korean_profile_is_named_for_Incoming_alone_and_Listening_needing_English_lacks_nothing()
    {
        using var app = UnderTheLocalEngine();
        Assert.True(app.Settings.SelectProfile(Profile(app, "Japanese out", Language.Japanese, Language.English)).IsSaved);
        Assert.True(app.Settings.SelectIncomingProfile(Profile(app, "Korean in", Language.Korean, Language.English)).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.PageLoaded();

        Assert.DoesNotContain("engine-language", app.View["outgoing"]!["translatingLacks"]!.AsArray().Select(lack => (string?)lack));
        Assert.Null(app.View["languageLacks"]!["outgoing"]);
        Assert.DoesNotContain("engine-language", app.View["incoming"]!["listeningLacks"]!.AsArray().Select(lack => (string?)lack));
        Assert.Null(app.View["languageLacks"]!["listening"]);
        Assert.DoesNotContain("not offer", app.View["incoming"]!["listeningBlocked"]?.ToJsonString() ?? "", StringComparison.Ordinal);

        Assert.False((bool)app.PageAsksIncoming("on", 901)["accepted"]!);
        var item = LanguageItem(app.View["incoming"]!["setback"]);
        Assert.Equal("Local engine does not offer Korean.", (string?)item["says"]);
        NamesAnEngineOffering(app, item, "ko");
        Assert.True((bool)app.PageAsks("translating", 902)["accepted"]!);
    }

    [Fact]
    public void Incomings_own_profile_with_Korean_as_the_calls_language_has_Listening_name_Korean()
    {
        using var app = UnderTheLocalEngine();
        Assert.True(app.Settings.SelectProfile(Profile(app, "Japanese out", Language.Japanese, Language.English)).IsSaved);
        Assert.True(app.Settings.SelectIncomingProfile(Profile(app, "Korean call", Language.English, Language.Korean)).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.PageLoaded();

        var item = LanguageItem(app.View["incoming"]!["listeningBlocked"]);
        Assert.Equal("Local engine does not offer Korean.", (string?)item["says"]);
        NamesAnEngineOffering(app, item, "ko");
        Assert.Equal(KoreanOfferedBy("gemini"), app.View["languageLacks"]!["listening"]!.ToJsonString());
    }

    [Fact]
    public void With_no_engine_offering_the_language_the_words_still_name_it_and_send_the_user_to_another_profile()
    {
        using var app = UnderTheLocalEngine();
        Assert.True(app.Settings.SelectProfile(Profile(app, "Seoul friends", Language.Korean, Language.English)).IsSaved);
        app.Gemini.SetLanguages([Language.English, Language.Japanese, Language.MandarinChinese]);
        app.PageLoaded();

        Assert.False((bool)app.PageAsks("translating", 901)["accepted"]!);
        var item = LanguageItem(app.View["outgoing"]!["setback"]);
        Assert.Equal("Local engine does not offer Korean, and no other engine does.", (string?)item["says"]);
        Assert.Equal("Choose another profile in Profiles.", (string?)item["remedy"]);
        Assert.Null((string?)item["offeredBy"]);
        Assert.DoesNotContain("Gemini", Words(item), StringComparison.Ordinal);
        Assert.Equal(KoreanOfferedBy(null), app.View["languageLacks"]!["outgoing"]!.ToJsonString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Selecting_the_local_engine_mid_call_names_Korean_and_Gemini_and_what_returns_is_named_once_the_lack_ends(bool backToGemini)
    {
        using var app = UnderTheLocalEngine();
        var korean = Profile(app, "Seoul friends", Language.Korean, Language.English);
        var japanese = Profile(app, "Tokyo friends", Language.Japanese, Language.English);
        Assert.True(app.Settings.SelectProfile(korean).IsSaved);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.PageLoaded();
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        Assert.True((bool)app.PageAsks("translating", 901)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 902)["accepted"]!);
        app.WaitForView(view => (bool)view["incoming"]!["on"]!);

        app.PageChoosesEngine(EngineName.Local, id: 903);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "local" && (string?)view["outgoing"]!["mode"] == "off");
        app.Settle();
        Assert.False((bool)app.View["incoming"]!["on"]!);
        foreach (var item in new[] { LanguageItem(app.View["outgoing"]!["setback"]), LanguageItem(app.View["incoming"]!["setback"]) })
        {
            Assert.True((bool)item["missing"]!);
            Assert.Equal("Local engine does not offer Korean.", (string?)item["says"]);
            NamesAnEngineOffering(app, item, "ko");
        }

        if (backToGemini)
        {
            app.PageChoosesEngine(EngineName.Gemini, id: 904);
            app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        }
        else
        {
            Assert.True((bool)app.PageAsks(904, "select-profile", new JsonObject { ["id"] = japanese })["accepted"]!);
        }

        app.Settle();
        var returned = backToGemini
            ? "Gemini offers Korean and English, the languages of Seoul friends."
            : "Local engine offers Japanese and English, the languages of Tokyo friends.";
        foreach (var item in new[] { LanguageItem(app.View["outgoing"]!["setback"]), LanguageItem(app.View["incoming"]!["setback"]) })
        {
            Assert.False((bool)item["missing"]!);
            Assert.Equal(returned, (string?)item["says"]);
            Assert.DoesNotContain("both of the profile's languages", Words(item), StringComparison.Ordinal);
        }
    }
}
