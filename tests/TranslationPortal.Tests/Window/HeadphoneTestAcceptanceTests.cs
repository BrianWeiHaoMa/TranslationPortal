using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

/// <summary>G8, G12, G18, G19, G21, and G29 through the composed app's page, keyboard, Audio, and Engines boundaries.</summary>
public sealed class HeadphoneTestAcceptanceTests
{
    private const int CaptureRate = 16_000;
    private const int PlaybackRate = 48_000;
    private const string Recognized = "\u53F3\u306B\u6575\u304C\u4E8C\u4EBA";
    private const string Translated = "Two enemies on the right.";
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ShortClip = TimeSpan.FromMilliseconds(200);

    [Theory]
    [InlineData(true, 0.5)]
    [InlineData(false, 0.0)]
    public void One_held_utterance_plays_only_in_the_headphones_after_its_text_is_acknowledged(bool withCable, double monitorGain)
    {
        using var rig = NewRig(withCable, monitorGain, silenceModeCues: false);
        var microphone = rig.MakeEverythingPresent(new(CaptureRate, 1));
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();

        microphone.Sound = _ => 0.5f;
        rig.Hold();
        Assert.Empty(rig.Steps.Given<RecognizeGiven>());
        Assert.True((bool)StartTest(rig)["accepted"]!);
        Assert.Equal("off", rig.Mode);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Empty(rig.Steps.Given<RecognizeGiven>());
        microphone.Sound = null;

        var phrase = TimeSpan.FromMilliseconds(100);
        float[] held = [.. Signals.Constant(0.125f, phrase, CaptureRate), .. new float[CaptureRate],
            .. Signals.Constant(0.375f, phrase, CaptureRate)];
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        microphone.Feed(held);
        rig.Advance(Second + 2 * phrase);
        Assert.Empty(rig.Steps.Given<RecognizeGiven>());
        // The press before the test started, in Off with no test on, was answered by the Off sound (G30), long finished.
        var pressCue = Signals.NonSilent(headphones.HandedToEveryStream);
        Assert.NotEmpty(pressCue);
        var afterCue = headphones.Handed.Length;
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
        microphone.Sound = _ => 0.75f;
        rig.Advance(phrase);

        var recognition = rig.Steps.EndRecognize(Recognized);
        Assert.Equal(Language.Japanese, recognition.Language);
        Assert.Equal(held, recognition.Samples);
        var earlierRevision = (int)rig.Entry(1)["revision"]!;
        var translation = rig.Steps.EndTranslate(Translated);
        Assert.Equal(Recognized, translation.Text);
        Assert.Equal(Language.Japanese, translation.From);
        Assert.Equal(Language.English, translation.To);
        var synthesis = rig.Steps.EndSynthesize(VoiceClip(ShortClip));
        Assert.Equal(Translated, synthesis.Text);
        Assert.Equal(Language.English, synthesis.Language);
        Assert.Equal(rig.Local.Voices(Language.English)[1], synthesis.Voice);
        Assert.False((bool)StartTest(rig, id: 2)["accepted"]!);

        rig.Acknowledge(1, earlierRevision);
        rig.Advance(Second);
        Assert.Equal(pressCue, Signals.NonSilent(headphones.HandedToEveryStream));
        Assert.Null(rig.Entry(1)["delayMilliseconds"]);
        Assert.True((bool)rig.Entry(1)["isTest"]!);
        Assert.Equal("outgoing", (string?)rig.Entry(1)["direction"]);
        Assert.Equal(Recognized, (string?)rig.Entry(1)["recognized"]);
        Assert.Equal(Translated, (string?)rig.Entry(1)["translated"]);

        rig.Acknowledge(1);
        rig.Advance(Second);
        AssertWholeVoice(PlayedNonSilent(headphones, afterCue), ShortClip);
        Assert.Equal(-0.3f, PlayedNonSilent(headphones, afterCue)[0]);
        var voiced = AssertTestOutcome(rig, "voiced");
        Assert.NotNull(voiced["delayMilliseconds"]);

        // The test stays on (G29): the next hold is the next test utterance, with no new start.
        rig.Hold();
        Assert.Equal(2, rig.Steps.Given<RecognizeGiven>().Count);
        Assert.True((bool)rig.Entry(2)["isTest"]!);
        AssertWholeVoice(PlayedNonSilent(headphones, afterCue), ShortClip);
        Assert.Equal("off", rig.Mode);
        AssertCableSilent(rig);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Starting_a_test_requires_headphones_and_outgoing_off(bool inPassThrough)
    {
        using var rig = NewRig();
        var microphone = rig.MakeEverythingPresent();
        rig.PageLoaded();
        if (inPassThrough)
        {
            rig.MakeHeadphonesPresent();
            Assert.True((bool)rig.PageAsks("pass-through", id: 2)["accepted"]!);
        }

        Assert.False((bool)StartTest(rig)["accepted"]!);
        microphone.Sound = _ => 0.25f;
        rig.Hold();
        Assert.Empty(rig.Steps.Given<RecognizeGiven>());
        Assert.Empty(rig.EntriesSent);
        Assert.Equal(inPassThrough ? "pass-through" : "off", rig.Mode);
    }

    [Fact]
    public void Open_mic_test_survives_a_hesitation_and_ends_at_the_pause_without_a_virtual_microphone()
    {
        using var rig = NewRig(withCable: false, monitorGain: 0);
        const int pause = 201;
        var (microphone, headphones) = StartOpenMicTest(rig, pause, maximum: 3000);
        var vowels = SpeechSamples.Vowels(12_288);
        float[] signal = [.. new float[5120], .. vowels, .. new float[2048], .. vowels, .. new float[6144]];
        microphone.Feed(signal);

        rig.Advance(TimeSpan.FromMilliseconds(700));
        AssertCaptureLevel(rig);
        rig.Advance(TimeSpan.FromMilliseconds(1400));
        Assert.Empty(rig.Steps.Given<RecognizeGiven>());

        rig.Advance(TimeSpan.FromMilliseconds(160));
        // With this fixture the detector starts speech at sample 5120, the silence before it still in the recording, and
        // starts the final pause at 31744.
        const int pauseEnd = 31_744 + pause * CaptureRate / 1000;
        Assert.Equal(signal[..pauseEnd], Assert.Single(rig.Steps.Given<RecognizeGiven>()).Samples);
        Assert.False((bool)rig.View["microphoneMeter"]!["capturing"]!);
        AssertOpenMicTestPlayback(rig, headphones);

        microphone.Feed([.. vowels, .. new float[CaptureRate]]);
        rig.Advance(2 * Second);
        AssertOneOpenMicTest(rig, headphones);
    }

    [Fact]
    public void Open_mic_test_cuts_continuous_speech_at_the_maximum_and_plays_only_in_the_headphones()
    {
        using var rig = NewRig();
        const int maximum = 1000;
        var (microphone, headphones) = StartOpenMicTest(rig, pause: 201, maximum);
        var cable = Assert.IsType<StandInEndpoint>(rig.Cable);
        Assert.True(cable.Stream?.IsRunning);
        var signal = SpeechSamples.Vowels(4 * CaptureRate);
        microphone.Feed(signal);

        rig.Advance(TimeSpan.FromMilliseconds(950));
        Assert.Empty(rig.Steps.Given<RecognizeGiven>());
        rig.Advance(TimeSpan.FromMilliseconds(250));

        const int onset = 512;
        const int maximumEnd = onset + maximum * CaptureRate / 1000;
        Assert.Equal(signal[..maximumEnd], Assert.Single(rig.Steps.Given<RecognizeGiven>()).Samples);
        AssertOpenMicTestPlayback(rig, headphones);

        rig.Advance(3 * Second);
        AssertOneOpenMicTest(rig, headphones);

        // The test is still on (G29), so there is nothing to start again; the continuation was its next utterance.
        Assert.False((bool)StartTest(rig, id: 2)["accepted"]!);
        Assert.True((bool)rig.Entry(2)["isTest"]!);
        AssertCableSilent(rig);
    }

    private static (StandInEndpoint Microphone, StandInEndpoint Headphones) StartOpenMicTest(AppRig rig, int pause, int maximum)
    {
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(pause).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(maximum).IsSaved);
        var microphone = rig.MakeEverythingPresent(new(CaptureRate, 1));
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.Equal("off", rig.Mode);
        var answer = StartTest(rig);
        Assert.True((bool)answer["accepted"]!, answer.ToJsonString());
        Assert.True((bool)rig.View["headphoneTest"]!["awaitingSpeech"]!);
        Assert.False((bool)rig.View["headphoneTest"]!["awaitingHold"]!);
        return (microphone, headphones);
    }

