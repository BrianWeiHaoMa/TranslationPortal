using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// An utterance in which the engine recognizes no words is no failure (G19): nothing is voiced, no sound plays for it, it
/// leaves no transcript entry (G18), the utterances behind it go on in order (G7), and after an outgoing one, a test's
/// included (G29), the view says no speech was heard until the next outgoing utterance begins.
/// </summary>
public sealed class NoWordsUtteranceTests
{
    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    [Fact]
    public void An_outgoing_hold_with_no_words_leaves_no_entry_plays_nothing_and_says_no_speech_was_heard()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = TranslatingWithHeadphones(rig);
        var soundStart = headphones.Handed.Length;

        rig.Hold();
        Assert.False(rig.View.NoSpeechHeard);
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        rig.Advance(Ms(1000));

        Assert.Equal([1], rig.Withdrawn);
        Assert.True(rig.View.NoSpeechHeard);
        Assert.Empty(rig.ClipFrames());
        Assert.Empty(HeardCues.TrimSilence(Signals.Channel(headphones.Handed[soundStart..], 2, 0)));
        Assert.Empty(rig.Given<TranslateGiven>());
    }

    [Fact]
    public void A_test_hold_with_no_words_is_answered_on_the_view_keeps_the_test_on_and_the_voiced_test_text()
    {
        using var rig = new DirectionsRig(withCable: false) { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        Assert.True(StartTest(rig).Accepted);
        rig.Hold();
        rig.EndRecognize("テスト");
        rig.EndTranslate("A test");
        rig.EndSynthesize();
        rig.Advance(Ms(600));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        var voicedTests = TestTexts(rig);
        Assert.Contains("A test", voicedTests);
        var soundStart = headphones.Handed.Length;

        rig.Hold();
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        rig.Advance(Ms(1000));

        Assert.Equal([2], rig.Withdrawn);
        Assert.True(rig.View.NoSpeechHeard);
        Assert.True(rig.View.HeadphoneTest.Active);
        Assert.Equal(voicedTests, TestTexts(rig));
        Assert.Empty(HeardCues.TrimSilence(Signals.Channel(headphones.Handed[soundStart..], 2, 0)));
    }

    [Fact]
    public void An_incoming_utterance_with_no_words_leaves_no_entry_plays_nothing_raises_no_line_and_the_next_is_voiced()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        var soundStart = headphones.Handed.Length;

        // A second utterance begins while the first, which has no words, is still being recognized.
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000], .. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(3000));
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        rig.Advance(Ms(600));

        Assert.Equal([1], rig.Withdrawn);
        Assert.False(rig.View.NoSpeechHeard);
        Assert.Empty(HeardCues.TrimSilence(Signals.Channel(headphones.Handed[soundStart..], 2, 0)));

        rig.EndRecognize("second works");
        rig.EndTranslate("次は成功");
        rig.EndSynthesize();
        rig.Advance(Ms(600));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal("次は成功", rig.Entry(2).TranslatedText);
    }

    [Fact]
    public void A_listening_utterance_with_no_words_leaves_no_entry_and_raises_no_line()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        rig.Settle();
        var soundStart = headphones.Handed.Length;

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        rig.Advance(Ms(600));

        Assert.Equal([1], rig.Withdrawn);
        Assert.False(rig.View.NoSpeechHeard);
        Assert.Empty(HeardCues.TrimSilence(Signals.Channel(headphones.Handed[soundStart..], 2, 0)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_spoken_hold_after_or_behind_a_hold_with_no_words_is_voiced(bool queuedBehind)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        TranslatingWithHeadphones(rig);

        rig.Hold();
        if (queuedBehind)
        {
            rig.Hold();
        }

        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        if (!queuedBehind)
        {
            rig.Hold();
        }

        rig.EndRecognize("spoken");
        rig.EndTranslate("SPOKEN");
        rig.EndSynthesize();
        rig.Advance(Ms(600));

        Assert.Equal([1], rig.Withdrawn);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.NotEmpty(rig.ClipFrames());
    }

    [Fact]
    public void Each_later_revision_and_the_recent_conversation_reach_their_own_entries_after_one_leaves()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        TranslatingWithHeadphones(rig);

        Speak(rig, "one", "ONE");
        rig.Hold();
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        Speak(rig, "three", "THREE");
        rig.Hold();
        rig.EndRecognize("four");
        var turns = rig.EndTranslate("FOUR").Conversation;

        Assert.Equal([2], rig.Withdrawn);
        Assert.Equal(("one", "ONE"), (rig.Entry(1).RecognizedText, rig.Entry(1).TranslatedText));
        Assert.Equal(("three", "THREE"), (rig.Entry(3).RecognizedText, rig.Entry(3).TranslatedText));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
        Assert.NotNull(rig.Entry(3).Delay);
        Assert.Equal("four", rig.Entry(4).RecognizedText);
        Assert.Equal([("one", "ONE"), ("three", "THREE")], turns.Select(turn => (turn.RecognizedText, turn.TranslatedText)));
        foreach (var number in new[] { 1, 3, 4 })
        {
            var revisions = rig.Entries.Where(entry => entry.Number == number).Select(entry => entry.Revision).ToList();
            Assert.Equal(Enumerable.Range(1, revisions.Count), revisions);
        }
    }

    [Fact]
    public void No_speech_heard_stays_through_incoming_speech_and_mode_switches_and_goes_when_the_next_hold_begins()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);

        rig.Hold();
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        rig.Settle();
        Assert.True(rig.View.NoSpeechHeard);

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize("Nice");
        rig.EndTranslate("いいね");
        rig.EndSynthesize();
        rig.Advance(Ms(600));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.True(rig.View.NoSpeechHeard);

        foreach (var mode in new[] { OutgoingMode.PassThrough, OutgoingMode.Off, OutgoingMode.Translating })
        {
            Assert.True(rig.Switch(mode).Accepted);
            Assert.True(rig.View.NoSpeechHeard);
        }

        rig.Press(HotkeyAction.PushToTalk);
        Assert.False(rig.View.NoSpeechHeard);
        rig.Advance(Ms(300));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Settle();
        Assert.False(rig.View.NoSpeechHeard);
    }

    [Fact]
    public void No_speech_heard_goes_when_open_mic_detects_the_next_speech()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(300).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        microphone.Feed([.. SpeechSamples.Vowels(16_000), .. new float[16_000]]);
        rig.Advance(Ms(2000));
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        rig.Settle();
        Assert.True(rig.View.NoSpeechHeard);
        Assert.Equal([1], rig.Withdrawn);

        microphone.Feed(SpeechSamples.Vowels(16_000));
        rig.Advance(Ms(800));
        Assert.Contains(rig.Entries, entry => entry.Number == 2 && entry.Capturing);
        Assert.False(rig.View.NoSpeechHeard);
    }

    [Fact]
    public void A_hold_with_no_words_ending_after_the_next_hold_began_never_says_no_speech_was_heard()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        TranslatingWithHeadphones(rig);
        var seen = new List<bool>();
        rig.AfterView = view => seen.Add(view.NoSpeechHeard);

        rig.Hold();
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(100));
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were recognized.");
        rig.Advance(Ms(200));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Settle();

        Assert.Equal([1], rig.Withdrawn);
        Assert.DoesNotContain(true, seen);
        Assert.False(rig.View.NoSpeechHeard);
    }

    private static void Speak(DirectionsRig rig, string recognized, string translated)
    {
        rig.Hold();
        rig.EndRecognize(recognized);
        rig.EndTranslate(translated);
        rig.EndSynthesize();
        rig.Advance(Ms(600));
    }

    private static StandInEndpoint TranslatingWithHeadphones(DirectionsRig rig)
    {
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Ms(1000));
        return headphones;
    }

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }

    private static IntentAnswer StartTest(DirectionsRig rig) =>
        rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>()));

    private static List<string?> TestTexts(DirectionsRig rig) => rig.View.Voices.Languages.Select(language => language.TestText).ToList();
}
