using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class HeadphoneTestTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private const int Onset = 512;

    [Fact]
    public void A_test_uses_the_style_at_arming_and_ignores_queued_audio_from_preparation()
    {
        using var rig = new DirectionsRig(withCable: false);
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ChooseHeadphones(rig);
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(Start(rig).Accepted);
        var pending = rig.View.HeadphoneTest;
        Assert.True(pending.Active);
        var phrase = SpeechSamples.Vowels(2 * Rate);
        const int preArm = 19_248;
        mic.Feed([.. SpeechSamples.Vowels(preArm).Select(sample => -sample), .. phrase]);
        rig.Advance(Ms(600));
        SaveOpenMic(rig);
        rig.Clock.Advance(Ms(603));
        Assert.Empty(rig.Entries);

        preparation.Finish();
        rig.WaitForView(view => view.HeadphoneTest != pending);
        Assert.False(rig.View.HeadphoneTest.AwaitingHold);
        Assert.False(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Ms(300));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(2200));

        var input = Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal(phrase[..(Onset + Rate)], input.Samples);
        Assert.True(rig.Entry(1).IsTest);
        // The test stays on (G29), so the maximum-length continuation is a test too (G10).
        Assert.All(rig.Entries, entry => Assert.True(entry.IsTest));
        rig.Advance(Ms(1500));
        Assert.False(rig.View.MicrophoneMeter.Capturing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_pending_test_survives_until_an_actual_switch_out_of_off(bool loseCable)
    {
        using var rig = new DirectionsRig();
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ChooseHeadphones(rig);
        SaveOpenMic(rig);
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(Start(rig).Accepted);
        var pending = await preparation.Entered.WaitAsync(EventWait.Limit);
        using var separatePreparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.True(rig.View.HeadphoneTest.Active);

        if (loseCable)
        {
            rig.Cable!.Remove();
            rig.WaitForView(view => view.Setback is { Refused: true, Lacked: OutgoingLacks.VirtualMicrophone });
            Assert.True(rig.View.HeadphoneTest.Active);
        }

        Assert.False(pending.IsCancellationRequested);
        preparation.Finish();
        rig.WaitForView(view => loseCable ? view.HeadphoneTest.AwaitingSpeech : view.Mode == OutgoingMode.Translating);
        mic.Feed(SpeechSamples.Vowels(2 * Rate));
        rig.Advance(Ms(1200));
        Assert.Equal(loseCable ? OutgoingMode.Off : OutgoingMode.Translating, rig.View.Mode);
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Equal(loseCable, rig.Entry(1).IsTest);
    }

    [Fact]
    public void A_detected_test_keeps_its_onset_stamp_across_late_delivery_and_style_changes()
    {
        using var rig = new DirectionsRig(withCable: false);
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ChooseHeadphones(rig);
        SaveOpenMic(rig);
        var profile = rig.Settings.Current.SelectedProfile!;
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
        rig.Settle();
        Assert.True(Start(rig).Accepted);
        var phrase = SpeechSamples.Vowels(2 * Rate);
        mic.Feed(phrase);
        rig.Clock.Advance(Ms(250));
        Assert.True(rig.Settings.EditProfile(profile.Id, profile.Name, Language.MandarinChinese, Language.Japanese, "Edited").IsSaved);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-1").IsSaved);
        rig.Gemini.SetReady(true);
        rig.ChooseEngine(EngineName.Gemini);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.PushToTalk).IsSaved);
        rig.Settle();
        rig.Advance(Ms(2000));

        var recognition = rig.EndRecognize("recognized");
        Assert.Equal(phrase[..(Onset + Rate)], recognition.Samples);
        Assert.Equal(Language.Japanese, recognition.Language);
        var translation = rig.EndTranslate("translated");
        Assert.Equal(profile.Context, translation.Context);
        Assert.Equal(Language.English, translation.To);
        var synthesis = rig.EndSynthesize();
        Assert.Equal("en-voice-2", synthesis.Voice);
        Assert.Equal(Language.English, synthesis.Language);
        Assert.Empty(rig.Gemini.Steps);
        Assert.All(rig.Entries, entry => Assert.Equal(1, entry.Number));
    }

    [Theory]
    [InlineData(OutgoingCaptureStyle.OpenMic)]
    [InlineData(OutgoingCaptureStyle.PushToTalk)]
    public void An_armed_test_uses_the_effective_style_after_a_save(OutgoingCaptureStyle next)
    {
        using var rig = new DirectionsRig(withCable: false);
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ChooseHeadphones(rig);
        if (next == OutgoingCaptureStyle.PushToTalk)
        {
            SaveOpenMic(rig);
        }

        Assert.True(Start(rig).Accepted);
        rig.Advance(Ms(100));
        rig.Clock.Advance(Ms(5));
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(next).IsSaved);
        rig.Settle();
        rig.Advance(Ms(100));
        Assert.Equal(next == OutgoingCaptureStyle.PushToTalk, rig.View.HeadphoneTest.AwaitingHold);
        Assert.Equal(next == OutgoingCaptureStyle.OpenMic, rig.View.HeadphoneTest.AwaitingSpeech);
        mic.Feed(SpeechSamples.Vowels(2 * Rate));
        if (next == OutgoingCaptureStyle.PushToTalk)
        {
            rig.Advance(Ms(1200));
            Assert.Empty(rig.Entries);
            rig.Hold();
        }
        else
        {
            rig.Advance(Ms(3500));
        }

        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.True(rig.Entry(1).IsTest);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_detector_error_keeps_the_test_on_and_a_cancel_listens_again(bool duringSpeech)
    {
        using var rig = new DirectionsRig();
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = ChooseHeadphones(rig);
        SaveOpenMic(rig);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        Assert.True(Start(rig).Accepted);
        float[] prefix = duringSpeech ? SpeechSamples.Vowels(8192) : [];
        mic.Feed([.. prefix, .. Enumerable.Repeat(float.NaN, 512)]);
        rig.Advance(Ms(800));

        Assert.Contains("speech detector", rig.View.SpeechDetectionFailure, StringComparison.Ordinal);
        Assert.True(rig.View.HeadphoneTest.Active);
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        Assert.Empty(rig.Local.Steps);
        Assert.NotEmpty(Signals.NonSilent(headphones.HandedToEveryStream));
        Assert.Empty(rig.ClipFrames());
        if (duringSpeech)
        {
            Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
            Assert.True(rig.Entry(1).IsTest);
            Assert.Equal(FailureCause.EngineError, rig.Entry(1).Failure?.Cause);
        }
        else
        {
            Assert.Empty(rig.Entries);
        }

        rig.Advance(Ms(400));
        Assert.False(Start(rig).Accepted);
        rig.Cancel();
        Assert.True(rig.View.HeadphoneTest.AwaitingSpeech);
        Assert.Null(rig.View.SpeechDetectionFailure);
        var phrase = SpeechSamples.Vowels(2 * Rate);
        mic.Feed(phrase);
        rig.Advance(Ms(1400));
        Assert.Equal(phrase[..(Onset + Rate)], Assert.Single(rig.Given<RecognizeGiven>()).Samples);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("headphones")]
    [InlineData("microphone")]
    [InlineData("microphone-changed")]
    [InlineData("translating")]
    public void Ending_a_detected_test_clears_capture_before_a_fresh_test(string end)
    {
        using var rig = new DirectionsRig();
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = ChooseHeadphones(rig);
        SaveOpenMic(rig);
        Assert.True(Start(rig).Accepted);
        mic.Feed(SpeechSamples.Vowels(9600));
        rig.Advance(Ms(300));
        Assert.True(rig.View.MicrophoneMeter.Capturing);

        switch (end)
        {
            case "cancel": rig.Cancel(); break;
            case "headphones": headphones.Remove(); break;
            case "microphone": mic.Remove(); break;
            case "microphone-changed":
                mic = rig.AddMicrophone("replacement", "Replacement microphone", DirectionsRig.Mono16k);
                rig.ChooseMicrophone(mic.Endpoint.Id, mic.Endpoint.Name);
                break;
            case "translating": Assert.True(rig.Switch(OutgoingMode.Translating).Accepted); break;
        }

        rig.Settle();
        // A cancel or another microphone ends the utterance, not the test (G12, G29).
        var stays = end is "cancel" or "microphone-changed";
        Assert.Equal(stays, rig.View.HeadphoneTest.Active);
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        if (end == "cancel")
        {
            // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
            Assert.Contains(1, rig.Withdrawn);
        }
        else
        {
            Assert.Equal(end == "microphone-changed" ? UtteranceOutcome.Failed : UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        }
        if (end == "translating")
        {
            Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        }

        rig.Advance(Ms(400));
        Assert.Empty(rig.Local.Steps);
        if (end == "headphones")
        {
            headphones.Return();
        }
        else if (end == "microphone")
        {
            mic.Return();
        }

        rig.Settle();
        Assert.Equal(!stays, Start(rig).Accepted);
        var fresh = 2;
        if (end == "cancel")
        {
            // The test stayed on, so speech after the cut is its own test utterance, never part of the discarded one.
            rig.Advance(Ms(1400));
            Assert.True(rig.Entry(2).IsTest);
            rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "Discarded by the check.");
            rig.Settle();
            fresh = 3;
        }

        var phrase = SpeechSamples.Vowels(2 * Rate);
        mic.Feed(phrase);
        rig.Advance(Ms(1400));
        // The detector restarts on its own window grid after the cut, so where the fresh utterance starts shifts with
        // it; what it must hold is fresh sound alone, a run of the new phrase after the silence right before it, with
        // nothing from before the end.
        var recognized = rig.Given<RecognizeGiven>().Last().Samples.SkipWhile(sample => sample == 0).ToArray();
        Assert.True(recognized.Length >= Rate / 2, $"The fresh utterance held {recognized.Length} samples.");
        Assert.True(IsRunOf(phrase, recognized), "The fresh utterance holds samples that are not a run of the new phrase.");
        Assert.True(rig.Entry(fresh).IsTest);
        Assert.Empty(rig.ClipFrames());
    }

    [Theory]
    [InlineData(OutgoingLacks.Microphone)]
    [InlineData(OutgoingLacks.Headphones)]
    public void Losing_a_device_while_awaiting_speech_ends_the_arm(OutgoingLacks lost)
    {
        using var rig = new DirectionsRig(withCable: false);
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = ChooseHeadphones(rig);
        SaveOpenMic(rig);
        Assert.True(Start(rig).Accepted);
        Assert.True(rig.View.HeadphoneTest.AwaitingSpeech);

        var device = lost == OutgoingLacks.Microphone ? mic : headphones;
        device.Remove();
        rig.Settle();
        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.False(rig.View.HeadphoneTest.AwaitingSpeech);
        Assert.Equal(new HeadphoneTestSetback(Refused: false, lost), rig.View.HeadphoneTest.Setback);

        device.Return();
        rig.Settle();
        rig.ShowMicrophoneChooser();
        mic.Feed(SpeechSamples.Vowels(2 * Rate));
        rig.Advance(Ms(1400));
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Local.Steps);
        Assert.True(Start(rig).Accepted);
    }

    [Fact]
    public void One_test_hold_uses_its_starting_choices_and_includes_a_long_pause()
    {
        using var rig = new DirectionsRig(withCable: false);
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ChooseHeadphones(rig);
        var profile = rig.SelectNewProfile();
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
        rig.Settle();
        Assert.True(Start(rig).Accepted);
        rig.Press(HotkeyAction.PushToTalk);
        mic.Sound = _ => 0.25f;
        rig.Advance(TimeSpan.FromMilliseconds(100));
        mic.Sound = _ => 0;
        rig.Advance(TimeSpan.FromSeconds(10));
        Assert.True(rig.Settings.EditProfile(profile, "Changed", Language.MandarinChinese, Language.Japanese, "Different context").IsSaved);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-1").IsSaved);
        rig.Gemini.SetReady(true);
        rig.ChooseEngine(EngineName.Gemini);
        mic.Sound = _ => -0.25f;
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Empty(rig.Local.Steps);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));

        var recognition = rig.EndRecognize("こんにちは");
        Assert.Equal(Language.Japanese, recognition.Language);
        Assert.Equal(163_200, recognition.Samples.Length);
        Assert.Equal(0.25f, recognition.Samples[0]);
        Assert.Equal(0, recognition.Samples[1_600]);
        Assert.Equal(-0.25f, recognition.Samples[^1]);
        var translation = rig.EndTranslate("Hello");
        Assert.Equal(Language.Japanese, translation.From);
        Assert.Equal(Language.English, translation.To);
        Assert.Equal("We are playing Apex Legends.", translation.Context);
        var synthesis = rig.EndSynthesize();
        Assert.Equal(Language.English, synthesis.Language);
        Assert.Equal("en-voice-2", synthesis.Voice);
        Assert.Equal("Hello", synthesis.Text);
        Assert.Empty(rig.Gemini.Steps);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
    }

    [Fact]
    public void A_cancel_with_no_test_work_leaves_the_test_on_for_the_next_hold()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        Assert.True(Start(rig).Accepted);
        Assert.False(Start(rig).Accepted);
        rig.Cancel();
        Assert.Empty(rig.Entries);
        Assert.True(rig.View.HeadphoneTest.AwaitingHold);
        rig.Hold();
        Assert.True(rig.Entry(1).IsTest);
        Assert.Single(rig.Local.Steps);
    }

    [Theory]
    [InlineData("microphone")]
    [InlineData("headphones")]
    [InlineData("profile")]
    [InlineData("engine")]
    [InlineData("languages")]
    public void Every_needed_item_is_named_when_start_is_refused(string missing)
    {
        using var rig = new DirectionsRig(withCable: false);
        var mic = rig.MakeEverythingPresent();
        if (missing != "headphones")
        {
            ChooseHeadphones(rig);
        }

        switch (missing)
        {
            case "microphone": mic.Remove(); break;
            case "profile": Assert.True(rig.Settings.DeleteProfile(rig.Settings.Current.SelectedProfileId!).IsSaved); break;
            case "engine": rig.Local.SetReady(false); break;
            case "languages": rig.Local.SetLanguages(Language.English); break;
        }

        rig.Settle();
        var answer = Start(rig);
        Assert.False(answer.Accepted);
        Assert.Contains(missing, answer.Reason, StringComparison.OrdinalIgnoreCase);
        rig.Hold();
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Local.Steps);
    }

    [Fact]
    public void An_engine_failure_sounds_with_mode_cues_muted_and_leaves_the_next_test_available()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();

        Assert.True(Start(rig).Accepted);
        rig.Hold();
        Assert.All(headphones.HandedToEveryStream, sample => Assert.Equal(0, sample));
        rig.FailStep<RecognizeGiven>(FailureCause.ProviderUnreachable, "Could not reach the provider.");
        rig.Advance(TimeSpan.FromMilliseconds(500));

        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        Assert.Empty(rig.ClipFrames());
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(FailureCause.ProviderUnreachable, rig.Entry(1).Failure?.Cause);
        Assert.Single(rig.Local.Steps);
        // The test stays on after a failure (G19, G29): the next hold is attempted with no click.
        Assert.True(rig.View.HeadphoneTest.AwaitingHold);
        rig.Hold();
        Assert.Equal(2, rig.Local.Steps.Count);
        Assert.True(rig.Entry(2).IsTest);
    }

    private static IntentAnswer Start(DirectionsRig rig) => rig.Ask(new Intent("start-headphone-test", new Dictionary<string, string>()));

    private static void SaveOpenMic(DirectionsRig rig)
    {
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        rig.Settle();
    }

    private static bool IsRunOf(float[] whole, float[] part) =>
        Enumerable.Range(0, whole.Length - part.Length + 1).Any(start => whole.AsSpan(start, part.Length).SequenceEqual(part));

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }
}
