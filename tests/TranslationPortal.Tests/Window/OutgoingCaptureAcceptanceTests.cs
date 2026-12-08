using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

public sealed class OutgoingCaptureAcceptanceTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private const int Onset = 512;
    private const string Translation = "I heard you.";

    [Fact]
    public void The_page_pause_survives_a_short_hesitation_and_its_acknowledgment_releases_the_clip()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent(new(Rate, 1));
        app.PageLoaded();
        OpenMicFromPage(app, maximum: "3");
        StartTranslatingFromPage(app);

        var vowels = SpeechSamples.Vowels(12_288);
        float[] signal = [.. new float[5120], .. vowels, .. new float[2048], .. vowels, .. new float[6144]];
        microphone.Feed(signal);
        app.Advance(Ms(700));
        var live = Run(Show(app), Click(Outgoing), Deliver(app.MicrophoneLevelsSent.Last().ToJsonString()));
        Assert.True(live.IsShown("session-microphone-level"));
        Assert.Equal("Gemini", live.TextOf("engine-name"));
        Assert.Equal("Cloud", live.TextOf("engine-kind"));
        app.Advance(Ms(1400));
        Assert.Empty(app.Steps.Given<RecognizeGiven>());
        app.Advance(Ms(160));

        // The detector sees the speech and its final pause at these samples in this fixture.
        Assert.Equal(signal[5120..(31_744 + 201 * Rate / 1000)], Assert.Single(app.Steps.Given<RecognizeGiven>()).Samples);
        Assert.Equal(Language.Japanese, CompleteSpeech(app, Translation).Language);
        app.Advance(Ms(400));
        Assert.Empty(app.ClipFrames());
        AcknowledgeOnOutgoingView(app, 1, Translation);
        app.Advance(Ms(400));
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        Assert.Equal(Enumerable.Repeat(0.25f, 9600), app.ClipFrames());
    }

    [Fact]
    public void Two_maximum_cuts_drain_in_order_when_the_page_switches_to_held_capture()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            var microphone = app.MakeEverythingPresent(new(Rate, 1));
            app.PageLoaded();
            OpenMicFromPage(app, maximum: "1.011");
            StartTranslatingFromPage(app);
            var signal = SpeechSamples.Vowels(2 * Rate + Rate / 4);
            microphone.Feed(signal);
            app.Advance(Ms(1600));

            const int length = 1011 * Rate / 1000;
            Assert.Equal(signal[Onset..(Onset + length)], Assert.Single(app.Steps.Given<RecognizeGiven>()).Samples);
            Assert.Equal(1, SendIntents(app, Run(Show(app), Click(Outgoing), ChooseCaptureStyle("push-to-talk")), 20));
            var profile = app.Settings.Current.SelectedProfile!;
            Assert.True(app.Settings.EditProfile(profile.Id, profile.Name, profile.UserLanguage, profile.CallLanguage,
                "A new context for the held utterance.").IsSaved);
            app.Advance(Ms(600));
            Assert.Equal("translating", app.Mode);

            CompleteMaximumCuts(app, signal, length);
            app.Advance(Ms(500));
            Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
            Assert.Equal("voiced", (string?)app.Entry(2)["outcome"]);
            Assert.Equal(19200, app.ClipFrames().Count);
            var entryCount = app.EntriesSent.Count;

            microphone.Feed(SpeechSamples.Vowels(Rate));
            app.Advance(Ms(1300));
            Assert.Equal(entryCount, app.EntriesSent.Count);
            var phrase = Ms(150);
            float[] held = [
                .. Signals.Constant(.125f, phrase, Rate), .. new float[Rate * 2], .. Signals.Constant(.375f, phrase, Rate),
            ];
            app.Keyboard.Down(KeyboardKey.F8);
            app.Settle();
            microphone.Feed(held);
            app.Advance(Ms(2300));
            Assert.Equal(2, app.Steps.Given<RecognizeGiven>().Count);
            app.Keyboard.Up(KeyboardKey.F8);
            app.Advance(Ms(100));
            Assert.Equal(held, CompleteSpeech(app, "Held sentence.").Samples);
            Assert.Equal("A new context for the held utterance.", app.Steps.Given<TranslateGiven>()[2].Context);
            AcknowledgeOnOutgoingView(app, 3, "Held sentence.");
            app.Advance(Ms(400));
            Assert.Equal("voiced", (string?)app.Entry(3)["outcome"]);
        }

        using var restarted = new AppRig(storage: storage);
        restarted.PageLoaded();
        Assert.Equal("off", restarted.Mode);
        Assert.Empty(restarted.EntriesSent);
        var settings = Run(Show(restarted), Click(Outgoing));
        Assert.Equal("push-to-talk", SelectedCaptureStyle(settings));
        Assert.Equal("0.201", settings.FieldValues[Pause]);
        Assert.Equal("1.011", settings.FieldValues[Maximum]);
        Assert.Equal("Gemini", settings.TextOf("engine-name"));
    }

    [Fact]
    public void From_the_page_an_open_mic_test_prompts_for_speech_and_keeps_testing_without_a_cable()
    {
        using var app = new AppRig(withCable: false);
        var microphone = app.MakeEverythingPresent(new(Rate, 1));
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        OpenMicFromPage(app, maximum: "1");

        Assert.Equal(1, SendIntents(app, Run(Show(app), Click("start-headphone-test")), 10));
        var armed = Run(Show(app));
        Assert.True(armed.IsShown("headphone-test-status"));
        Assert.Contains("Speak", armed.TextOf("headphone-test-status"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("push-to-talk", armed.TextOf("headphone-test-status"), StringComparison.OrdinalIgnoreCase);

        var signal = SpeechSamples.Vowels(3 * Rate);
        microphone.Feed(signal);
        app.Advance(Ms(1800));
        Assert.Equal(signal[Onset..(Onset + Rate)], CompleteSpeech(app, Translation).Samples);
        app.Advance(Ms(200));
        Assert.Empty(Signals.NonSilent(headphones.HandedToEveryStream));
        AcknowledgeOnOutgoingView(app, 1, Translation);
        app.Advance(Ms(500));
        Assert.True((bool)app.Entry(1)["isTest"]!);
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        Assert.Equal(Enumerable.Repeat(0.25f, 9600), Signals.NonSilent(headphones.HandedToEveryStream));
        app.Advance(Ms(1800));
        // The test stays on (G29), so the speech past the maximum length is the next test utterance (G10).
        Assert.Equal(2, app.Steps.Given<RecognizeGiven>().Count);
        Assert.All(app.EntriesSent, entry => Assert.True((bool)entry["isTest"]!));
        Assert.Equal("off", app.Mode);
    }

    [Fact]
    public void The_armed_test_reveals_its_instruction_when_notices_fill_the_outgoing_view()
    {
        using var app = new AppRig(withCable: false, gemini: new ScriptedGeminiEngine());
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.Equal(1, SendIntents(app, Run(Show(app), Click(Outgoing), ChooseCaptureStyle("open-mic")), 10));
        app.PageSays(AppRig.EnterGeminiKey(11, "synthetic-headphone-prompt-key"));
        app.PageSays("""{"type":"intent","id":12,"name":"set-outgoing-voice-volume","arguments":{"value":"0"}}""");
        app.PageSays("""{"type":"intent","id":13,"name":"set-open-mic-pause","arguments":{"value":"12"}}""");
        app.PageSays("""{"type":"intent","id":14,"name":"set-monitor-volume","arguments":{"value":"1.15"}}""");
        var before = app.Sent.Count;
        // Idle non-Session views omit the empty transcript sidebar; start the test from Session, then open Outgoing with notices visible.
        PageStep[] start = [.. app.Sent.Select(Deliver), RevealNearest("start-headphone-test"), Click("start-headphone-test")];
        Assert.Equal(1, SendIntents(app, RunAtSize(800, 560, start), 15));
        var opened = RunAtSize(800, 560, [.. start, Click(Outgoing), .. app.Sent.Skip(before).Select(Deliver), TextInView("headphone-test-status")]);
        Assert.Contains("Speak", opened.TextOf("headphone-test-status"), StringComparison.Ordinal);
    }

    private static void CompleteMaximumCuts(AppRig app, float[] signal, int length)
    {
        CompleteSpeech(app, "First translation.");
        AcknowledgeOnOutgoingView(app, 1, "First translation.");
        app.Advance(Ms(400));
        Assert.Equal(signal[(Onset + length)..(Onset + 2 * length)], CompleteSpeech(app, "Second translation.").Samples);
        AcknowledgeOnOutgoingView(app, 2, "Second translation.");
        Assert.All(app.Steps.Given<RecognizeGiven>(), recognition => Assert.Equal(Language.Japanese, recognition.Language));
        Assert.All(app.Steps.Given<TranslateGiven>(), translation => Assert.Equal("We are playing Apex Legends.", translation.Context));
        Assert.All(app.Steps.Given<SynthesizeGiven>(), synthesis => Assert.Equal(app.Gemini.Voices(Language.English)[0], synthesis.Voice));
    }

    private static void OpenMicFromPage(AppRig app, string maximum)
    {
        app.Gemini.SetReady(true);
        app.PageChoosesEngine(EngineName.Gemini, 90);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        var page = Run(Show(app), Click(Outgoing), ChooseCaptureStyle("open-mic"),
            ChangeValue(Pause, "0.201"), ChangeValue(Maximum, maximum));
        Assert.Equal(3, SendIntents(app, page));
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
