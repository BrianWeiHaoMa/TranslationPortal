using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Switching from Open mic to Push-to-talk across pause and maximum-length boundaries, including when a boundary falls
/// earlier inside the final 32 ms detector frame or in quiet (G6, G8, G9, G10, G26, G29).
/// </summary>
public sealed class OpenMicSwitchOutTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private const int Onset = 512;
    private const float FirstClip = -0.25f;
    private const float HoldClip = -0.5f;

    [Theory]
    [InlineData(201, 3000, 2180, false)]
    [InlineData(201, 3000, 2190, false)]
    [InlineData(201, 3000, 2220, false)]
    [InlineData(500, 3000, 2480, false)]
    [InlineData(500, 3000, 2490, false)]
    [InlineData(500, 3000, 2510, false)]
    [InlineData(800, 3000, 2780, false)]
    [InlineData(800, 3000, 2790, false)]
    [InlineData(800, 3000, 2810, false)]
    [InlineData(800, 15000, 15030, true)]
    [InlineData(800, 15000, 15036, true)]
    [InlineData(800, 15000, 15050, true)]
    public void Saving_push_to_talk_before_within_or_after_the_final_frame_stops_unheld_output_and_enables_holds(
        int pauseMs, int maximumMs, int saveAtMs, bool longMaximum)
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMicTranslating(rig, pauseMs, maximumMs, originalVolume: 0.5);
        microphone.Feed(longMaximum ? LongMaximumSignal() : PauseSignal());

        rig.Advance(Ms(saveAtMs));
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.PushToTalk).IsSaved);
        rig.Settle();
        rig.Advance(Ms(1000));

        Assert.Single(rig.Given<RecognizeGiven>());
        rig.EndRecognize("final open phrase");
        rig.EndTranslate("final open translation");
        rig.EndSynthesize(Clip(FirstClip));
        rig.Acknowledge(1);
        rig.Advance(Ms(1500));

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(OutgoingCaptureStyle.PushToTalk, rig.View.OutgoingSettings!.CaptureStyle);
        Assert.Equal(OutgoingCaptureStyle.PushToTalk, rig.View.OutgoingSettings!.EffectiveCaptureStyle);
        Assert.False(rig.View.MicrophoneMeter.Capturing);

        // Once Push-to-talk is effective, unheld microphone audio must not reach the virtual cable even at 50% original volume (G6, G8, G26).
        var cable = rig.Cable!;
        var unheldStart = cable.Handed.Length;
        microphone.Sound = _ => 0.125f;
        rig.Advance(Ms(500));
        Assert.Empty(Signals.NonSilent(cable.Handed[unheldStart..]));

        // The next push-to-talk hold captures normally and stops carrying raw mic audio on release (G8, G26).
        microphone.Sound = _ => 0.25f;
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(100));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        Assert.Equal(2, rig.Given<RecognizeGiven>().Count);
        rig.EndRecognize("held phrase");
        rig.EndTranslate("held translation");
        rig.EndSynthesize(Clip(HoldClip));
        rig.Acknowledge(2);
        rig.Advance(Ms(250));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);

        var afterRelease = cable.Handed.Length;
        microphone.Sound = _ => 0.125f;
        rig.Advance(Ms(200));
        Assert.Empty(Signals.NonSilent(cable.Handed[afterRelease..]));
    }

    [Theory]
    [InlineData(201, 3000, 2180, false)]
    [InlineData(201, 3000, 2190, false)]
    [InlineData(201, 3000, 2220, false)]
    [InlineData(500, 3000, 2480, false)]
    [InlineData(500, 3000, 2490, false)]
    [InlineData(500, 3000, 2510, false)]
    [InlineData(800, 15000, 15030, true)]
    [InlineData(800, 15000, 15036, true)]
    [InlineData(800, 15000, 15050, true)]
    public void Saving_push_to_talk_during_a_headphone_test_finishes_the_phrase_and_enables_the_next_hold(
        int pauseMs, int maximumMs, int saveAtMs, bool longMaximum)
    {
        using var rig = new DirectionsRig();
        var (microphone, headphones) = StartOpenMicHeadphoneTest(rig, pauseMs, maximumMs, originalVolume: 0.5);
        microphone.Feed(longMaximum ? LongMaximumSignal() : PauseSignal());

        rig.Advance(Ms(saveAtMs));
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.PushToTalk).IsSaved);
        rig.Settle();
        rig.Advance(Ms(1000));

        Assert.Single(rig.Given<RecognizeGiven>());
        rig.EndRecognize("final test phrase");
        rig.EndTranslate("final test translation");
        rig.EndSynthesize(Clip(FirstClip));
        rig.Acknowledge(1);
        rig.Advance(Ms(1500));

        Assert.True(rig.Entry(1).IsTest);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(OutgoingCaptureStyle.PushToTalk, rig.View.OutgoingSettings!.EffectiveCaptureStyle);
        Assert.True(rig.View.HeadphoneTest.Active);
        Assert.True(rig.View.HeadphoneTest.AwaitingHold);
        Assert.False(rig.View.HeadphoneTest.AwaitingSpeech);
        Assert.Contains(FirstClip, headphones.Handed);
        Assert.Empty(rig.ClipFrames());

        // Speech after the switch is ignored without a hold, and the next hold captures a test utterance (G8, G29).
        microphone.Sound = _ => 0.125f;
        rig.Advance(Ms(300));
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Empty(rig.ClipFrames());

        microphone.Sound = _ => 0.25f;
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(100));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));
        Assert.Equal(2, rig.Given<RecognizeGiven>().Count);
        rig.EndRecognize("held test phrase");
        rig.EndTranslate("held test translation");
        rig.EndSynthesize(Clip(HoldClip));
        rig.Acknowledge(2);
        rig.Advance(Ms(250));
        Assert.True(rig.Entry(2).IsTest);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Contains(HoldClip, headphones.Handed);
        Assert.Empty(rig.ClipFrames());
    }

    [Fact]
    public void Speech_resuming_after_a_quiet_maximum_cut_and_save_is_not_admitted_even_in_the_same_block()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMicTranslating(rig, pauseMs: 800, maximumMs: 15000, originalVolume: 0.5);
        // 14.5 s of speech, quiet across the 15,032 ms maximum and frame end (15,040 ms), then fresh speech starting at 15,040 ms.
        float[] signal =
        [
            .. SpeechSamples.Vowels(16 * 14_500),
            .. new float[16 * 540],
            .. SpeechSamples.Vowels(Rate),
            .. new float[Rate],
        ];
        microphone.Feed(signal);

        rig.Advance(Ms(15036));
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.PushToTalk).IsSaved);
        rig.Settle();
        rig.Advance(Ms(2000));

        // Only the phrase begun before the save is recognized; speech resuming after the save at 15,040 ms stays out.
        Assert.Equal([1], rig.Entries.Select(entry => entry.Number).Distinct());
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal(OutgoingCaptureStyle.PushToTalk, rig.View.OutgoingSettings!.EffectiveCaptureStyle);
        rig.EndRecognize("first");
        rig.EndTranslate("first translation");
        rig.EndSynthesize(Clip(FirstClip));
        rig.Acknowledge(1);
        rig.Advance(Ms(300));
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal([1], rig.Entries.Select(entry => entry.Number).Distinct());

        var unheldStart = rig.Cable!.Handed.Length;
        microphone.Sound = _ => 0.125f;
        rig.Advance(Ms(300));
        Assert.Empty(Signals.NonSilent(rig.Cable.Handed[unheldStart..]));
    }

    [Fact]
    public void Continuous_speech_without_a_pending_switch_still_continues_across_maximum_cuts_in_both_routes()
    {
        using (var translating = new DirectionsRig { AcknowledgeEachEntry = true })
        {
            var microphone = StartOpenMicTranslating(translating, pauseMs: 800, maximumMs: 1000, originalVolume: 0);
            var signal = SpeechSamples.Vowels(2 * Rate);
            microphone.Feed(signal);
            translating.Advance(Ms(1200));

            Assert.Equal(signal[Onset..(Onset + Rate)], translating.EndRecognize("one").Samples);
            translating.EndTranslate("one");
            translating.EndSynthesize(Clip(FirstClip));
            translating.Advance(Ms(1800));
            Assert.Equal(2, translating.Given<RecognizeGiven>().Count);
            Assert.Equal(signal[(Onset + Rate)..], translating.EndRecognize("two").Samples.Take(Rate - Onset));
            translating.EndTranslate("two");
            translating.EndSynthesize(Clip(HoldClip));
            translating.Advance(Ms(400));
            Assert.Equal(OutgoingCaptureStyle.OpenMic, translating.View.OutgoingSettings!.EffectiveCaptureStyle);
            Assert.Equal(UtteranceOutcome.Voiced, translating.Entry(1).Outcome);
            Assert.Equal(UtteranceOutcome.Voiced, translating.Entry(2).Outcome);
        }

        using (var testing = new DirectionsRig { AcknowledgeEachEntry = true })
        {
            var (microphone, headphones) = StartOpenMicHeadphoneTest(testing, pauseMs: 800, maximumMs: 1000, originalVolume: 0);
            microphone.Feed(SpeechSamples.Vowels(2 * Rate));
            testing.Advance(Ms(1200));

            testing.EndRecognize("test one");
            testing.EndTranslate("test one");
            testing.EndSynthesize(Clip(FirstClip));
            testing.Advance(Ms(1800));
            Assert.Equal(2, testing.Given<RecognizeGiven>().Count);
            testing.EndRecognize("test two");
            testing.EndTranslate("test two");
            testing.EndSynthesize(Clip(HoldClip));
            testing.Advance(Ms(400));
            Assert.Equal(OutgoingCaptureStyle.OpenMic, testing.View.OutgoingSettings!.EffectiveCaptureStyle);
            Assert.True(testing.View.HeadphoneTest.AwaitingSpeech);
            Assert.Contains(FirstClip, headphones.Handed);
            Assert.Contains(HoldClip, headphones.Handed);
            Assert.Empty(testing.ClipFrames());
        }
    }

    private static float[] PauseSignal()
    {
        var vowels = SpeechSamples.Vowels(12_288);
        return [.. new float[5120], .. vowels, .. new float[2048], .. vowels, .. new float[16_000]];
    }

    private static float[] LongMaximumSignal() => [.. SpeechSamples.Vowels(16 * 14_500), .. new float[24_000]];

    private static StandInEndpoint StartOpenMicTranslating(DirectionsRig rig, int pauseMs, int maximumMs, double originalVolume)
    {
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(pauseMs).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(maximumMs).IsSaved);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(originalVolume).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        return microphone;
    }

    private static (StandInEndpoint Microphone, StandInEndpoint Headphones) StartOpenMicHeadphoneTest(
        DirectionsRig rig, int pauseMs, int maximumMs, double originalVolume)
    {
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(pauseMs).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(maximumMs).IsSaved);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(originalVolume).IsSaved);
        rig.Settle();
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.WaitForView(view => view.HeadphoneTest.AwaitingSpeech);
        return (microphone, headphones);
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private static SynthesizedClip Clip(float level) => new(Signals.Constant(level, Ms(100), 48_000), 48_000);
}
