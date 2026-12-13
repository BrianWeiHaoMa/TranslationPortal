using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class FreshGeminiRouteTests
{
    private const string OriginalContext = "ミカ goes by Captain M.";
    private const string Recognized = "ミカが来た。";
    private const string Translated = "Captain M is here.";
    private const string RecoveredTranslation = "The next speaker is here.";
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Period = TimeSpan.FromMilliseconds(100);

    [Fact]
    public void From_a_fresh_page_Gemini_voices_after_acknowledgment_recovers_after_failure_and_tests_in_headphones()
    {
        using var storage = new ScratchFolder();
        var settingsFile = storage.File(SettingsStore.FileName);
        using (var app = new AppRig(storage: storage, gemini: new ScriptedGeminiEngine(), withLocal: false))
        {
            var (microphone, headphones) = SetUpFromPage(app);
            var savedBeforeSpeech = File.ReadAllBytes(settingsFile);
            app.Tap(KeyboardKey.F9);
            Assert.Equal("translating", app.Mode);
            CaptureWithPause(app, microphone);

            var given = CompleteSpeech(app, Language.Japanese, Language.English, OriginalContext);
            Assert.Equal(8000, given.Samples.Length);
            Assert.InRange(given.Samples[800], 0.199f, 0.201f);
            Assert.Equal(0f, given.Samples[4000]);
            Assert.InRange(given.Samples[7200], 0.399f, 0.401f);
            app.Advance(Second);
            Assert.Empty(NonSilentCableSamples(app));
            AcknowledgeFromPage(app, 1, isTest: false);
            app.Advance(Second);
            Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
            var voiced = NonSilentCableSamples(app);
            Assert.Equal(19200, voiced.Length);
            Assert.InRange(voiced[voiced.Length / 2], 0.249f, 0.251f);

            AssertFailureAndRecovery(app, headphones, voiced.Length);
            AssertSpokenTest(app, headphones);
            AssertKeyRemoval(app, headphones);
            Assert.Equal(savedBeforeSpeech, File.ReadAllBytes(settingsFile));
        }

        using var reopened = new AppRig(storage: storage, gemini: new ScriptedGeminiEngine(), withLocal: false);
        reopened.PageLoaded();
        Assert.Equal("off", reopened.Mode);
        Assert.Equal("gemini", (string?)reopened.View["engine"]!["name"]);
        Assert.Equal("First profile", reopened.Settings.Current.SelectedProfile?.Name);
        Assert.Equal(OriginalContext, reopened.Settings.Current.SelectedProfile?.Context);
        Assert.Equal(AppRig.MicrophoneId, reopened.Settings.Current.Microphone?.Id);
        Assert.Equal("headphones-1", reopened.Settings.Current.Headphones?.Id);
        Assert.Contains("engine-not-ready", reopened.View["outgoing"]!["translatingLacks"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Empty(reopened.EntriesSent);
        var saved = File.ReadAllText(settingsFile);
        Assert.DoesNotContain("synthetic-route-key", saved, StringComparison.Ordinal);
    }

    [Fact]
    public void Edits_and_selections_from_the_page_affect_the_next_hold_and_drafts_leave_it_alone()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine(), withLocal: false) { AcknowledgeEachEntry = true };
        SetUpFromPage(app);
        app.Tap(KeyboardKey.F9);
        CaptureBeginning(app);

        PageStep[] edit = [
            Deliver(app.View.ToJsonString()), Click("nav-profiles"), Click("edit-profile-0"),
            ChooseOption("profile-user-language", "zh"), ChooseOption("profile-call-language", "ja"),
            TypeIn("profile-context", "Revised context"),
        ];
        Assert.Empty(Intents(Run(edit)));
        Assert.Equal(OriginalContext, app.Settings.Current.SelectedProfile?.Context);
        Send(app, 11, Assert.Single(Intents(Run([.. edit, Click("save-profile")]))));
        Release(app);
        CompleteSpeech(app, Language.Japanese, Language.English, OriginalContext);
        app.Advance(Second);

        Send(app, 12, "create-profile", new() { ["name"] = "Second profile", ["userLanguage"] = "en", ["callLanguage"] = "zh", ["context"] = "Second context" });
        Assert.Equal("First profile", app.Settings.Current.SelectedProfile?.Name);
        CaptureBeginning(app);
        var select = Run(Deliver(app.View.ToJsonString()), Click("nav-profiles"), Click("select-profile-1"));
        Send(app, 13, Assert.Single(Intents(select)));
        Release(app);
        CompleteSpeech(app, Language.MandarinChinese, Language.Japanese, "Revised context");
        app.Advance(Second);

        app.Hold();
        CompleteSpeech(app, Language.English, Language.MandarinChinese, "Second context");
        app.Advance(Second);
        Assert.Equal("voiced", (string?)app.Entry(3)["outcome"]);
    }

    private static (StandInEndpoint Microphone, StandInEndpoint Headphones) SetUpFromPage(AppRig app)
    {
        var microphone = app.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName);
        var headphones = app.Edge.AddHeadphones();
        app.PageLoaded();
        Assert.Empty(app.Settings.Current.Profiles);
        Assert.Null(app.Settings.Current.Microphone);
        // Languages come from every engine there is (G4): Gemini's, though the selected engine is missing and offers none.
        Assert.Equal(["en", "ja", "zh", "ko", "es", "pt", "fr", "de", "ru", "it", "pl", "tr", "vi", "id", "nl", "hi", "yue", "fil"],
            app.View["profiles"]!["languages"]!.AsArray().Select(language => (string?)language!["id"]));
        Assert.All(app.View["profiles"]!["languages"]!.AsArray(), language => Assert.False((bool)language!["offered"]!));
        var chooseMic = Run(Deliver(app.View.ToJsonString()), Click("nav-audio-devices"),
            ChooseOption("microphone-choice", microphone.Endpoint.Id));
        Send(app, 1, Assert.Single(Intents(chooseMic)));
        var setup = Run([.. app.Sent.Select(Deliver), Click("nav-audio-devices"),
            ChooseOption("headphones-choice", headphones.Endpoint.Id),
            Click("nav-engines"), TypeIn("gemini-key", "synthetic-route-key-A9Z2"), Click("save-gemini-key")]);
        var choices = Intents(setup).ToList();
        Assert.Equal(["choose-headphones", "enter-cloud-key"], choices.Select(intent => (string?)intent["name"]));
        Send(app, 2, choices[0]);
        Send(app, 3, choices[1]);

        Assert.Equal(EngineName.Gemini, app.Settings.Current.Engine);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        var create = Run(Deliver(app.View.ToJsonString()), Click("nav-profiles"), Click("new-profile"),
            TypeIn("profile-name", "First profile"), ChooseOption("profile-user-language", "ja"),
            ChooseOption("profile-call-language", "en"), TypeIn("profile-context", OriginalContext), Click("save-profile"));
        Send(app, 5, Assert.Single(Intents(create)));
        Assert.Equal("First profile", app.Settings.Current.SelectedProfile?.Name);
        return (microphone, headphones);
    }

    private static void CaptureWithPause(AppRig app, StandInEndpoint microphone)
    {
        microphone.Sound = _ => 0.2f;
        CaptureBeginning(app);
        microphone.Sound = _ => 0;
        app.Advance(3 * Period);
        microphone.Sound = _ => 0.4f;
        app.Advance(Period);
        Assert.Empty(app.Gemini.Steps);
        Release(app);
    }

    private static void CaptureBeginning(AppRig app)
    {
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(Period);
    }

    private static void Release(AppRig app)
    {
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();
        app.Advance(Period);
    }

    private static RecognizeGiven CompleteSpeech(
        AppRig app, Language from, Language to, string context, string spoken = Translated, SynthesizedClip? clip = null)
    {
        var recognized = app.Steps.EndRecognize(Recognized);
        Assert.Equal(from, recognized.Language);
        var translation = app.Steps.EndTranslate(spoken);
        Assert.Equal(Recognized, translation.Text);
        Assert.Equal((from, to, context), (translation.From, translation.To, translation.Context));
        var synthesis = app.Steps.EndSynthesize(clip);
        Assert.Equal((spoken, to, app.Gemini.DefaultVoice(to)), (synthesis.Text, synthesis.Language, synthesis.Voice));
        Assert.Empty(app.Local.Steps);
        return recognized;
    }

    private static void AcknowledgeFromPage(AppRig app, int entry, bool isTest, string spoken = Translated)
    {
        var translatedLine = $"entry-{entry}-translated";
        PageStep[] steps = [Deliver(app.View.ToJsonString()), Click(isTest ? "nav-session" : "nav-profiles"), Deliver(app.Entry(entry).ToJsonString())];
        if (!isTest)
        {
            steps = [.. steps, WithinViewport(translatedLine), Click("nav-session"), WithinViewport(translatedLine), Click("nav-profiles")];
        }

        var page = Run(steps);
        Assert.Equal("Cloud", page.TextOf("engine-kind"));
        Assert.Equal("First profile", page.TextOf("active-profile"));
        Assert.Equal(isTest, page.Has($"entry-{entry}-test"));
        Assert.Equal(spoken, page.TextOf(translatedLine));
        Assert.True(page.IsShown(translatedLine), "The translated line was hidden on the open view.");
        var acknowledgment = Assert.Single(page.Posted, message => (string?)JsonNode.Parse(message)!["type"] == "acknowledged");
        Assert.Contains(spoken, page.ShownWhenPosted[page.Posted.ToList().IndexOf(acknowledgment)], StringComparison.Ordinal);
        app.PageSays(acknowledgment);
    }

    private static void AssertFailureAndRecovery(AppRig app, StandInEndpoint headphones, int voicedSamples)
    {
        var since = headphones.HandedToEveryStream.Length;
        app.Hold();
        app.Steps.EndRecognize(Recognized);
        app.Steps.FailStep<TranslateGiven>(FailureCause.ProviderUnreachable, "Gemini could not be reached.");
        app.Advance(Second);
        Assert.Equal(5, app.Gemini.Steps.Count);
        Assert.Equal("failed", (string?)app.Entry(2)["outcome"]);
        var page = Run(Deliver(app.View.ToJsonString()), Deliver(app.Entry(2).ToJsonString()));
        Assert.Equal("Gemini could not be reached.", page.TextOf("entry-2-cause"));
        Assert.Contains(headphones.HandedToEveryStream[since..], sample => sample != 0);
        Assert.Equal(voicedSamples, NonSilentCableSamples(app).Length);

        app.Hold();
        var nextClip = new SynthesizedClip(Signals.Constant(0.5f, 2 * Period, 24_000), 24_000);
        CompleteSpeech(app, Language.Japanese, Language.English, OriginalContext, RecoveredTranslation, nextClip);
        AcknowledgeFromPage(app, 3, isTest: false, RecoveredTranslation);
        app.Advance(Second);
        var heard = NonSilentCableSamples(app);
        Assert.Equal(voicedSamples * 2, heard.Length);
        Assert.InRange(heard[voicedSamples + voicedSamples / 2], 0.499f, 0.501f);
        Assert.Equal(8, app.Gemini.Steps.Count);
        Assert.Equal("failed", (string?)app.Entry(2)["outcome"]);
        var transcript = Run([Deliver(app.View.ToJsonString()), .. app.EntriesSent.Select(entry => Deliver(entry.ToJsonString()))]);
        Assert.Equal("Voiced", transcript.TextOf("entry-1-outcome"));
        Assert.Equal(Translated, transcript.TextOf("entry-1-translated"));
        Assert.Equal("Voiced", transcript.TextOf("entry-3-outcome"));
        Assert.Equal(RecoveredTranslation, transcript.TextOf("entry-3-translated"));
    }

    private static void AssertSpokenTest(AppRig app, StandInEndpoint headphones)
    {
        Assert.True((bool)app.PageAsks("off", 7)["accepted"]!);
        app.Advance(Second);
        var cableSamples = NonSilentCableSamples(app).Length;
        var since = headphones.HandedToEveryStream.Length;
        var page = Run(Deliver(app.View.ToJsonString()), Click("start-headphone-test"));
        Send(app, 8, Assert.Single(Intents(page)));
        app.Hold();
        CompleteSpeech(app, Language.Japanese, Language.English, OriginalContext);
        app.Advance(Second);
        Assert.All(headphones.HandedToEveryStream[since..], sample => Assert.Equal(0, sample));
        AcknowledgeFromPage(app, 4, isTest: true);
        app.Advance(Second);
        Assert.Equal("voiced", (string?)app.Entry(4)["outcome"]);
        var voiced = headphones.HandedToEveryStream[since..].Where(sample => sample != 0).ToArray();
        Assert.Equal(19200, voiced.Length);
        // Resampling changes the edge samples of the clip.
        Assert.InRange(voiced[voiced.Length / 2], 0.249f, 0.251f);
        Assert.Equal(cableSamples, NonSilentCableSamples(app).Length);
    }

    private static void AssertKeyRemoval(AppRig app, StandInEndpoint headphones)
    {
        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
        app.Advance(Second);
        var since = headphones.HandedToEveryStream.Length;
        Send(app, 9, "remove-cloud-key", new JsonObject { ["engine"] = "gemini" });
        app.WaitForView(view => (string?)view["outgoing"]!["mode"] == "off");
        app.Advance(Second);
        Assert.Contains(headphones.HandedToEveryStream[since..], sample => sample != 0);
        Assert.False((bool)app.PageAsks("translating", 10)["accepted"]!);
        Assert.Contains("Enter an API key", app.View["outgoing"]!["setback"]!.ToJsonString(), StringComparison.Ordinal);
    }

    private static IEnumerable<JsonObject> Intents(PageRun page) =>
        page.Posted.Select(message => JsonNode.Parse(message)!.AsObject()).Where(message => (string?)message["type"] == "intent");

    private static float[] NonSilentCableSamples(AppRig app) =>
        app.Cable!.HandedToEveryStream.Where(sample => sample != 0).ToArray();

    private static void Send(AppRig app, long id, string name, JsonObject arguments) =>
        Send(app, id, new JsonObject { ["type"] = "intent", ["name"] = name, ["arguments"] = arguments });

    private static void Send(AppRig app, long id, JsonObject intent)
    {
        intent["id"] = id;
        app.PageSays(intent.ToJsonString());
        app.Settle();
        var answer = app.Sent.Select(message => JsonNode.Parse(message)!.AsObject()).Single(message =>
            (string?)message["type"] == "answer" && (long?)message["id"] == id);
        Assert.True((bool)answer["accepted"]!, (string?)answer["reason"]);
    }
}
