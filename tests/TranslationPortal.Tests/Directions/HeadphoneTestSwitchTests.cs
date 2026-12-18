using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The headphone test as a switch (G29): on until the user turns it off, the outgoing direction leaves off, or
/// something it needs goes missing, across every utterance, failure, cancel (G12) and edit in between.
/// </summary>
public sealed class HeadphoneTestSwitchTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void Ten_holds_are_each_a_voiced_test_under_the_choices_saved_before_each()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        var profile = rig.Settings.Current.SelectedProfile!;
        Assert.True(Start(rig).Accepted);

        for (var hold = 1; hold <= 10; hold++)
        {
            if (hold == 2)
            {
                Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
            }
            else if (hold == 3)
            {
                Assert.True(rig.Settings.EditProfile(profile.Id, profile.Name, profile.UserLanguage, profile.CallLanguage, "Edited context").IsSaved);
            }

            rig.Settle();
            rig.Hold();
            rig.EndRecognize($"recognized {hold}");
            var translation = rig.EndTranslate($"translated {hold}");
            var synthesis = rig.EndSynthesize(new SynthesizedClip(Signals.Constant(0.25f, TimeSpan.FromMilliseconds(200), 48_000), 48_000));
            rig.Advance(Second);

            Assert.True(rig.Entry(hold).IsTest);
            Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(hold).Outcome);
            Assert.Equal(hold >= 2 ? "en-voice-2" : "en-voice-1", synthesis.Voice);
            Assert.Equal(hold >= 3 ? "Edited context" : profile.Context, translation.Context);
            Assert.True(rig.View.HeadphoneTest.AwaitingHold);
        }

        Assert.Contains(0.25f, headphones.Handed);
        Assert.Empty(rig.ClipFrames());
        Assert.Equal(0, rig.View.RecentConversation.Count);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
    }

    [Fact]
    public void Open_mic_keeps_testing_past_a_failure_and_a_maximum_length_cut()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        rig.Settle();
        Assert.True(Start(rig).Accepted);

        // One long stretch: cut at the maximum, and its continuation is a second test utterance (G10).
        mic.Feed(SpeechSamples.Vowels(Rate * 3 / 2));
        rig.Advance(TimeSpan.FromMilliseconds(2500));
        rig.FailStep<RecognizeGiven>(FailureCause.ProviderUnreachable, "Could not reach the provider.");
        rig.Settle();
        VoiceOpenStep(rig, "continued");
        rig.Advance(Second);

        mic.Feed(SpeechSamples.Vowels(Rate / 2));
        rig.Advance(TimeSpan.FromMilliseconds(2500));
        VoiceOpenStep(rig, "later");
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
        Assert.All(rig.Entries, entry => Assert.True(entry.IsTest));
        Assert.True(rig.View.HeadphoneTest.AwaitingSpeech);
        Assert.Empty(rig.ClipFrames());
        Assert.Equal(0, rig.View.RecentConversation.Count);
    }

    [Fact]
    public void Turning_the_test_off_cuts_its_voice_and_discards_what_waits_but_leaves_incoming_on()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.SwitchIncoming(true).Accepted);
        rig.WaitForView(view => view.Incoming.On);
        Assert.True(Start(rig).Accepted);
        rig.WaitForView(view => view.HeadphoneTest.AwaitingHold);
        VoiceHold(rig, 1, TimeSpan.FromSeconds(3));
        rig.Advance(TimeSpan.FromMilliseconds(200));
        VoiceHold(rig, 2, TimeSpan.FromMilliseconds(200));

        Assert.True(Stop(rig).Accepted);
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.True(rig.View.Incoming.On);
        rig.Hold();
        Assert.Null(rig.Entries.LastOrDefault(entry => entry.Number == 3));
    }

    [Fact]
    public async Task Turning_a_pending_test_off_leaves_the_preparation_incoming_shares()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.MakeIncomingReady(silenceModeSounds: true);
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(Start(rig).Accepted);
        var shared = await preparation.Entered.WaitAsync(EventWait.Limit);
        Assert.True(DirectionsRig.AnswerTo(rig.Directions.HandIntent(Intent.SwitchIncoming(true))).Accepted);

        Assert.True(Stop(rig).Accepted);
        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.False(shared.IsCancellationRequested);
        preparation.Finish();
        rig.WaitForView(view => view.Incoming.On);
        rig.Hold();

        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.Empty(rig.Entries);
    }

    [Fact]
    public void A_refused_switch_out_of_off_keeps_the_test_and_a_committed_one_ends_it()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        Assert.True(Start(rig).Accepted);
        VoiceHold(rig, 1, TimeSpan.FromMilliseconds(200), acknowledge: false);

        rig.Cable!.Remove();
        rig.Settle();
        Assert.False(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.True(rig.View.HeadphoneTest.Active);
        Assert.Null(rig.Entry(1).Outcome);

        rig.Cable.Return();
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.Advance(Second);
        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
    }

    [Theory]
    [InlineData("headphones")]
    [InlineData("engine")]
    public void Losing_a_prerequisite_ends_the_test_and_discards_its_waiting_utterance(string lost)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(Start(rig).Accepted);
        VoiceHold(rig, 1, TimeSpan.FromMilliseconds(200), acknowledge: false);

        if (lost == "headphones")
        {
            headphones.Remove();
        }
        else
        {
            rig.Local.SetReady(false);
        }

        rig.Settle();
        rig.Advance(Second);
        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        Assert.Equal(false, rig.View.HeadphoneTest.Setback?.Refused);
    }

    [Fact]
    public void A_cancel_cuts_and_discards_test_work_ends_the_hold_and_leaves_the_test_on()
    {
        using var rig = new DirectionsRig();
        var mic = rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        Assert.True(Start(rig).Accepted);
        VoiceHold(rig, 1, TimeSpan.FromSeconds(3));
        rig.Advance(TimeSpan.FromMilliseconds(200));
        VoiceHold(rig, 2, TimeSpan.FromMilliseconds(200));
        rig.Press(HotkeyAction.PushToTalk);
        mic.Sound = _ => 0.25f;
        rig.Advance(TimeSpan.FromMilliseconds(200));

        rig.Cancel();
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Contains(3, rig.Withdrawn);
        Assert.True(rig.View.HeadphoneTest.AwaitingHold);

        // The rest of the cancelled hold is neither captured nor translated (G12).
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Second);
        Assert.Null(rig.Entries.LastOrDefault(entry => entry.Number == 4));
        Assert.Equal(2, rig.Given<RecognizeGiven>().Count);

        rig.Hold();
        Assert.True(rig.Entry(4).IsTest);
        Assert.Equal(3, rig.Given<RecognizeGiven>().Count);
        Assert.Empty(rig.ClipFrames());
    }

    [Fact]
    public void Releasing_a_cancelled_test_hold_after_the_test_is_off_starts_no_capture()
    {
        using var rig = new DirectionsRig();
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ChooseHeadphones(rig);
        Assert.True(Start(rig).Accepted);
        rig.Press(HotkeyAction.PushToTalk);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        rig.Settle();
        rig.Cancel();
        Assert.True(Stop(rig).Accepted);

        rig.Release(HotkeyAction.PushToTalk);
        mic.Feed(SpeechSamples.Vowels(Rate));
        rig.Advance(TimeSpan.FromMilliseconds(2000));

        Assert.False(rig.View.MicrophoneMeter.Capturing);
        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Equal([1], rig.Withdrawn);
        Assert.Single(rig.Entries.Select(entry => entry.Number).Distinct());
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
    }

    private static void VoiceOpenStep(DirectionsRig rig, string text)
    {
        rig.EndRecognize(text);
        rig.EndTranslate(text);
        rig.EndSynthesize();
    }

    /// <summary>A hold whose test utterance becomes whole with a clip of <paramref name="length"/>, then acknowledged.</summary>
    private static void VoiceHold(DirectionsRig rig, int number, TimeSpan length, bool acknowledge = true)
    {
        rig.Hold();
        rig.EndRecognize($"recognized {number}");
        rig.EndTranslate($"translated {number}");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, length));
        rig.Settle();
        if (acknowledge)
        {
            rig.Acknowledge(number);
        }

        rig.Advance(TimeSpan.FromMilliseconds(100));
    }

    private static IntentAnswer Start(DirectionsRig rig) => rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>()));

    private static IntentAnswer Stop(DirectionsRig rig) => rig.Ask(new Intent(Intent.StopHeadphoneTestName, new Dictionary<string, string>()));

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }
}
