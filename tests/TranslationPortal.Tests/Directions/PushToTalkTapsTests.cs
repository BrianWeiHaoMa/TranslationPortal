using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Two short taps of the push-to-talk hotkey, while an outgoing or test utterance captured before them is waiting,
/// being worked on, or being voiced, are a cancel (G12): they do what the cancel hotkey does, leave the mode as it was,
/// and are answered by the cancel sound (G30). A tap is a press let go within 200 ms, the second pressed within 300 ms of
/// the first's release, both read from the instants the key reports carry; each tap is still a hold like any other (G8).
/// </summary>
public sealed class PushToTalkTapsTests
{
    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    [Fact]
    public void Two_taps_over_a_recognized_waiting_utterance_cancel_it_as_the_cancel_does_and_stay_translating()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = TranslatingWithSounds(rig);
        rig.Hold();
        rig.EndRecognize("one");
        var start = headphones.Handed.Length;

        TwoTaps(rig);
        rig.Advance(Ms(1000));

        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        Assert.Equal("one", rig.Entry(1).RecognizedText);
        // The taps' own captures had no words yet: "an utterance it discards before any words were recognized for it leaves no entry".
        Assert.Equal([2, 3], rig.Withdrawn);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        Assert.Empty(rig.Given<TranslateGiven>().Skip(1));
        HeardCues.AssertCue(ProductSound.Cancelled, Signals.Channel(headphones.Handed[start..], 2, 0), tolerance: 1e-4f);
    }

    [Fact]
    public void Two_taps_with_nothing_captured_before_them_cancel_nothing_and_are_short_holds()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = TranslatingWithSounds(rig);
        var start = headphones.Handed.Length;

        TwoTaps(rig);
        rig.Advance(Ms(1000));

        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[start..]));
        Assert.Empty(rig.Withdrawn);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        Assert.Equal([1, 2], rig.Entries.Select(entry => entry.Number).Distinct());
        Assert.All(rig.Entries, entry => Assert.Null(entry.Outcome));

        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No speech was recognized.");
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No speech was recognized.");
        rig.Hold();
        VoiceTheOpenUtterance(rig, "three");

        Assert.Equal([1, 2], rig.Withdrawn);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
    }

    [Fact]
    public void Three_taps_with_nothing_captured_before_them_cancel_nothing_since_a_pair_is_spent_once_ended()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = TranslatingWithSounds(rig);
        var start = headphones.Handed.Length;

        TwoTaps(rig);
        rig.Advance(Ms(150));
        Tap(rig, 100);
        rig.Advance(Ms(1000));

        // The first tap's capture, still being recognized, was captured before the second and third taps: no pair.
        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[start..]));
        Assert.Empty(rig.Withdrawn);
        Assert.All(rig.Entries, entry => Assert.Null(entry.Outcome));
    }

    [Fact]
    public void In_open_mic_speech_still_being_captured_is_not_what_two_taps_cancel()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Ms(500));
        microphone.Feed([.. SpeechSamples.Vowels(3 * CapturedBlock.SampleRate), .. new float[CapturedBlock.SampleRate]]);
        rig.Advance(Ms(1000));
        Assert.Null(rig.Entry(1).Outcome);

        TwoTaps(rig);
        rig.Advance(Ms(3000));

        Assert.Empty(rig.Withdrawn);
        Assert.Single(rig.Given<RecognizeGiven>());
    }

    [Fact]
    public void Two_taps_after_the_voicing_ended_between_them_cancel_nothing()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = TranslatingWithSounds(rig);
        rig.Hold();
        rig.EndRecognize("one");
        rig.EndTranslate("ONE");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, Ms(250)));
        rig.Advance(Ms(50));
        Assert.NotNull(rig.Entry(1).Delay);
        var start = headphones.Handed.Length;

        Tap(rig, 100);
        rig.Advance(Ms(280));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Tap(rig, 100);
        rig.Advance(Ms(1000));

        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[start..]));
        Assert.Empty(rig.Withdrawn);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
    }

    [Fact]
    public void A_tap_then_a_real_hold_cancels_nothing_and_both_are_voiced_in_order_after_the_waiting_one()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = TranslatingWithSounds(rig);
        rig.Hold();
        rig.EndRecognize("one");
        var start = headphones.Handed.Length;

        Tap(rig, 100);
        Assert.Null(rig.Entry(1).Outcome);
        rig.Advance(Ms(150));
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(800));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(100));

        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[start..]));
        Assert.Empty(rig.Withdrawn);
        rig.EndTranslate("ONE");
        rig.EndSynthesize();
        rig.Advance(Ms(500));
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No speech was recognized.");
        VoiceTheOpenUtterance(rig, "three");

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal([2], rig.Withdrawn);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
    }

    [Theory]
    [InlineData(200, 300, 200, true)]
    [InlineData(201, 150, 100, false)]
    [InlineData(100, 150, 201, false)]
    [InlineData(100, 301, 100, false)]
    public void The_bounds_are_read_from_the_key_reports_instants(int firstHeld, int gap, int secondHeld, bool cancels)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        TranslatingWithSounds(rig);
        rig.Hold();
        rig.EndRecognize("one");

        TwoTaps(rig, firstHeld, gap, secondHeld);
        rig.Settle();

        Assert.Equal(cancels ? UtteranceOutcome.NotVoiced : null, rig.Entry(1).Outcome);
        Assert.Equal(cancels, rig.Withdrawn.Count > 0);
    }

    [Fact]
    public void One_tap_alone_changes_nothing_in_flight_and_three_taps_cancel_once()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = TranslatingWithSounds(rig);
        rig.Hold();
        rig.EndRecognize("one");
        Tap(rig, 100);
        rig.Advance(Ms(1000));
        Assert.Null(rig.Entry(1).Outcome);
        var start = headphones.Handed.Length;

        TwoTaps(rig);
        rig.Advance(Ms(150));
        Tap(rig, 100);
        rig.Advance(Ms(1000));

        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        HeardCues.AssertCue(ProductSound.Cancelled, Signals.Channel(headphones.Handed[start..], 2, 0), tolerance: 1e-4f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_hold_and_a_tap_are_captured_and_recognized_from_the_same_instants_whatever_the_setting(bool tapsCancel)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        TranslatingWithSounds(rig);
        Assert.True(rig.Settings.SetPushToTalkTapsCancel(tapsCancel).IsSaved);
        rig.Settle();

        // A tap: recognition is asked at its release, given exactly its 100 ms.
        Tap(rig, 100);
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal(1_600, rig.Given<RecognizeGiven>()[0].Samples.Length);
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No speech was recognized.");
        rig.Advance(Ms(1000));

        // A hold: the same, given its whole 800 ms.
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(800));
        rig.Release(HotkeyAction.PushToTalk);
        Assert.Equal(2, rig.Given<RecognizeGiven>().Count);
        Assert.Equal(12_800, rig.Given<RecognizeGiven>()[1].Samples.Length);
    }

    [Fact]
    public void A_first_tap_with_words_is_marked_not_voiced_and_one_failed_by_the_engine_stays_failed()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        TranslatingWithSounds(rig);
        rig.Hold();
        rig.EndRecognize("one");
        rig.EndTranslate("ONE");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, TimeSpan.FromSeconds(5)));
        rig.Advance(Ms(50));
        Assert.NotNull(rig.Entry(1).Delay);

        Tap(rig, 100);
        rig.EndRecognize("tapped");
        rig.Advance(Ms(150));
        Tap(rig, 100);
        rig.Advance(Ms(1000));

        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Equal("tapped", rig.Entry(2).RecognizedText);
        Assert.Equal([3], rig.Withdrawn);
    }

    [Fact]
    public void A_first_tap_failed_by_the_engine_keeps_its_failed_mark_and_the_cancel_asks_no_failure_sound()
    {
        // The tap's own failure sound is still playing when the taps cancel: what the cancel adds is heard as the
        // difference from the same run with the taps turned off.
        using var byTaps = new DirectionsRig { AcknowledgeEachEntry = true };
        using var withoutTaps = new DirectionsRig { AcknowledgeEachEntry = true };
        var heard = new List<float[]>();
        foreach (var (rig, taps) in new[] { (byTaps, true), (withoutTaps, false) })
        {
            var headphones = TranslatingWithSounds(rig);
            Assert.True(rig.Settings.SetPushToTalkTapsCancel(taps).IsSaved);
            rig.Settle();
            rig.Hold();
            rig.EndRecognize("one");
            rig.EndTranslate("ONE");
            rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, TimeSpan.FromSeconds(5)));
            rig.Advance(Ms(50));
            var start = headphones.Handed.Length;
            Tap(rig, 100);
            rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "The engine failed.");
            rig.Advance(Ms(150));
            Assert.Equal(UtteranceOutcome.Failed, rig.Entry(2).Outcome);
            Tap(rig, 100);
            rig.Advance(Ms(1000));
            heard.Add(Signals.Channel(headphones.Handed[start..], 2, 0));
        }

        Assert.Equal(UtteranceOutcome.CutShort, byTaps.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.Failed, byTaps.Entry(2).Outcome);
        Assert.Equal([3], byTaps.Withdrawn);
        var length = Math.Min(heard[0].Length, heard[1].Length);
        var added = heard[0][..length].Zip(heard[1][..length], (taps, none) => taps - none).ToArray();
        HeardCues.AssertCue(ProductSound.Cancelled, added, tolerance: 1e-4f);
    }

    [Fact]
    public void A_hold_pressed_at_once_after_two_taps_that_cancel_is_captured_and_voiced()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        TranslatingWithSounds(rig);
        rig.Hold();
        rig.EndRecognize("one");
        TwoTaps(rig);
        // The cancel abandoned this step; its result is discarded.
        rig.EndTranslate("ONE");

        rig.Press(HotkeyAction.PushToTalk);
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        rig.Advance(Ms(500));
        rig.Release(HotkeyAction.PushToTalk);
        VoiceTheOpenUtterance(rig, "four");

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(4).Outcome);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
    }

    [Fact]
    public void Two_taps_in_a_test_stop_its_voicing_and_leave_the_test_on()
    {
        using var rig = new DirectionsRig(withCable: false) { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ChooseHeadphones(rig);
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.Advance(Ms(1000));
        rig.Hold();
        rig.EndRecognize("one");
        rig.EndTranslate("ONE");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, TimeSpan.FromSeconds(5)));
        rig.Advance(Ms(50));
        Assert.NotNull(rig.Entry(1).Delay);

        TwoTaps(rig);
        rig.Advance(Ms(1000));

        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal([2, 3], rig.Withdrawn);
        Assert.True(rig.View.HeadphoneTest.Active);
    }

    [Theory]
    [InlineData(OutgoingMode.Off, ProductSound.WentOff)]
    [InlineData(OutgoingMode.PassThrough, ProductSound.EnteredPassThrough)]
    public void Outside_translating_with_no_test_each_tap_plays_the_modes_sound_and_nothing_is_cancelled(OutgoingMode mode, ProductSound sound)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = TranslatingWithSounds(rig);
        rig.Hold();
        rig.EndRecognize("one");
        Assert.True(rig.Switch(mode).Accepted);
        rig.Advance(Ms(1500));

        foreach (var _ in new[] { 1, 2 })
        {
            var start = headphones.Handed.Length;
            Tap(rig, 100);
            rig.Advance(Ms(150));
            HeardCues.AssertCue(sound, Signals.Channel(headphones.Handed[start..], 2, 0), tolerance: 1e-4f);
        }

        rig.Advance(Ms(1000));
        Assert.Equal(mode, rig.View.Mode);
        Assert.Empty(rig.Withdrawn);
        Assert.Single(rig.Entries.Select(entry => entry.Number).Distinct());
    }

    [Fact]
    public void In_open_mic_two_taps_cancel_a_waiting_utterance_and_capture_goes_on()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Ms(500));
        microphone.Feed([.. SpeechSamples.Vowels(CapturedBlock.SampleRate), .. new float[CapturedBlock.SampleRate]]);
        rig.Advance(Ms(2000));
        rig.EndRecognize("one");

        TwoTaps(rig);
        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);

        microphone.Feed([.. SpeechSamples.Vowels(CapturedBlock.SampleRate), .. new float[CapturedBlock.SampleRate]]);
        rig.Advance(Ms(2000));
        Assert.Equal(2, rig.Entries.Select(entry => entry.Number).Distinct().Count());
        Assert.Equal(2, rig.Given<RecognizeGiven>().Count);
    }

    [Fact]
    public void An_incoming_translation_playing_when_the_taps_cancel_plays_on()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(CapturedBlock.SampleRate), .. new float[CapturedBlock.SampleRate]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize("incoming");
        rig.EndTranslate("受信");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, TimeSpan.FromSeconds(3)));
        rig.Advance(Ms(200));
        Assert.NotNull(rig.Entry(1).Delay);
        rig.Hold();
        rig.EndRecognize("outgoing");

        TwoTaps(rig);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        rig.Advance(Ms(3500));

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
    }

    [Fact]
    public void With_only_a_speech_detection_failure_standing_two_taps_do_nothing()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        microphone.Feed([.. Enumerable.Repeat(float.NaN, 512)]);
        rig.Advance(Ms(800));
        Assert.NotNull(rig.View.SpeechDetectionFailure);

        TwoTaps(rig);

        Assert.NotNull(rig.View.SpeechDetectionFailure);
        Assert.True(rig.View.CancelCanAct);
    }

    [Fact]
    public async Task With_only_a_failed_preparation_standing_two_taps_cancel_nothing_and_each_tap_meets_it()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        using (var preparation = rig.Local.HoldPreparation())
        {
            var switching = rig.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.Translating));
            await preparation.Entered.WaitAsync(TimeSpan.FromSeconds(5));
            preparation.Finish(new StepFailure(FailureCause.EngineError, "The engine could not start."));
            Assert.True((await switching.WaitAsync(TimeSpan.FromSeconds(5))).Accepted);
            rig.WaitForView(view => view.Mode == OutgoingMode.Translating);
        }

        rig.Settle();
        Assert.True(rig.View.CancelCanAct);

        TwoTaps(rig);
        rig.Advance(Ms(500));

        // Each tap is the short hold it is: none is withdrawn as a cancel would withdraw it.
        Assert.Empty(rig.Withdrawn);
        Assert.Equal(2, rig.Entries.Select(entry => entry.Number).Distinct().Count());
    }

    [Fact]
    public void Two_taps_leave_exactly_what_the_cancel_hotkey_pressed_at_the_second_release_leaves()
    {
        using var byTaps = new DirectionsRig { AcknowledgeEachEntry = true };
        using var byHotkey = new DirectionsRig { AcknowledgeEachEntry = true };
        var heard = new List<float[]>();
        foreach (var (rig, taps) in new[] { (byTaps, true), (byHotkey, false) })
        {
            var headphones = TranslatingWithSounds(rig);
            Assert.True(rig.Settings.SetPushToTalkTapsCancel(taps).IsSaved);
            rig.Settle();
            rig.Hold();
            rig.EndRecognize("one");
            rig.EndTranslate("ONE");
            rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, TimeSpan.FromSeconds(5)));
            rig.Advance(Ms(50));
            rig.Hold();
            rig.EndRecognize("two");
            var start = headphones.Handed.Length;
            Tap(rig, 100);
            rig.Advance(Ms(150));
            rig.Press(HotkeyAction.PushToTalk);
            rig.Advance(Ms(100));
            if (!taps)
            {
                rig.Cancel();
            }

            rig.Release(HotkeyAction.PushToTalk);
            rig.Advance(Ms(1000));
            heard.Add(Signals.Channel(headphones.Handed[start..], 2, 0));
        }

        Assert.Equal(Outcomes(byHotkey), Outcomes(byTaps));
        Assert.Equal(byHotkey.Withdrawn, byTaps.Withdrawn);
        Assert.Equal(UtteranceOutcome.CutShort, byTaps.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, byTaps.Entry(2).Outcome);
        Assert.All(heard, samples => HeardCues.AssertCue(ProductSound.Cancelled, samples, tolerance: 1e-4f));
    }

    [Fact]
    public void Turned_off_the_taps_cancel_nothing_the_cancel_hotkey_still_does_and_turned_on_again_the_next_taps_do()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        TranslatingWithSounds(rig);
        Assert.True(rig.Settings.SetPushToTalkTapsCancel(false).IsSaved);
        rig.Settle();
        rig.Hold();
        rig.EndRecognize("one");

        TwoTaps(rig);
        rig.Advance(Ms(500));
        Assert.Null(rig.Entry(1).Outcome);
        rig.Cancel();
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);

        Assert.True(rig.Settings.SetPushToTalkTapsCancel(true).IsSaved);
        rig.Settle();
        rig.Hold();
        rig.EndRecognize("four");
        TwoTaps(rig);

        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(4).Outcome);
    }

    private static List<(int, UtteranceOutcome?)> Outcomes(DirectionsRig rig) =>
        rig.Entries.Select(entry => entry.Number).Distinct().Where(number => !rig.Withdrawn.Contains(number))
            .Select(number => (number, rig.Entry(number).Outcome)).ToList();

    private static void Tap(DirectionsRig rig, int heldMilliseconds)
    {
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(heldMilliseconds));
        rig.Release(HotkeyAction.PushToTalk);
    }

    private static void TwoTaps(DirectionsRig rig, int firstHeld = 100, int gap = 150, int secondHeld = 100)
    {
        Tap(rig, firstHeld);
        rig.Advance(Ms(gap));
        Tap(rig, secondHeld);
    }

    // Ends the steps of the one utterance whose recognition is open, then lets its clip play out whole.
    private static void VoiceTheOpenUtterance(DirectionsRig rig, string text)
    {
        rig.EndRecognize(text);
        rig.EndTranslate(text.ToUpperInvariant());
        rig.EndSynthesize();
        rig.Advance(Ms(1000));
    }

    // No sound silenced: the mode sound has played out before the check listens.
    private static StandInEndpoint TranslatingWithSounds(DirectionsRig rig)
    {
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Ms(1500));
        return headphones;
    }

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }
}
