using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HotkeysPage;
using static TranslationPortal.Tests.Support.VoicesPage;

namespace TranslationPortal.Tests.Window;

public sealed class SetbackHostTests
{
    [Fact]
    public void An_identical_outgoing_hotkey_refusal_and_a_recurring_loss_each_get_a_new_occurrence()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        app.PageLoaded();
        microphone.Remove();

        app.Tap(KeyboardKey.F9);
        var first = Setback(app, "outgoing");
        Assert.Equal("translating", (string?)first["mode"]);
        Assert.True((bool)first["refused"]!);
        var firstItem = Item(first, "microphone", missing: true);
        Assert.Contains("in Audio", (string?)firstItem["remedy"], StringComparison.Ordinal);

        app.Tap(KeyboardKey.F9);
        var repeated = Setback(app, "outgoing");
        Assert.True(JsonNode.DeepEquals(first["items"], repeated["items"]));
        Assert.NotEqual(Occurrence(first), Occurrence(repeated));

        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.25).IsSaved);
        Assert.Equal(Occurrence(repeated), Occurrence(Setback(app, "outgoing")));
        var sentBeforeReload = app.ViewsSent.Count;
        app.PageFails();
        app.PageLoaded();
        Assert.Equal(Occurrence(repeated), Occurrence(Setback(app, "outgoing")));
        Assert.True(app.ViewsSent.Count > sentBeforeReload);

        microphone.Return();
        var restored = Setback(app, "outgoing");
        Assert.Equal(Occurrence(repeated), Occurrence(restored));
        Assert.Equal("Your microphone was missing; it is there now.", (string?)Item(restored, "microphone", missing: false)["says"]);

        microphone.Remove();
        var missingAgain = Setback(app, "outgoing");
        Item(missingAgain, "microphone", missing: true);
        Assert.NotEqual(Occurrence(restored), Occurrence(missingAgain));
    }

    [Fact]
    public void A_missing_virtual_microphone_keeps_its_install_link()
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Tap(KeyboardKey.F9);

        var cable = Item(Setback(app, "outgoing"), "virtual-microphone", missing: true);
        var address = (string)cable["address"]!;
        Assert.Equal("https://vb-audio.com/Cable/", address);
        Assert.Contains(address, (string?)cable["remedy"], StringComparison.Ordinal);
    }

    [Fact]
    public void Incoming_reports_live_rows_and_gives_each_identical_hotkey_refusal_an_occurrence()
    {
        using var app = new AppRig(beforeStart: rig =>
        {
            Assert.True(rig.Settings.AssignHotkey(HotkeyAction.Incoming, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
            Assert.True(rig.Settings.SetListening(true).IsSaved);
        });
        app.MakeEverythingPresent();
        app.PageLoaded();

        app.Tap(KeyboardKey.F7);
        var first = Setback(app, "incoming");
        var callApp = Item(first, "call-app-not-chosen", missing: true);
        Assert.Equal("Choose a running call app in Settings → Incoming.", (string?)callApp["remedy"]);
        Item(app.View["incoming"]!["listeningBlocked"]!, "call-app-not-chosen", missing: true);

        app.Tap(KeyboardKey.F7);
        var repeated = Setback(app, "incoming");
        Assert.True(JsonNode.DeepEquals(first["items"], repeated["items"]));
        Assert.NotEqual(Occurrence(first), Occurrence(repeated));

        app.MakeHeadphonesPresent();
        var stillBlocked = Setback(app, "incoming");
        Assert.Equal(Occurrence(repeated), Occurrence(stillBlocked));
        Item(stillBlocked, "call-app-not-chosen", missing: true);
        Assert.Equal("Your headphones were missing; they are there now.", (string?)Item(stillBlocked, "headphones", missing: false)["says"]);
    }

    [Fact]
    public void Headphone_test_refusals_recur_and_restored_headphones_are_described_as_restored()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();

        Assert.False(Accepted(Ask(app, "start-headphone-test", id: 1)));
        var first = Setback(app, "headphoneTest");
        Item(first, "headphones", missing: true);
        Assert.False(Accepted(Ask(app, "start-headphone-test", id: 2)));
        var repeated = Setback(app, "headphoneTest");
        Assert.NotEqual(Occurrence(first), Occurrence(repeated));

        var headphones = app.MakeHeadphonesPresent();
        var restored = Setback(app, "headphoneTest");
        Assert.Equal(Occurrence(repeated), Occurrence(restored));
        Assert.Equal("Your headphones were missing; they are there now.", (string?)Item(restored, "headphones", missing: false)["says"]);

        headphones.Remove();
        var missingAgain = Setback(app, "headphoneTest");
        Item(missingAgain, "headphones", missing: true);
        Assert.NotEqual(Occurrence(restored), Occurrence(missingAgain));
    }

    [Theory]
    [InlineData("local", "models are not downloaded")]
    [InlineData("gemini", "no API key is stored")]
    public void Voice_setbacks_combine_historical_and_current_prerequisites_of_the_sampled_engine(string engine, string engineProblem)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var sampledEngine = app.Local;
        if (engine == "gemini")
        {
            app.Gemini.SetReady(true);
            app.PageChoosesEngine(EngineName.Gemini, id: 1);
            WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
            sampledEngine = app.Gemini;
        }

        var voice = (string)Voices(app)["languages"]!.AsArray().Single(row => (string?)row!["language"] == "en")!["voices"]![0]!;
        Assert.False(Accepted(Sample(app, engine, "en", voice, id: 2)));
        var first = Setback(app, "voices");
        Item(first, "headphones", missing: true);
        Assert.False(Accepted(Sample(app, engine, "en", voice, id: 3)));
        var repeated = Setback(app, "voices");
        Assert.NotEqual(Occurrence(first), Occurrence(repeated));

        app.MakeHeadphonesPresent();
        var restored = Setback(app, "voices");
        Assert.Equal(Occurrence(repeated), Occurrence(restored));
        Assert.Equal("Your headphones were missing; they are there now.", (string?)Item(restored, "headphones", missing: false)["says"]);

        sampledEngine.SetReady(false);
        var engineMissing = Setback(app, "voices");
        Assert.Equal(engine, (string?)Voices(app)["engine"]);
        Item(engineMissing, "headphones", missing: false);
        var engineItem = Item(engineMissing, "engine-not-ready", missing: true);
        Assert.Contains(engineProblem, (string?)engineItem["says"], StringComparison.Ordinal);
        Assert.Contains("in Engines", (string?)engineItem["remedy"], StringComparison.Ordinal);
        Assert.NotEqual(Occurrence(restored), Occurrence(engineMissing));
    }

    [Fact]
    public void Voice_synthesis_failure_is_an_explanation_without_a_prerequisite_key_even_when_another_item_goes_missing()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();

        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-1", id: 1)));
        const string failure = "The voice model stopped with an error.";
        app.Steps.FailStep<SynthesizeGiven>(FailureCause.EngineError, failure);
        var setback = Setback(app, "voices");
        var reason = Assert.IsType<JsonObject>(Assert.Single(setback["items"]!.AsArray()));
        Assert.Equal(failure, (string?)reason["says"]);
        Assert.Equal("Try the sample again.", (string?)reason["remedy"]);
        Assert.False(reason.ContainsKey("lack"));

        headphones.Remove();
        var unready = Setback(app, "voices");
        Item(unready, "headphones", missing: true);
        Assert.Contains(unready["items"]!.AsArray(), row => JsonNode.DeepEquals(row, reason));
        Assert.NotEqual(Occurrence(setback), Occurrence(unready));
    }

    private static JsonObject Setback(AppRig app, string route)
    {
        app.Settle();
        return Assert.IsType<JsonObject>(app.View[route]!["setback"]);
    }

    private static long Occurrence(JsonNode setback) => Assert.IsAssignableFrom<JsonValue>(setback["occurrence"]).GetValue<long>();

    private static JsonNode Item(JsonNode setback, string lack, bool missing)
    {
        var item = Assert.Single(setback["items"]!.AsArray(), item => (string?)item!["lack"] == lack)!;
        Assert.Equal(missing, Assert.IsAssignableFrom<JsonValue>(item["missing"]).GetValue<bool>());
        return item;
    }
}