    private static void AssertCaptureLevel(AppRig rig)
    {
        var meter = rig.View["microphoneMeter"]!;
        Assert.True((bool)meter["capturing"]!, $"The page meter during the speech fixture was {meter.ToJsonString()}.");
        Assert.Contains(rig.MicrophoneLevelsSent, level =>
            (long)level["revision"]! == (long)meter["revision"]! && (float)level["peak"]! > 0);
        Assert.Equal("off", rig.Mode);
    }

    private static void AssertOpenMicTestPlayback(AppRig rig, StandInEndpoint headphones)
    {
        Assert.Equal(Language.Japanese, rig.Steps.EndRecognize(Recognized).Language);
        var recognizedRevision = (int)rig.Entry(1)["revision"]!;
        var translation = rig.Steps.EndTranslate(Translated);
        Assert.Equal((Recognized, Language.Japanese, Language.English), (translation.Text, translation.From, translation.To));
        Assert.Equal(rig.Settings.Current.SelectedProfile!.Context, translation.Context);
        Assert.Empty(translation.Conversation);
        var synthesis = rig.Steps.EndSynthesize(VoiceClip(ShortClip));
        Assert.Equal((Translated, Language.English, rig.Local.Voices(Language.English)[1]),
            (synthesis.Text, synthesis.Language, synthesis.Voice));

        var entry = rig.Entry(1);
        Assert.True((bool)entry["isTest"]!);
        Assert.Equal("outgoing", (string?)entry["direction"]);
        Assert.Equal(Recognized, (string?)entry["recognized"]);
        Assert.Equal(Translated, (string?)entry["translated"]);

        rig.Advance(ShortClip);
        Assert.Empty(Signals.NonSilent(headphones.HandedToEveryStream));
        rig.Acknowledge(1, recognizedRevision);
        rig.Advance(ShortClip);
        Assert.Empty(Signals.NonSilent(headphones.HandedToEveryStream));
        AssertCableSilent(rig);

        rig.Acknowledge(1, (int)entry["revision"]!);
        rig.Advance(Second);
        AssertWholeVoice(PlayedNonSilent(headphones), ShortClip);
        AssertTestOutcome(rig, "voiced");
    }

