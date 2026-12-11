using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class OpenMicRouteTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private const int Onset = 512;
    private const float FirstClip = -0.25f;
    private const float SecondClip = -0.5f;

    [Fact]
    public void ContinuousSpeechSplitsAtTheMaximumAndWaitsForThePageBeforeVoicing()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig);
        var signal = SpeechSamples.Vowels(2 * Rate);
        var first = microphone.Feed(signal);

        rig.Advance(Ms(300));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        Assert.Contains(rig.MicrophoneLevels, level => level.Peak > 0);
        Assert.Single(rig.Entries);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(250));
        rig.Release(HotkeyAction.PushToTalk);
        Assert.Empty(rig.Given<RecognizeGiven>());

        rig.Advance(Ms(650));
        Assert.Equal(signal[Onset..(Onset + Rate)], rig.EndRecognize("first").Samples);
        rig.EndTranslate("first translation");
        rig.EndSynthesize(Clip(FirstClip));
        rig.Advance(Ms(1500));
        Assert.Equal(signal[(Onset + Rate)..], rig.Given<RecognizeGiven>()[1].Samples.Take(Rate - Onset));
        Assert.Empty(rig.ClipFrames());
        Assert.Null(rig.Entry(1).Delay);
        Assert.False(rig.View.MicrophoneMeter.Capturing);

        rig.EndRecognize("second");
        rig.EndTranslate("second translation");
        rig.EndSynthesize(Clip(SecondClip));
        rig.Acknowledge(2);
        rig.Advance(Ms(80));
        Assert.Empty(rig.ClipFrames());
        rig.Acknowledge(1);
        rig.Advance(Ms(250));

        var cable = rig.Cable!;
        Assert.Equal([.. Enumerable.Repeat(FirstClip, 4800), .. Enumerable.Repeat(SecondClip, 4800)], rig.ClipFrames());
        var firstPlayed = cable.InstantOfFrame(Array.IndexOf(cable.Handed, FirstClip) / cable.Format.Channels);
        Assert.Equal(firstPlayed - (first + Ms(1032)), rig.Entry(1).Delay);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
    }

    [Fact]
    public void AShortHesitationStaysInsideSpeechAndALongPauseEndsAtItsThreshold()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig, pause: 201, maximum: 3000);
        var vowels = SpeechSamples.Vowels(12288);
        float[] signal = [.. new float[5120], .. vowels, .. new float[2048], .. vowels, .. new float[6144]];
        var origin = microphone.Feed(signal);
        rig.Advance(Ms(2000));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        Assert.Empty(rig.Given<RecognizeGiven>());
        rig.Advance(Ms(260));
        Assert.Equal(signal[5120..34960], rig.EndRecognize("phrase").Samples);
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        rig.EndTranslate("translation");
        rig.EndSynthesize(Clip(FirstClip));
        rig.Acknowledge(1);
        rig.Advance(Ms(250));
        var cable = rig.Cable!;
        var started = cable.InstantOfFrame(Array.IndexOf(cable.Handed, FirstClip) / cable.Format.Channels);
        Assert.Equal(started - origin.PlusFrames(34960, Rate), rig.Entry(1).Delay);
    }

    [Fact]
    public void DelayedSpeechUsesTheProfileVoiceAndEffectiveEngineAtEachOnset()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig, maximum: 1000);
        var profile = rig.Settings.Current.SelectedProfile!;
        rig.Gemini.SetReady(true);
        using var selection = rig.Gemini.HoldPreparation();
        microphone.Feed(SpeechSamples.Vowels(40000));

        rig.Clock.Advance(Ms(700));
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.Settle();
        Assert.Equal(EngineName.Local, rig.View.Engine);

        rig.Clock.Advance(Ms(800));
        Assert.True(rig.Settings.EditProfile(profile.Id, profile.Name, Language.MandarinChinese, Language.English, "edited").IsSaved);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Gemini, Language.English, "en-voice-2").IsSaved);
        rig.Settle();
        selection.Finish();
        rig.WaitForView(view => view.Engine == EngineName.Gemini);

        rig.Advance(Ms(1600));
        for (var entry = 0; entry < 3; entry++)
        {
            var recognize = rig.EndRecognize("recognized");
            Assert.Equal(entry < 2 ? Language.Japanese : Language.MandarinChinese, recognize.Language);
            Assert.Equal(entry < 2 ? profile.Context : "edited", rig.EndTranslate("translated").Context);
            Assert.Equal(entry < 2 ? rig.Local.DefaultVoice(Language.English) : "en-voice-2", rig.EndSynthesize().Voice);
        }

        Assert.Equal(6, rig.Local.Steps.Count);
        Assert.Equal(3, rig.Gemini.Steps.Count);
    }

    [Theory]
    [InlineData(2041)]
    [InlineData(2137)]
    public void AStyleSaveDrainsDelayedOpenMicIntervalsBeforeTheNewHold(int cutMs)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = StartOpenMic(rig);
        var vowels = SpeechSamples.Vowels(3100 * 16);
        var gap = Enumerable.Repeat(0.375f, Rate / 20).ToArray();
        var held = Enumerable.Repeat(0.125f, Rate / 5).ToArray();
        var profile = rig.Settings.Current.SelectedProfile!;
        microphone.Feed([.. vowels, .. gap, .. held]);
        rig.Advance(Ms(1200));
        Assert.Single(rig.Given<RecognizeGiven>());

        rig.Clock.Advance(Ms(835));
        Assert.True(rig.Settings.EditProfile(profile.Id, profile.Name, Language.MandarinChinese, Language.English, "edited").IsSaved);
        rig.Settle();
        rig.Clock.Advance(Ms(cutMs - 2035));
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.PushToTalk).IsSaved);
        rig.Settle();
        // Keys do not split the open utterance whose natural maximum is still ahead.
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(3150 - cutMs));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(200));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(30));

        float[][] expected = [vowels[Onset..(Onset + Rate)], vowels[(Onset + Rate)..(Onset + 2 * Rate)],
            vowels[(Onset + 2 * Rate)..(Onset + 3 * Rate)], held];
        foreach (var (samples, index) in expected.Select((samples, index) => (samples, index)))
        {
            var recognized = rig.EndRecognize($"speech {index + 1}");
            Assert.Equal(samples, recognized.Samples);
            Assert.Equal(index == 3 ? Language.MandarinChinese : Language.Japanese, recognized.Language);
            Assert.Equal(index == 3 ? "edited" : profile.Context, rig.EndTranslate($"translation {index + 1}").Context);
            rig.EndSynthesize(Clip(-0.125f * (index + 1)));
        }

        rig.Advance(Ms(550));
        Assert.Equal(expected.SelectMany((_, index) => Enumerable.Repeat(-0.125f * (index + 1), 4800)), rig.ClipFrames());
        Assert.Equal(4, rig.Entries.Count(entry => entry.Outcome == UtteranceOutcome.Voiced));
    }

    [Fact]
    public void AStyleSaveKeepsTheWholeHoldThroughReleaseAndOpenMicNeedsNoFurtherKey()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(201).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        float[] held = [.. Enumerable.Repeat(0.125f, 6400), .. new float[8000], .. Enumerable.Repeat(0.25f, 12000)];
        var vowels = SpeechSamples.Vowels(20_000);
        microphone.Feed([.. held, .. vowels]);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(1300));
        Assert.Empty(rig.Given<RecognizeGiven>());

        rig.Clock.Advance(Ms(3));
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        rig.Settle();
        rig.Advance(Ms(297));
        Assert.Empty(rig.Given<RecognizeGiven>());
        rig.Advance(Ms(50));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        rig.Release(HotkeyAction.PushToTalk);
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        Assert.Equal(held, rig.EndRecognize("held").Samples);
        rig.EndTranslate("held translation");
        rig.EndSynthesize();
        rig.Advance(Ms(1100));
        Assert.Equal(vowels[Onset..(Onset + Rate)], rig.EndRecognize("open").Samples);
    }

    [Fact]
    public void AStyleSavePreservesSpeechDetectedInTheLastPartialFrameBeforeTheEdit()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig);
        var speech = SpeechSamples.Vowels(20_000);
        microphone.Feed(speech);
        rig.Advance(Ms(40));
        Assert.False(rig.View.MicrophoneMeter.Capturing);

        rig.Clock.Advance(Ms(20));
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.PushToTalk).IsSaved);
        rig.Settle();
        rig.Advance(Ms(20));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        rig.Advance(Ms(1100));
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        Assert.Equal(speech[Onset..(Onset + Rate)], Assert.Single(rig.Given<RecognizeGiven>()).Samples);
        // One utterance: its entry's revisions mark its opening and the end of its capture.
        Assert.Equal([1], rig.Entries.Select(entry => entry.Number).Distinct());
    }

    [Fact]
    public void SavingOpenMicAgainSupersedesAWaitingSwitchWithoutCuttingSpeech()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig);
        var speech = SpeechSamples.Vowels(36_000);
        microphone.Feed(speech);
        rig.Advance(Ms(400));
        Assert.True(rig.View.MicrophoneMeter.Capturing);

        rig.Clock.Advance(Ms(103));
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.PushToTalk).IsSaved);
        rig.Settle();
        rig.Clock.Advance(Ms(4));
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        rig.Settle();
        rig.Advance(Ms(1700));

        Assert.Equal(speech[Onset..(Onset + Rate)], rig.EndRecognize("first").Samples);
        rig.EndTranslate("first translation");
        rig.EndSynthesize();
        Assert.Equal(speech[(Onset + Rate)..(Onset + 2 * Rate)], rig.EndRecognize("second").Samples);
    }

    [Fact]
    public void AnUnrelatedSaveAndARefusedStyleSaveLeaveTheIntervalAndItsStampInPlace()
    {
        using var folder = new ScratchFolder();
        using var rig = new DirectionsRig(folder.Path);
        var microphone = StartOpenMic(rig);
        var signal = SpeechSamples.Vowels(20_000);
        microphone.Feed(signal);
        rig.Advance(Ms(350));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        Assert.True(rig.Settings.SetMonitorVolume(0.7).IsSaved);
        using (folder.DenyCreatingFiles())
        {
            Assert.False(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.PushToTalk).IsSaved);
        }

        rig.Settle();
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        rig.Advance(Ms(750));
        Assert.Equal(signal[Onset..(Onset + Rate)], rig.EndRecognize("still one interval").Samples);
        Assert.Equal(OutgoingCaptureStyle.OpenMic, rig.Settings.Current.OutgoingCaptureStyle);
    }

    [Fact]
    public void QuietAfterAMaximumDoesNotSubmitAnUtteranceOfOnlySilence()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig, pause: 2000);
        microphone.Feed(SpeechSamples.Vowels(12288));
        rig.Advance(Ms(3400));
        rig.EndRecognize("the only phrase");
        rig.EndTranslate("translation");
        rig.EndSynthesize();
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.Single(rig.Entries.Select(entry => entry.Number).Distinct());
        Assert.False(rig.View.MicrophoneMeter.Capturing);
    }

    [Fact]
    public void NonzeroOriginalGainIsContinuousInOpenMicAndIndependentOfTheClip()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = StartOpenMic(rig, maximum: 3000, microphoneFormat: StandInAudioEdge.Stereo48k);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.Settle();
        microphone.Sound = _ => 0.125f;
        rig.Advance(Ms(300));
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        Assert.True(rig.View.TranslatingCarriesOwnVoice);
        Assert.Equal(0.0625f, Assert.Single(rig.ClipFrames().Distinct()));

        microphone.Sound = null;
        microphone.Feed(Signals.Stereo(SpeechSamples.Vowels(12288)
            .SelectMany(sample => Enumerable.Repeat(sample, 3)).ToArray()));
        rig.Advance(Ms(770));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        microphone.Sound = _ => 0.125f;
        var pauseStart = rig.Cable!.Handed.Length;
        rig.Advance(Ms(90));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        Assert.Contains(0.0625f, rig.Cable.Handed[pauseStart..]);
        rig.Advance(Ms(1040));
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        Assert.True(rig.View.TranslatingCarriesOwnVoice);
        rig.EndRecognize("phrase");
        rig.EndTranslate("translation");
        rig.EndSynthesize(Clip(FirstClip));
        rig.Advance(Ms(250));
        Assert.Contains(FirstClip + 0.0625f, rig.ClipFrames());

        var cable = rig.Cable!;
        float[]? renderedWhenMuted = null;
        rig.Edge.AfterCapture = null;
        rig.AfterView = view =>
        {
            if (view.Mode == OutgoingMode.Translating && !view.TranslatingCarriesOwnVoice && renderedWhenMuted is null)
            {
                var before = cable.Handed.Length;
                rig.Edge.Advance(StandInAudioEdge.Period);
                renderedWhenMuted = cable.Handed[before..];
            }
        };
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0).IsSaved);
        rig.Settle();
        rig.AfterView = null;
        rig.Edge.AfterCapture = rig.Settle;
        Assert.NotNull(renderedWhenMuted);
        Assert.NotEmpty(renderedWhenMuted);
        Assert.Empty(Signals.NonSilent(renderedWhenMuted));
        Assert.False(rig.View.TranslatingCarriesOwnVoice);
        var writer = cable.Handed.Length;
        rig.Advance(Ms(100));
        Assert.All(cable.Handed[writer..], sample => Assert.Equal(0, sample));

        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.Advance(Ms(100));
        Assert.Equal(0.125f, cable.Handed[^1]);
        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        rig.Advance(Ms(100));
        Assert.Equal(0, cable.Handed[^1]);
        Assert.Single(rig.Given<RecognizeGiven>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACancelOrOffSwitchDiscardsCaptureAndTrimsAQueuedBlockAtReentry(bool off)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = StartOpenMic(rig);
        const int before = 46_448; // 2,903 ms, between capture deliveries.
        var next = SpeechSamples.Vowels(20_000);
        microphone.Feed([.. SpeechSamples.Vowels(before), .. next]);
        rig.Advance(Ms(1200));
        rig.EndRecognize("first phrase");
        rig.EndTranslate("first translation");
        rig.EndSynthesize(new SynthesizedClip(Signals.Constant(FirstClip, Ms(3000), 48_000), 48_000));
        rig.Advance(Ms(1200));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        Assert.Equal(2, rig.Given<RecognizeGiven>().Count);
        Assert.NotNull(rig.Entry(1).Delay);

        rig.Clock.Advance(Ms(503));
        if (off)
        {
            Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
            Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        }
        else
        {
            rig.Cancel();
        }

        Assert.False(rig.View.MicrophoneMeter.Capturing);
        if (off)
        {
            Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
            Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(3).Outcome);
        }
        else
        {
            // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
            Assert.Equal([2, 3], rig.Withdrawn);
        }

        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        rig.Advance(Ms(1200));
        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(3, rig.Given<RecognizeGiven>().Count);
        Assert.Equal(next[Onset..(Onset + Rate)], rig.Given<RecognizeGiven>()[2].Samples);
        Assert.InRange(rig.ClipFrames().Count, 1, 3 * 48_000 - 1);
        Assert.All(rig.ClipFrames(), sample => Assert.Equal(FirstClip, sample));
    }

    [Fact]
    public void PendingTranslationAdmitsNoSpeechBeforePreparationFinishes()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        rig.Settle();
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        const int cut = 19_248;
        var next = SpeechSamples.Vowels(20_000);
        microphone.Feed([.. SpeechSamples.Vowels(cut), .. next]);
        rig.Advance(Ms(600));
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.ClipFrames());

        rig.Clock.Advance(Ms(603));
        preparation.Finish();
        rig.WaitForView(view => view.Mode == OutgoingMode.Translating);
        rig.Advance(Ms(1200));
        Assert.Equal(next[Onset..(Onset + Rate)], Assert.Single(rig.Given<RecognizeGiven>()).Samples);
        Assert.DoesNotContain(rig.Entries, entry => entry.Number > 2);
    }

    [Fact]
    public void FractionalStartTrimsWithoutInterruptingAContiguousMicrophone()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        rig.ShowMicrophoneChooser();
        var next = SpeechSamples.Vowels(20_000);
        microphone.Feed([0.75f, .. next]);
        rig.Clock.Advance(TimeSpan.FromTicks(1));
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Ms(1200));
        Assert.Equal(next[Onset..(Onset + Rate)], Assert.Single(rig.Given<RecognizeGiven>()).Samples);
        Assert.Null(rig.View.SpeechDetectionFailure);
    }

    [Fact]
    public void DetectorFailureEndsTheActiveEntryAndCancelRestartsWithFreshSamples()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig);
        float[] corrupted = [.. SpeechSamples.Vowels(8192), .. Enumerable.Repeat(float.NaN, 512), .. new float[896]];
        microphone.Feed(corrupted);
        rig.Advance(Ms(400));
        Assert.True(rig.View.MicrophoneMeter.Capturing);
        rig.Advance(Ms(200));
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(FailureCause.EngineError, rig.Entry(1).Failure!.Cause);
        Assert.Contains("speech detector", rig.Entry(1).Failure!.Sentence, StringComparison.Ordinal);
        Assert.Empty(rig.Given<RecognizeGiven>());
        Assert.Empty(rig.ClipFrames());

        rig.Cancel();
        var signal = SpeechSamples.Vowels(20_000);
        microphone.Feed(signal);
        rig.Advance(Ms(1200));
        Assert.Equal(signal[Onset..(Onset + Rate)], Assert.Single(rig.Given<RecognizeGiven>()).Samples);
        Assert.Equal(1, rig.Entries.Count(entry => entry.Outcome == UtteranceOutcome.Failed));
    }

    [Fact]
    public void ADeviceLossEndsOpenCaptureAndDoesNotResumeUntilTheUserSwitchesAgain()
    {
        using var rig = new DirectionsRig();
        var microphone = StartOpenMic(rig);
        microphone.Feed(SpeechSamples.Vowels(20_000));
        rig.Advance(Ms(400));
        Assert.True(rig.View.MicrophoneMeter.Capturing);

        microphone.Remove();
        rig.Settle();
        Assert.Equal(new OutgoingSetback(OutgoingMode.Translating, false, OutgoingLacks.Microphone), rig.View.Setback);
        Assert.False(rig.View.MicrophoneMeter.Capturing);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        microphone.Return();
        rig.Settle();
        rig.ShowMicrophoneChooser();
        microphone.Feed(SpeechSamples.Vowels(20_000));
        rig.Advance(Ms(1500));
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Empty(rig.Given<RecognizeGiven>());

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        var next = SpeechSamples.Vowels(20_000);
        microphone.Feed(next);
        rig.Advance(Ms(1200));
        Assert.Equal(next[Onset..(Onset + Rate)], Assert.Single(rig.Given<RecognizeGiven>()).Samples);
        Assert.Empty(rig.ClipFrames());
    }

    private static StandInEndpoint StartOpenMic(DirectionsRig rig, int pause = 201, int maximum = 1000, AudioFormat? microphoneFormat = null)
    {
        var microphone = rig.MakeEverythingPresent(microphoneFormat ?? DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(pause).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(maximum).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        return microphone;
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private static SynthesizedClip Clip(float level) => new(Signals.Constant(level, Ms(100), 48_000), 48_000);
}
