using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// A cancel, by its hotkey or its intent, and leaving translating, by a switch or because something went missing, stop
/// the voice being played and discard what waits (G12, G21, the "Whole, in order" entry): the interrupted utterance cut
/// short, or not voiced when Audio reported no start for it, the discarded ones not voiced, and nothing revived later.
/// </summary>
public sealed class DirectionsCancelTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    // Audio drops what it had not handed to the endpoint when the gain becomes 0 (the G6 entry): a few blocks at most.
    private static readonly TimeSpan DroppedTail = TimeSpan.FromMilliseconds(40);

    public enum CancelBy
    {
        Hotkey,
        Intent,
    }

    public enum GoneMissing
    {
        Microphone,
        Profile,
        VirtualMicrophone,
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_cancelled_hold_stays_silent_until_release_when_open_mic_is_saved(bool saveBeforeCancel)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Press(HotkeyAction.PushToTalk);
        microphone.Feed(Signals.Constant(0.125f, 0.4 * Second, 16_000));
        rig.Advance(0.4 * Second);
        Assert.NotEmpty(rig.ClipFrames());
        if (saveBeforeCancel)
        {
            SaveOpenMic();
        }

        var handedBefore = rig.Cable!.FramesHanded;
        rig.Cancel();
        if (!saveBeforeCancel)
        {
            SaveOpenMic();
        }

        microphone.Feed(SpeechSamples.Vowels(19_200));
        rig.Advance(1.2 * Second);
        Assert.DoesNotContain(After(rig, handedBefore), sample => sample != 0f);
        Assert.Empty(rig.Given<RecognizeGiven>());
        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Contains(1, rig.Withdrawn);
        Assert.DoesNotContain(rig.Entries, entry => entry.Number > 1);

        rig.Release(HotkeyAction.PushToTalk);
        var fresh = SpeechSamples.Vowels(20_000);
        microphone.Feed(fresh);
        rig.Advance(1.2 * Second);
        Assert.Equal(fresh[512..16_512], Assert.Single(rig.Given<RecognizeGiven>()).Samples);

        void SaveOpenMic()
        {
            Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
            rig.Settle();
        }
    }

    [Theory]
    [InlineData(CancelBy.Hotkey)]
    [InlineData(CancelBy.Intent)]
    public void A_cancel_while_one_clip_plays_and_another_waits_stops_the_voice_discards_the_waiting_one_and_stays_translating(CancelBy by)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        TwoWhole(rig);
        rig.Acknowledge(1);
        rig.Advance(0.3 * Second);
        Assert.NotEmpty(rig.ClipFrames());

        var handedBefore = rig.Cable!.FramesHanded;
        Cancel(rig, by);
        rig.Advance(2 * Second);

        Assert.All(After(rig, handedBefore), sample => Assert.Equal(0f, sample));
        Assert.DoesNotContain(rig.ClipFrames(), sample => sample > 0.3f);
        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(("一つ目", "First"), (rig.Entry(1).RecognizedText, rig.Entry(1).TranslatedText));
        Assert.NotNull(rig.Entry(1).Delay);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);

        rig.Hold();
        rig.AcknowledgeEachEntry = true;
        rig.EndRecognize("三つ目");
        rig.EndTranslate("Third");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.8f, 0.5 * Second));
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
        Assert.Contains(rig.ClipFrames(), sample => sample > 0.7f);
    }

    [Fact]
    public void A_clip_whole_while_a_stopped_one_still_plays_out_what_the_endpoint_had_waits_for_its_end()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        rig.Switch(OutgoingMode.Translating);
        TwoWhole(rig);
        rig.Acknowledge(1);
        rig.Advance(0.3 * Second);
        rig.Cancel();
        rig.AcknowledgeEachEntry = true;

        // Within the endpoint's render-ahead of the stop, a new hold's clip is whole before the stopped one has ended.
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(StandInAudioEdge.Period);
        rig.Release(HotkeyAction.PushToTalk);
        rig.EndRecognize("三つ目");
        rig.EndTranslate("Third");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.8f, 0.5 * Second));
        Assert.Null(rig.Entry(1).Outcome);
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
        var frames = Signals.Channel(rig.Cable!.HandedToEveryStream, 2, 0);
        var third = Signals.FirstAbove(frames, 0.7f);
        Assert.True(third > Signals.LastAbove(frames.AsSpan(0, third), 0.1f), "The new clip overlapped the stopped one.");
    }

    [Fact]
    public void A_cancel_once_every_frame_of_the_clip_was_handed_to_the_endpoint_leaves_it_voiced()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.AcknowledgeEachEntry = true;
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize();
        for (var period = 0; period < 100 && !ClipWhollyHanded(rig); period++)
        {
            rig.Advance(StandInAudioEdge.Period);
        }

        Assert.True(ClipWhollyHanded(rig));
        Assert.Null(rig.Entry(1).Outcome);
        rig.Cancel();
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        rig.Hold();
        rig.EndRecognize("次の発言");
        Assert.Equal(
            [new ConversationTurn(Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right")],
            rig.EndTranslate("The next turn").Conversation);
    }

    [Fact]
    public void A_clip_that_already_played_whole_stays_voiced_and_one_stopped_before_audio_reports_its_start_is_not_voiced()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        TwoWhole(rig);
        rig.Acknowledge(1);
        rig.Advance(2.5 * Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);

        // The second is handed over as the first ends, and cancelled before any period has played it.
        rig.Acknowledge(2);
        rig.Cancel();
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Null(rig.Entry(2).Delay);
        Assert.DoesNotContain(rig.ClipFrames(), sample => sample > 0.3f);
    }

    [Theory]
    [InlineData(CancelBy.Hotkey)]
    [InlineData(CancelBy.Intent)]
    public void A_cancel_during_a_hold_ends_it_there_and_nothing_captured_later_is_carried_or_translated_until_a_new_press(CancelBy by)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(1.0).IsSaved);
        rig.Switch(OutgoingMode.Translating);
        var fedFrom = microphone.Feed(Signals.Stereo(Signals.Ramp(48_000 * 4)));
        rig.Advance(0.2 * Second);

        var pressedAt = rig.Clock.Now;
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.5 * Second);
        var cancelledAt = rig.Clock.Now;
        Cancel(rig, by);
        rig.Advance(0.5 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.5 * Second);

        var carried = rig.CarriedCaptureInstants(fedFrom, gain: 1.0);
        Assert.All(carried, at => Assert.True(at >= pressedAt && at < cancelledAt, $"A sample captured {(at - cancelledAt).TotalMilliseconds} ms after the cancel was carried."));
        Assert.True(carried.Count >= (0.5 * Second - DroppedTail).TotalSeconds * 48_000, $"Only {carried.Count} frames of the hold were carried.");
        Assert.Empty(rig.Given<RecognizeGiven>());
        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Contains(1, rig.Withdrawn);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);

        var pressedAgainAt = rig.Clock.Now;
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.5 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.2 * Second);
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Contains(rig.CarriedCaptureInstants(fedFrom, gain: 1.0), at => at >= pressedAgainAt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_step_ending_and_an_acknowledgment_after_the_utterance_was_discarded_revive_nothing(bool byLeavingTranslating)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        var carrying = rig.Entry(1).Revision;

        if (byLeavingTranslating)
        {
            rig.Press(HotkeyAction.PassThrough);
            Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        }
        else
        {
            rig.Cancel();
        }

        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        var revisions = rig.Entries.Count;
        Assert.True(rig.OpenStep<SynthesizeGiven>().IsAbandoned);
        rig.EndSynthesize();
        rig.Acknowledge(1, carrying);
        rig.Acknowledge(1);
        rig.Advance(Second);

        Assert.Empty(rig.ClipFrames());
        Assert.Equal(revisions, rig.Entries.Count);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
    }

    [Theory]
    [InlineData(CancelBy.Hotkey)]
    [InlineData(CancelBy.Intent)]
    public void A_cancel_in_pass_through_leaves_the_microphone_carried_unchanged(CancelBy by)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.PassThrough);
        var fedFrom = microphone.Feed(Signals.Stereo(Signals.Ramp(48_000)));
        rig.Advance(0.3 * Second);
        Cancel(rig, by);
        rig.Advance(Second);

        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        var carried = rig.CarriedCaptureInstants(fedFrom, gain: 1.0);
        Assert.Equal(48_000, carried.Count);
        Assert.Equal(Enumerable.Range(0, 48_000).Select(frame => fedFrom.PlusFrames(frame, 48_000)), carried);
    }

    [Fact]
    public void Leaving_translating_mid_voice_stops_it_carries_the_microphone_from_then_and_never_hands_a_clip_whole_after()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.AcknowledgeEachEntry = true;
        rig.Switch(OutgoingMode.Translating);
        microphone.Feed(Signals.Constant(0.05f, 6 * Second, 48_000, 2));
        rig.Hold();
        rig.Hold();
        rig.EndRecognize("一つ目");
        rig.EndTranslate("First");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.2f, 2 * Second));
        rig.EndRecognize("二つ目");
        rig.EndTranslate("Second");
        rig.Advance(0.3 * Second);

        var handedBefore = rig.Cable!.FramesHanded;
        rig.Press(HotkeyAction.PassThrough);
        rig.EndSynthesize(DirectionsRig.ClipAt(0.6f, Second));
        rig.Advance(2 * Second);

        var after = After(rig, handedBefore);
        Assert.DoesNotContain(after, sample => sample > 0.1f);
        Assert.True(after.Count(sample => Math.Abs(sample - 0.05f) < 0.001f) >= 1.9 * 48_000, "The microphone was not carried after the switch.");
        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
    }

    [Theory]
    [InlineData(GoneMissing.Microphone)]
    [InlineData(GoneMissing.Profile)]
    [InlineData(GoneMissing.VirtualMicrophone)]
    public void Something_going_missing_while_a_clip_plays_stops_it_discards_the_waiting_one_and_sends_the_mode_to_off(GoneMissing gone)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        var profile = rig.Settings.Current.SelectedProfileId!;
        rig.Switch(OutgoingMode.Translating);
        TwoWhole(rig);
        rig.Acknowledge(1);
        rig.Acknowledge(2);
        rig.Advance(0.3 * Second);
        var handedBefore = rig.Cable!.FramesHanded;

        switch (gone)
        {
            case GoneMissing.Microphone:
                microphone.Remove();
                break;
            case GoneMissing.Profile:
                Assert.True(rig.Settings.DeleteProfile(profile).IsSaved);
                break;
            default:
                rig.Cable.Remove();
                break;
        }

        rig.Settle();
        rig.Advance(2 * Second);

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.All(After(rig, handedBefore), sample => Assert.Equal(0f, sample));
        Assert.DoesNotContain(rig.ClipFrames(), sample => sample > 0.3f);
        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
    }

    /// <summary>Two utterances, each whole and unacknowledged: the first's clip 2 s at 0.2, the second's 0.5 s at 0.6.</summary>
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

    /// <summary>Whether the clip's last frame was handed to the endpoint: with the microphone silent, silence follows it.</summary>
    private static bool ClipWhollyHanded(DirectionsRig rig)
    {
        var frames = Signals.Channel(rig.Cable!.HandedToEveryStream, 2, 0);
        var last = Array.FindLastIndex(frames, sample => sample != 0);
        return last >= 0 && last < frames.Length - 1;
    }

    private static void Cancel(DirectionsRig rig, CancelBy by)
    {
        if (by == CancelBy.Hotkey)
        {
            rig.Cancel();
        }
        else
        {
            Assert.True(rig.Ask(Intent.Cancel()).Accepted);
        }
    }

    /// <summary>
    /// One channel of what was handed to the virtual microphone after its first <paramref name="handedBefore"/> frames:
    /// once a clip is stopped Audio hands the endpoint nothing more of it (Composition Audio).
    /// </summary>
    private static List<float> After(DirectionsRig rig, int handedBefore) =>
        Signals.Channel(rig.Cable!.HandedToEveryStream, 2, 0).Skip(handedBefore).ToList();
}