    // The test stays on after its first utterance (G29), so the speech after it is the next test utterance.
    private static void AssertOneOpenMicTest(AppRig rig, StandInEndpoint headphones)
    {
        Assert.Equal("off", rig.Mode);
        Assert.True((bool)rig.View["headphoneTest"]!["active"]!);
        Assert.Equal(2, rig.Steps.Given<RecognizeGiven>().Count);
        Assert.All(rig.EntriesSent, entry => Assert.True((bool)entry["isTest"]!));
        AssertWholeVoice(PlayedNonSilent(headphones), ShortClip);
        AssertCableSilent(rig);
    }

    [Theory]
    [InlineData("cancel", false, false)]
    [InlineData("cancel", true, false)]
    [InlineData("cancel-key", false, false)]
    [InlineData("cancel-key", true, false)]
    [InlineData("pass-through", false, false)]
    [InlineData("pass-through", true, false)]
    [InlineData("unplug", false, false)]
    [InlineData("unplug", true, false)]
    [InlineData("cancel", false, true)]
    [InlineData("cancel-key", true, true)]
    [InlineData("pass-through", true, true)]
    [InlineData("unplug", true, true)]
    public void Ending_a_test_discards_unplayed_speech_and_preserves_what_already_played(string end, bool alreadyPlaying, bool openMic)
    {
        using var rig = NewRig();
        StandInEndpoint headphones;
        if (openMic)
        {
            var (microphone, output) = StartOpenMicTest(rig, pause: 201, maximum: 1000);
            headphones = output;
            microphone.Feed(SpeechSamples.Vowels(20_000));
            rig.Advance(TimeSpan.FromMilliseconds(1400));
        }
        else
        {
            rig.MakeEverythingPresent();
            headphones = rig.MakeHeadphonesPresent();
            rig.PageLoaded();
            Assert.True((bool)StartTest(rig)["accepted"]!);
            rig.Hold();
        }

        var clipLength = 2 * Second;
        var textRevision = CompleteSpeech(rig, clipLength);

        if (alreadyPlaying)
        {
            rig.Acknowledge(1, textRevision);
        }

        rig.Advance(TimeSpan.FromMilliseconds(150));
        var playedBeforeEnd = PlayedNonSilent(headphones);
        var handedBeforeEnd = Signals.NonSilent(headphones.HandedToEveryStream);
        if (alreadyPlaying)
        {
            Assert.InRange(playedBeforeEnd.Length, 1, PlaybackRate / 2);
            Assert.All(playedBeforeEnd, sample => Assert.True(sample < 0));
            Assert.NotNull(rig.Entry(1)["delayMilliseconds"]);
        }
        else
        {
            Assert.Empty(handedBeforeEnd);
        }

        switch (end)
        {
            case "cancel":
                CancelTest(rig);
                break;
            case "cancel-key":
                rig.Tap(KeyboardKey.F7);
                break;
            case "pass-through":
                Assert.True((bool)rig.PageAsks("pass-through", id: 2)["accepted"]!);
                break;
            case "unplug":
                headphones.Remove();
                rig.Settle();
                AssertLostNeed(rig, "headphones");
                break;
        }

        rig.Advance(Second);
        var stopped = AssertTestOutcome(rig, alreadyPlaying ? "cut-short" : "not-voiced");
        Assert.Equal(Translated, (string?)stopped["translated"]);
        if (!alreadyPlaying)
        {
            Assert.Null(stopped["delayMilliseconds"]);
        }

        Assert.Equal(end == "pass-through" ? "pass-through" : "off", rig.Mode);
        if (end == "unplug")
        {
            headphones.Return();
            rig.Settle();
            Assert.True(headphones.Stream!.IsRunning);
        }
        else if (end == "pass-through")
        {
            Assert.True((bool)rig.PageAsks("off", id: 3)["accepted"]!);
        }

        // A delayed acknowledgment, even after the headphones return or the mode is off again, cannot revive the utterance.
        rig.Acknowledge(1, textRevision);
        rig.Acknowledge(1);
        rig.Advance(clipLength);
        Assert.Equal(handedBeforeEnd, Signals.NonSilent(headphones.HandedToEveryStream));
        AssertCableSilent(rig);
        // Open mic keeps capturing while the first test utterance is translated and voiced (G29), so a second is recognized.
        Assert.Equal(openMic ? 2 : 1, rig.Steps.Given<RecognizeGiven>().Count);
        AssertTestOutcome(rig, alreadyPlaying ? "cut-short" : "not-voiced");
        // A cancel leaves the test on (G12); a mode change or a lost need ends it (G29).
        Assert.Equal(end.StartsWith("cancel", StringComparison.Ordinal), (bool)rig.View["headphoneTest"]!["active"]!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cancel_during_a_hold_discards_capture_and_a_new_test_can_play(bool fromKey)
    {
        using var rig = NewRig();
        var microphone = rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)StartTest(rig)["accepted"]!);
        microphone.Sound = _ => 0.25f;
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(100));

