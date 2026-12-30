using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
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

        // The detector sees the final pause at this sample in this fixture; the recording keeps the silence before the speech.
        Assert.Equal(signal[..(31_744 + 200 * Rate / 1000)], Assert.Single(app.Steps.Given<RecognizeGiven>()).Samples);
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
            OpenMicFromPage(app, maximum: "1");
            StartTranslatingFromPage(app);
            var signal = SpeechSamples.Vowels(2 * Rate + Rate / 4);
            microphone.Feed(signal);
            app.Advance(Ms(1600));

            const int length = Rate;
            Assert.Equal(signal[..(Onset + length)], Assert.Single(app.Steps.Given<RecognizeGiven>()).Samples);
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
        Assert.Equal("0.2", settings.FieldValues[Pause]);
        Assert.Equal("1", settings.FieldValues[Maximum]);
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
        Assert.Equal(signal[..(Onset + Rate)], CompleteSpeech(app, Translation).Samples);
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

    [Theory]
    [InlineData("session")]
    [InlineData("outgoing")]
    [InlineData("outgoing-keys")]
    [InlineData("session-to-outgoing")]
    [InlineData("outgoing-to-session")]
    public void Reversing_open_mic_back_to_push_to_talk_before_confirmation_settles_with_no_unheld_cable_output(string path)
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent(new(Rate, 1));
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        app.Settle();
        app.PageLoaded();
        StartTranslatingFromPage(app);

        PageStep[] steps = path switch
        {
            "session" => [Show(app), Click("session-capture-open-mic"), Click("session-capture-push-to-talk")],
            "outgoing" => [Show(app), Click(Outgoing), ChooseCaptureStyle("open-mic"), ChooseCaptureStyle("push-to-talk")],
            "outgoing-keys" => [Show(app), Click(Outgoing), PressKey(StylePushToTalk, "ArrowRight"), PressKey(StyleOpenMic, "ArrowLeft")],
            "session-to-outgoing" => [Show(app), Click("session-capture-open-mic"), Click(Outgoing), ChooseCaptureStyle("push-to-talk")],
            "outgoing-to-session" => [Show(app), Click(Outgoing), ChooseCaptureStyle("open-mic"), Click("nav-session"), Click("session-capture-push-to-talk")],
            _ => throw new ArgumentOutOfRangeException(nameof(path)),
        };

        var reversal = Run(steps);
        var values = Intents(reversal)
            .Select(text => JsonNode.Parse(text)!)
            .Where(node => (string?)node["name"] == "set-outgoing-capture-style")
            .Select(node => (string)node["arguments"]!["value"]!)
            .ToArray();
        Assert.Equal(["open-mic", "push-to-talk"], values);
        Assert.Equal(2, SendIntents(app, reversal, firstId: 30));
        app.Settle();

        Assert.Equal("translating", app.Mode);
        Assert.Equal(OutgoingCaptureStyle.PushToTalk, app.Settings.Current.OutgoingCaptureStyle);
        Assert.Equal("push-to-talk", (string?)app.View["outgoingSettings"]!["captureStyle"]);
        Assert.Equal("push-to-talk", (string?)app.View["outgoingSettings"]!["effectiveCaptureStyle"]);

        var settledSession = Run(Show(app));
        Assert.Equal("push-to-talk", SessionCaptureStyle(settledSession));
        Assert.Equal("push-to-talk", SelectedCaptureStyle(Run(Show(app), Click(Outgoing))));

        // At 50% original volume, unheld microphone sound must never reach the virtual microphone in Push-to-talk (G6, G8, G26).
        microphone.Sound = _ => 0.125f;
        app.Advance(Ms(300));
        Assert.Empty(Signals.NonSilent(app.ClipFrames()));

        // A push-to-talk hold still captures and carries original audio only while held (G8, G26).
        app.Keyboard.Down(KeyboardKey.F8);
        app.Advance(Ms(100));
        app.Keyboard.Up(KeyboardKey.F8);
        app.Advance(Ms(100));
        Assert.Single(app.Steps.Given<RecognizeGiven>());
        var heldCable = Signals.NonSilent(app.ClipFrames());
        Assert.NotEmpty(heldCable);
        Assert.All(heldCable, sample => Assert.InRange(sample, 0.06f, 0.065f));
        var afterRelease = app.Cable!.Handed.Length;
        app.Advance(Ms(200));
        Assert.Empty(Signals.NonSilent(app.Cable.Handed[afterRelease..]));
    }

    [Theory]
    [InlineData("session", true)]
    [InlineData("session", false)]
    [InlineData("outgoing", true)]
    public void A_failed_second_save_during_a_capture_reversal_keeps_the_live_open_mic_state_visible(string surface, bool denyCreate)
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        var microphone = app.MakeEverythingPresent(new(Rate, 1));
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        app.Settle();
        app.PageLoaded();
        StartTranslatingFromPage(app);

        var shown = Show(app);
        var before = app.Sent.Count;
        PageStep[] openSteps = surface == "session"
            ? [shown, Click("session-capture-open-mic")]
            : [shown, Click(Outgoing), ChooseCaptureStyle("open-mic")];
        var secondClick = surface == "session" ? Click("session-capture-push-to-talk") : ChooseCaptureStyle("push-to-talk");
        PageStep[] reversalSteps = [.. openSteps, secondClick];

        // Clicking Open mic before host confirmation must not paint it active yet (State: Settings).
        var beforeConfirm = Run(openSteps);
        Assert.Equal("push-to-talk", surface == "session" ? SessionCaptureStyle(beforeConfirm) : SelectedCaptureStyle(beforeConfirm));

        var reversal = Run(reversalSteps);
        var posted = Intents(reversal).ToArray();
        Assert.Equal(2, posted.Length);

        var first = JsonNode.Parse(posted[0])!.AsObject();
        var second = JsonNode.Parse(posted[1])!.AsObject();
        first["id"] = 40;
        second["id"] = 41;

        app.PageSays(first.ToJsonString());
        Assert.True((bool)Answer(app, 40)["accepted"]!);
        var afterFirstCount = app.Sent.Count;

        var path = storage.File(SettingsStore.FileName);
        var savedAfterFirst = File.ReadAllBytes(path);
        using (denyCreate ? app.DenyCreatingSettingsFiles() : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            app.PageSays(second.ToJsonString());
        }

        Assert.Equal(savedAfterFirst, File.ReadAllBytes(path));
        var refusal = Answer(app, 41);
        Assert.False((bool)refusal["accepted"]!);
        const string saveFailure = "The change could not be saved.";
        Assert.Equal(saveFailure, (string?)refusal["reason"]);
        Assert.Equal(OutgoingCaptureStyle.OpenMic, app.Settings.Current.OutgoingCaptureStyle);
        Assert.Equal("open-mic", (string?)app.View["outgoingSettings"]!["effectiveCaptureStyle"]);

        var firstReplies = app.Sent.Skip(before).Take(afterFirstCount - before).ToArray();
        var secondReplies = app.Sent.Skip(afterFirstCount).ToArray();
        var replies = app.Sent.Skip(before).ToArray();

        // Both when both clicks precede the first view and when the second click follows it, the failed replacement leaves Open mic shown.
        foreach (var afterFailure in new[]
        {
            Run([.. reversalSteps, .. replies.Select(Deliver)]),
            Run([.. openSteps, .. firstReplies.Select(Deliver), secondClick, .. secondReplies.Select(Deliver)]),
        })
        {
            Assert.True(afterFailure.IsShown("save-feedback"));
            Assert.Equal(saveFailure, afterFailure.TextOf("save-feedback-text"));
            if (surface == "session")
            {
                Assert.Equal("open-mic", SessionCaptureStyle(afterFailure));
                Assert.Contains("open mic", afterFailure.TextOf(CaptureStatus), StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                Assert.Equal("open-mic", SelectedCaptureStyle(afterFailure));
            }
        }

        if (surface == "session")
        {
            Assert.Equal("open-mic", SelectedCaptureStyle(Run([.. reversalSteps, .. replies.Select(Deliver), Click(Outgoing)])));
        }
        else
        {
            var backToSession = Run([.. reversalSteps, .. replies.Select(Deliver), Click("nav-session")]);
            Assert.Equal("open-mic", SessionCaptureStyle(backToSession));
            Assert.Contains("open mic", backToSession.TextOf(CaptureStatus), StringComparison.OrdinalIgnoreCase);
        }

        // After the refusal clears the pending save, clicking Push-to-talk again retries and stops unheld output.
        var retry = Run([.. reversalSteps, .. replies.Select(Deliver), secondClick]);
        var retryIntent = JsonNode.Parse(Intents(retry).Last())!.AsObject();
        Assert.Equal("push-to-talk", (string?)retryIntent["arguments"]!["value"]);
        retryIntent["id"] = 42;
        app.PageSays(retryIntent.ToJsonString());
        Assert.True((bool)Answer(app, 42)["accepted"]!);
        app.Settle();

        var afterRetry = app.Cable!.Handed.Length;
        microphone.Sound = _ => 0.125f;
        app.Advance(Ms(200));
        Assert.Empty(Signals.NonSilent(app.Cable.Handed[afterRetry..]));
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
            ChangeValue(Pause, "0.2"), ChangeValue(Maximum, maximum));
        Assert.Equal(3, SendIntents(app, page));
    }

    private static string SessionCaptureStyle(PageRun page)
    {
        var matches = Regex.Matches(page.Dom, """<button\b[^>]*data-session-capture-style="([^"]+)"[^>]*>""");
        var pressed = matches
            .Where(match => match.Value.Contains("aria-pressed=\"true\"", StringComparison.Ordinal))
            .Select(match => match.Groups[1].Value)
            .ToList();
        return Assert.Single(pressed);
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
