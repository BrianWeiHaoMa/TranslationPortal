using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The view says a cancel can act exactly when a cancel handled then would stop, discard, end, or retry something
/// (G12), so the main window's control is never enabled to no effect: a hold, open-mic speech, an utterance in its
/// steps, waiting or being voiced, a test's utterance, a standing speech-detection failure, or a failed preparation no
/// utterance has met; never a clip already stopping, an incoming voice, or nothing at all.
/// </summary>
public sealed class CancelCanActTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void Translating_with_nothing_in_flight_a_cancel_cannot_act_and_one_changes_nothing_without_a_sound()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Second);
        Assert.False(rig.View.CancelCanAct);
        var start = headphones.Handed.Length;

        Assert.True(rig.Ask(Intent.Cancel()).Accepted);
        rig.Advance(Second);

        Assert.Empty(rig.Entries);
        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[start..]));
        Assert.False(rig.View.CancelCanAct);
    }

    [Fact]
    public void A_hold_being_captured_can_be_cancelled_and_the_cancel_ends_it()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.False(rig.View.CancelCanAct);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.2 * Second);
        Assert.True(rig.View.CancelCanAct);

        Assert.True(rig.Ask(Intent.Cancel()).Accepted);
        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Contains(1, rig.Withdrawn);
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        Assert.False(rig.View.CancelCanAct);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Second);
        Assert.Empty(rig.Given<RecognizeGiven>());
        Assert.False(rig.View.CancelCanAct);
    }

    [Fact]
    public void One_utterance_voiced_whole_is_cancellable_from_the_press_until_its_voice_ends_with_a_view_each_way()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        var before = rig.Views.Count;

        rig.Press(HotkeyAction.PushToTalk);
        Assert.True(rig.View.CancelCanAct);
        rig.Advance(0.3 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.05 * Second);
        Assert.True(rig.View.CancelCanAct);
        rig.EndRecognize("recognized");
        Assert.True(rig.View.CancelCanAct);
        rig.EndTranslate("translated");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, 0.5 * Second));
        rig.Advance(0.2 * Second);
        Assert.NotNull(rig.Entry(1).Delay);
        Assert.Null(rig.Entry(1).Outcome);
        Assert.True(rig.View.CancelCanAct);

        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.False(rig.View.CancelCanAct);
        var flags = rig.Views.Skip(before).Select(view => view.CancelCanAct).ToList();
        Assert.Equal([true, false], flags.Distinct().ToArray());
        Assert.True(flags.IndexOf(false) > flags.IndexOf(true));
    }

    [Fact]
    public void A_clip_already_stopping_with_nothing_waiting_is_not_cancellable_and_a_second_cancel_plays_nothing()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Hold();
        rig.EndRecognize("recognized");
        rig.EndTranslate("translated");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, 2 * Second));
        rig.Advance(0.3 * Second);
        Assert.NotNull(rig.Entry(1).Delay);
        Assert.True(rig.View.CancelCanAct);

        rig.Directions.HandKey(HotkeyAction.Cancel, KeyMotion.Press, rig.Clock.Now);
        rig.Settle();
        Assert.False(rig.View.CancelCanAct);
        rig.Advance(Second);
        var start = headphones.Handed.Length;
        var revisions = rig.Entries.Count;

        Assert.True(rig.Ask(Intent.Cancel()).Accepted);
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(revisions, rig.Entries.Count);
        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[start..]));
        Assert.False(rig.View.CancelCanAct);
    }

    [Fact]
    public void A_test_utterance_is_cancellable_the_cancel_leaves_the_test_on_and_an_idle_test_is_not()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.Advance(Second);
        Assert.True(rig.View.HeadphoneTest.Active);
        Assert.False(rig.View.CancelCanAct);

        rig.Press(HotkeyAction.PushToTalk);
        Assert.True(rig.View.CancelCanAct);
        rig.Advance(0.3 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.05 * Second);
        Assert.True(rig.View.CancelCanAct);

        Assert.True(rig.Ask(Intent.Cancel()).Accepted);

        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Contains(1, rig.Withdrawn);
        Assert.True(rig.View.HeadphoneTest.Active);
        Assert.False(rig.View.CancelCanAct);
    }

    [Fact]
    public void Open_mic_speech_detected_is_cancellable_and_the_cancel_discards_it()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(0.5 * Second);
        Assert.False(rig.View.CancelCanAct);

        microphone.Feed(SpeechSamples.Vowels(3 * Rate));
        rig.Advance(Second);
        Assert.Null(rig.Entry(1).Outcome);
        Assert.True(rig.View.CancelCanAct);

        Assert.True(rig.Ask(Intent.Cancel()).Accepted);

        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Contains(1, rig.Withdrawn);
        Assert.False(rig.View.CancelCanAct);
    }

    [Fact]
    public void A_standing_speech_detection_failure_is_cancellable_and_the_cancel_listens_again()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        microphone.Feed([.. Enumerable.Repeat(float.NaN, 512)]);
        rig.Advance(0.8 * Second);
        Assert.NotNull(rig.View.SpeechDetectionFailure);
        Assert.Empty(rig.Entries);
        Assert.True(rig.View.CancelCanAct);

        Assert.True(rig.Ask(Intent.Cancel()).Accepted);

        Assert.Null(rig.View.SpeechDetectionFailure);
        Assert.False(rig.View.CancelCanAct);
    }

    [Fact]
    public async Task A_failed_preparation_no_utterance_has_met_is_cancellable_and_the_cancel_takes_it()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        using (var preparation = rig.Local.HoldPreparation())
        {
            var switching = rig.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.Translating));
            await preparation.Entered.WaitAsync(5 * Second);
            preparation.Finish(new StepFailure(FailureCause.EngineError, "The engine could not start."));
            Assert.True((await switching.WaitAsync(5 * Second)).Accepted);
            rig.WaitForView(view => view.Mode == OutgoingMode.Translating);
        }

        rig.Settle();
        Assert.True(rig.View.CancelCanAct);

        Assert.True(rig.Ask(Intent.Cancel()).Accepted);
        Assert.False(rig.View.CancelCanAct);

        // The failure was taken: the next utterance is attempted rather than failed with it (the G5 entry).
        rig.Hold();
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Null(rig.Entry(1).Outcome);
    }

    [Fact]
    public void An_incoming_translation_playing_while_outgoing_is_idle_leaves_cancel_unable_to_act()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate), .. new float[Rate]]);
        rig.Advance(1.5 * Second);
        Assert.True(rig.View.CancelCanAct is false);
        rig.EndRecognize("incoming");
        rig.EndTranslate("受信");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, 2 * Second));
        rig.Advance(0.2 * Second);
        Assert.Equal(Direction.Incoming, rig.Entry(1).Direction);
        Assert.NotNull(rig.Entry(1).Delay);
        Assert.Null(rig.Entry(1).Outcome);

        Assert.False(rig.View.CancelCanAct);
    }

    [Fact]
    public void A_cancel_with_arguments_is_refused_and_changes_nothing()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.2 * Second);

        var answer = rig.Ask(new Intent(Intent.CancelName, new Dictionary<string, string> { ["what"] = "all" }));

        Assert.False(answer.Accepted);
        Assert.Null(rig.Entry(1).Outcome);
        Assert.True(rig.View.CancelCanAct);
    }

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }
}