        CancelTest(rig, fromKey);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();

        Assert.Empty(rig.Steps.Given<RecognizeGiven>());
        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Equal([1], rig.WithdrawnSent);
        Assert.Empty(Signals.NonSilent(headphones.HandedToEveryStream));
        Assert.Equal("off", rig.Mode);

        // A cancel leaves the test on (G12, G29): the next hold is tested with no new start.
        Assert.False((bool)StartTest(rig, id: 3)["accepted"]!);
        rig.Hold();
        CompleteSpeech(rig, ShortClip, number: 2);
        rig.Acknowledge(2);
        rig.Advance(Second);
        AssertWholeVoice(PlayedNonSilent(headphones), ShortClip);
        AssertTestOutcome(rig, "voiced", number: 2);
        AssertCableSilent(rig);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cancel_abandons_synthesis_and_a_late_engine_result_cannot_play(bool fromKey)
    {
        using var rig = NewRig();
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)StartTest(rig)["accepted"]!);
        rig.Hold();
        rig.Steps.EndRecognize(Recognized);
        rig.Steps.EndTranslate(Translated);
        rig.Acknowledge(1);
        var synthesis = rig.Steps.OpenStep<SynthesizeGiven>();

        CancelTest(rig, fromKey);
        Assert.True(synthesis.IsAbandoned);
        rig.Steps.EndSynthesize(VoiceClip(ShortClip));
        rig.Advance(Second);
        AssertTestOutcome(rig, "not-voiced");
        Assert.Empty(Signals.NonSilent(headphones.HandedToEveryStream));
        AssertCableSilent(rig);
    }

    [Theory]
    [InlineData("headphones", false)]
    [InlineData("headphones", true)]
    [InlineData("microphone", false)]
    [InlineData("microphone", true)]
    [InlineData("engine-not-ready", false)]
    [InlineData("engine-not-ready", true)]
    public void Loss_of_a_prerequisite_ends_an_armed_or_working_test(string need, bool started)
    {
        using var rig = NewRig();
        var mic = rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)StartTest(rig)["accepted"]!);
        if (started)
        {
            rig.Hold();
        }

        Action restore;
        switch (need)
        {
            case "headphones":
                headphones.Remove();
                restore = headphones.Return;
                break;
            case "microphone":
                mic.Remove();
                restore = mic.Return;
                break;
            default:
                rig.Local.SetReady(false);
                restore = () => rig.Local.SetReady(true);
                break;
        }

        rig.Settle();
        AssertLostNeed(rig, need);
        if (started)
        {
            Assert.True(rig.Steps.OpenStep<RecognizeGiven>().IsAbandoned);
            rig.Steps.EndRecognize(Recognized);
            AssertTestOutcome(rig, "not-voiced");
        }

        restore();
        rig.Settle();
        rig.Hold();
        rig.Advance(Second);
        Assert.Empty(rig.Steps.Given<TranslateGiven>());
        Assert.Equal(started ? 1 : 0, rig.Steps.Given<RecognizeGiven>().Count);
        Assert.Empty(rig.Steps.Given<SynthesizeGiven>());
        Assert.True((bool)StartTest(rig, id: 3)["accepted"]!);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Choosing_other_working_headphones_keeps_pending_work_and_explains_interrupted_playback(bool alreadyPlaying)
    {
        using var rig = NewRig();
        rig.MakeEverythingPresent();
        var first = rig.MakeHeadphonesPresent();
        var second = rig.Edge.AddHeadphones(id: "second", name: "Second headphones", format: StandInAudioEdge.Mono48k);
        rig.PageLoaded();
        Assert.True((bool)StartTest(rig)["accepted"]!);
        rig.Hold();
        CompleteSpeech(rig, 2 * Second);
        if (alreadyPlaying)
        {
            rig.Acknowledge(1);
            rig.Advance(TimeSpan.FromMilliseconds(150));
            Assert.NotEmpty(PlayedNonSilent(first));
        }

        rig.PageSays("""{"type":"intent","id":2,"name":"choose-headphones","arguments":{"endpointId":"second"}}""");
        rig.Settle();
        Assert.True(second.Stream?.IsRunning == true);
        rig.Acknowledge(1);
        rig.Advance(3 * Second);

        if (alreadyPlaying)
        {
            AssertTestOutcome(rig, "cut-short");
            var setback = Assert.IsType<JsonObject>(rig.View["headphoneTest"]!["setback"]);
            var reason = Assert.IsType<JsonObject>(Assert.Single(setback["items"]!.AsArray()));
            Assert.False((bool)reason["missing"]!);
            Assert.Equal("The headphone output became unavailable or changed.", (string?)reason["says"]);
            Assert.Equal("Start another test.", (string?)reason["remedy"]);
            Assert.Empty(PlayedNonSilent(second));
        }
        else
        {
            AssertTestOutcome(rig, "voiced");
            Assert.Empty(Signals.NonSilent(first.HandedToEveryStream));
            AssertWholeVoice(PlayedNonSilent(second), 2 * Second);
        }

        AssertCableSilent(rig);
    }

    [Fact]
    public void Restoring_headphones_after_interrupted_test_playback_reports_the_restoration()
    {
        using var rig = NewRig();
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)StartTest(rig)["accepted"]!);
        rig.Hold();
        CompleteSpeech(rig, 2 * Second);
        rig.Acknowledge(1);
        rig.Advance(TimeSpan.FromMilliseconds(150));
        Assert.NotEmpty(PlayedNonSilent(headphones));

        var viewsBeforeLoss = rig.ViewsSent.Count;
        headphones.Remove();
        rig.Settle();
        AssertTestOutcome(rig, "cut-short");
        var setback = Assert.IsType<JsonObject>(rig.View["headphoneTest"]!["setback"]);
        var loss = Assert.IsType<JsonObject>(Assert.Single(setback["items"]!.AsArray()));
        Assert.True((bool)loss["missing"]!);
        Assert.All(rig.ViewsSent.Skip(viewsBeforeLoss).Select(view => view["headphoneTest"]!["setback"]).OfType<JsonObject>(),
            view => Assert.True((bool)Assert.Single(view["items"]!.AsArray())!["missing"]!));

        headphones.Return();
        rig.Settle();
        var restored = Assert.IsType<JsonObject>(rig.View["headphoneTest"]!["setback"]);
        Assert.Equal((long)setback["occurrence"]!, (long)restored["occurrence"]!);
        var item = Assert.IsType<JsonObject>(Assert.Single(restored["items"]!.AsArray()));
        Assert.False((bool)item["missing"]!);
        Assert.Equal("Your headphones were missing; they are there now.", (string?)item["says"]);
    }

    [Fact]
    public void Switching_to_translating_discards_a_waiting_test_and_the_next_hold_goes_to_the_call()
    {
        using var rig = NewRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)StartTest(rig)["accepted"]!);
        rig.Hold();
        var testRevision = CompleteSpeech(rig, ShortClip);
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        AssertTestOutcome(rig, "not-voiced");
        rig.Acknowledge(1, testRevision);
        rig.Hold();
        CompleteSpeech(rig, ShortClip, number: 2);
        rig.Acknowledge(2);
        rig.Advance(Second);
        AssertWholeVoice([.. rig.ClipFrames()], ShortClip);
        Assert.False((bool)rig.Entry(2)["isTest"]!);
        Assert.Equal("voiced", (string?)rig.Entry(2)["outcome"]);
    }

    [Fact]
    public void An_engine_failure_is_marked_as_a_test_and_sounds_only_in_the_headphones()
    {
        using var rig = NewRig();
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)StartTest(rig)["accepted"]!);
        rig.Hold();
        rig.Steps.EndRecognize(Recognized);
        var beforeFailure = headphones.FramesHanded;
        const string failure = "The engine could not translate this utterance.";
        rig.Steps.FailStep<TranslateGiven>(FailureCause.EngineError, failure);
        rig.Advance(Second);
        rig.Hold();

        var failed = AssertTestOutcome(rig, "failed");
        Assert.Equal("engine error", (string?)failed["failure"]?["cause"]);
        Assert.Equal(failure, (string?)failed["failure"]?["sentence"]);
        Assert.Null(failed["delayMilliseconds"]);
        // Later utterances are attempted as usual (G19) while the test stays on (G29).
        Assert.Equal(2, rig.Steps.Given<RecognizeGiven>().Count);
        Assert.Single(rig.Steps.Given<TranslateGiven>());
        Assert.Empty(rig.Steps.Given<SynthesizeGiven>());
        Assert.NotEmpty(PlayedNonSilent(headphones, beforeFailure));
        AssertCableSilent(rig);
        Assert.Equal("off", rig.Mode);
    }

    private static AppRig NewRig(bool withCable = true, double monitorGain = 0.5, bool silenceModeCues = true) => new(withCable, beforeStart: rig =>
    {
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.True(rig.Settings.SetOutgoingVoiceVolume(0.6).IsSaved);
        Assert.True(rig.Settings.SetMonitorVolume(monitorGain).IsSaved);
        Assert.True(rig.Settings.SetModeSoundsSilenced(silenceModeCues).IsSaved);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, rig.Local.Voices(Language.English)[1]).IsSaved);
        Assert.True(rig.Settings.AssignHotkey(HotkeyAction.Cancel,
            Hotkey.FromScanCode(KeyboardKey.F7.ScanCode, false, HotkeyModifiers.None)).IsSaved);
    });

    private static JsonObject StartTest(AppRig rig, int id = 1)
    {
        rig.PageSays($$"""{"type":"intent","id":{{id}},"name":"start-headphone-test"}""");
        return Assert.Single(rig.Sent.Select(text => JsonNode.Parse(text)!.AsObject()),
            message => (string?)message["type"] == "answer" && (int)message["id"]! == id);
    }

    private static void CancelTest(AppRig rig, bool fromKey = false)
    {
        if (fromKey)
        {
            rig.Tap(KeyboardKey.F7);
        }
        else
        {
            rig.PageSays("""{"type":"intent","id":2,"name":"cancel"}""");
        }
    }

    private static int CompleteSpeech(AppRig rig, TimeSpan length, int number = 1)
    {
        rig.Steps.EndRecognize(Recognized);
        rig.Steps.EndTranslate(Translated);
        rig.Steps.EndSynthesize(VoiceClip(length));
        return (int)rig.Entry(number)["revision"]!;
    }

    private static SynthesizedClip VoiceClip(TimeSpan length) => new(
        [.. Signals.Constant(-0.5f, length / 2, PlaybackRate), .. Signals.Constant(0.25f, length / 2, PlaybackRate)],
        PlaybackRate);

    private static float[] PlayedNonSilent(StandInEndpoint headphones, int start = 0) =>
        Signals.NonSilent(headphones.Handed[start..(int)headphones.PlayedFrames]);

    private static void AssertCableSilent(AppRig rig)
    {
        if (rig.Cable is { } cable)
        {
            Assert.Empty(Signals.NonSilent(cable.HandedToEveryStream));
        }
    }

    private static void AssertWholeVoice(float[] heard, TimeSpan length)
    {
        var half = (int)(length.TotalSeconds * PlaybackRate / 2);
        Assert.Equal(2 * half, heard.Length);
        // Check the entire waveform while leaving the test's playback gain unspecified.
        Assert.True(heard[0] < 0);
        Assert.All(heard[..half], sample => Assert.Equal(heard[0], sample));
        Assert.All(heard[half..], sample => Assert.Equal(-heard[0] / 2, sample));
    }

    private static JsonObject AssertTestOutcome(AppRig rig, string outcome, int number = 1)
    {
        var entry = rig.Entry(number);
        Assert.True((bool)entry["isTest"]!);
        Assert.Equal(outcome, (string?)entry["outcome"]);
        return entry;
    }

    private static void AssertLostNeed(AppRig rig, string need)
    {
        var state = rig.View["headphoneTest"]!;
        Assert.False((bool)state["active"]!);
        var setback = Assert.IsType<JsonObject>(state["setback"]);
        Assert.Equal("Headphone test ended", (string?)setback["title"]);
        var lack = Assert.Single(setback["items"]!.AsArray(), item => (string?)item!["lack"] == need);
        Assert.False(string.IsNullOrWhiteSpace((string?)lack!["remedy"]));
    }
}
