using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Why an utterance was not voiced, carried on the entry Directions publishes (G18, R1): a cancel (G12), its direction
/// or test ending (G12, G13, G21, G29), or a lag limit (G15, G27), given in the very revision that gives the outcome, and
/// nothing on an entry voiced, cut short or failed. Through Directions with Audio at its Windows edge.
/// </summary>
public sealed class DirectionsNotVoicedReasonTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void A_cancel_marks_the_waiting_utterance_cancelled_and_the_one_it_cut_short_with_no_reason()
    {
        using var rig = Translating();
        TwoWhole(rig);
        rig.Acknowledge(1);
        rig.Advance(0.3 * Second);

        rig.Cancel();
        rig.Advance(2 * Second);

        Assert.Equal((UtteranceOutcome.CutShort, (NotVoicedReason?)null), Outcome(rig, 1));
        AssertNotVoicedOnce(rig, 2, NotVoicedReason.Cancelled);
    }

    [Fact]
    public void A_cancel_that_stops_a_clip_before_its_first_sample_plays_marks_it_cancelled()
    {
        using var rig = Translating();
        rig.Hold();
        rig.EndRecognize("一つ目");
        rig.EndTranslate("First");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.2f, Second));
        rig.Acknowledge(1);

        rig.Cancel();
        rig.Advance(Second);

        Assert.Null(rig.Entry(1).Delay);
        AssertNotVoicedOnce(rig, 1, NotVoicedReason.Cancelled);
    }

    [Fact]
    public void Leaving_translating_by_the_users_switch_marks_what_waits_ended()
    {
        using var rig = Translating();
        rig.Hold();
        rig.EndRecognize("一つ目");

        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.Advance(Second);

        AssertNotVoicedOnce(rig, 1, NotVoicedReason.Ended);
    }

    [Fact]
    public void Leaving_translating_because_the_virtual_microphone_went_missing_marks_what_waits_ended()
    {
        using var rig = Translating();
        rig.Hold();
        rig.EndRecognize("一つ目");

        rig.Cable!.Remove();
        rig.Settle();
        rig.Advance(Second);

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        AssertNotVoicedOnce(rig, 1, NotVoicedReason.Ended);
    }

    [Fact]
    public void The_outgoing_lag_limit_marks_an_utterance_past_it_whether_directions_or_audio_finds_it_late()
    {
        using var rig = Translating(lagLimitMilliseconds: 2000);

        // Waiting for the page past its latest start: Directions skips it.
        var first = rig.Hold();
        rig.EndRecognize("一つ目");
        rig.EndTranslate("First");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.2f, 0.2 * Second));
        rig.Advance(first + (2.1 * Second) - rig.Clock.Now);
        AssertNotVoicedOnce(rig, 1, NotVoicedReason.PastLagLimit);

        // Handed over at its deadline: the cable's next frame is already later, so Audio expires it.
        var second = rig.Hold();
        rig.EndRecognize("二つ目");
        rig.EndTranslate("Second");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.2f, 0.2 * Second));
        rig.Clock.Advance(second + (2 * Second) - rig.Clock.Now);
        rig.Acknowledge(2);
        rig.Advance(0.5 * Second);
        AssertNotVoicedOnce(rig, 2, NotVoicedReason.PastLagLimit);
    }

    [Fact]
    public void The_incoming_lag_limit_marks_an_utterance_past_it()
    {
        using var rig = new DirectionsRig();
        var (app, _) = rig.MakeIncomingReady(lagLimitMilliseconds: 2000, silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.EndRecognize("first late");
        rig.EndTranslate("遅れ");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, TimeSpan.FromMilliseconds(200)));
        rig.Advance(TimeSpan.FromMilliseconds(2100));

        AssertNotVoicedOnce(rig, 1, NotVoicedReason.PastLagLimit);
    }

    [Fact]
    public void Turning_incoming_off_marks_the_utterance_waiting_and_the_clip_stopped_before_it_played_ended()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000], .. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(2500));
        rig.EndRecognize("queued clip");
        rig.EndTranslate("キュー");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.3f, TimeSpan.FromMilliseconds(400)));
        Assert.True(rig.SwitchIncoming(false).Accepted);
        rig.Advance(TimeSpan.FromMilliseconds(100));

        Assert.Null(rig.Entry(1).Delay);
        AssertNotVoicedOnce(rig, 1, NotVoicedReason.Ended);
        AssertNotVoicedOnce(rig, 2, NotVoicedReason.Ended);
    }

    [Fact]
    public void A_tests_end_marks_its_waiting_utterance_ended_and_a_cancel_during_it_cancelled()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        Assert.True(Ask(rig, Intent.StartHeadphoneTestName).Accepted);
        VoiceHold(rig, 1);
        rig.Cancel();
        rig.Advance(Second);
        AssertNotVoicedOnce(rig, 1, NotVoicedReason.Cancelled);

        VoiceHold(rig, 2);
        Assert.True(Ask(rig, Intent.StopHeadphoneTestName).Accepted);
        rig.Advance(Second);
        AssertNotVoicedOnce(rig, 2, NotVoicedReason.Ended);
        Assert.True(rig.Entry(2).IsTest);
    }

    [Fact]
    public void A_listening_utterance_dropped_as_incoming_turns_on_gives_no_reason_since_listening_voices_nothing()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        rig.Settle();
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));

        Assert.True(rig.SwitchIncoming(true).Accepted);

        Assert.Equal((UtteranceOutcome.NotVoiced, (NotVoicedReason?)null), Outcome(rig, 1));
    }

    [Fact]
    public void A_voiced_or_failed_utterance_carries_no_reason()
    {
        using var rig = Translating();
        rig.AcknowledgeEachEntry = true;
        rig.Hold();
        rig.EndRecognize("一つ目");
        rig.EndTranslate("First");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.2f, 0.2 * Second));
        rig.Advance(Second);
        rig.Hold();
        rig.EndRecognize("二つ目");
        rig.FailStep<TranslateGiven>(FailureCause.EngineError, "The engine could not translate this.");
        rig.Advance(Second);

        Assert.Equal((UtteranceOutcome.Voiced, (NotVoicedReason?)null), Outcome(rig, 1));
        Assert.Equal((UtteranceOutcome.Failed, (NotVoicedReason?)null), Outcome(rig, 2));
    }

    /// <summary>
    /// Entry <paramref name="number"/> is not voiced for <paramref name="reason"/>, given in the revision that gave the
    /// outcome, after which it was revised no more (G18).
    /// </summary>
    private static void AssertNotVoicedOnce(DirectionsRig rig, int number, NotVoicedReason reason)
    {
        var finished = rig.Entries.Where(entry => entry.Number == number && entry.Outcome is not null).ToList();
        var only = Assert.Single(finished);
        Assert.Equal((UtteranceOutcome.NotVoiced, (NotVoicedReason?)reason), (only.Outcome, only.WhyNotVoiced));
    }

    private static (UtteranceOutcome?, NotVoicedReason?) Outcome(DirectionsRig rig, int number) =>
        (rig.Entry(number).Outcome, rig.Entry(number).WhyNotVoiced);

    private static DirectionsRig Translating(int? lagLimitMilliseconds = null)
    {
        var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingLagLimitMilliseconds(lagLimitMilliseconds).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        return rig;
    }

    private static void TwoWhole(DirectionsRig rig)
    {
        rig.Hold();
        rig.Hold();
        rig.EndRecognize("一つ目");
        rig.EndTranslate("First");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.2f, 2 * Second));
        rig.EndRecognize("二つ目");
        rig.EndTranslate("Second");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.6f, 0.5 * Second));
    }

    private static void VoiceHold(DirectionsRig rig, int number)
    {
        rig.Hold();
        rig.EndRecognize($"recognized {number}");
        rig.EndTranslate($"translated {number}");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, TimeSpan.FromMilliseconds(200)));
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(100));
    }

    private static IntentAnswer Ask(DirectionsRig rig, string name) => rig.Ask(new Intent(name, new Dictionary<string, string>()));

    private static void ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
    }
}
