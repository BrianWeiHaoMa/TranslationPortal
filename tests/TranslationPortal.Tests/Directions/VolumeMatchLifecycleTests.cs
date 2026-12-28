using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class VolumeMatchLifecycleTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_mic_change_during_idle_retires_the_offer_before_delayed_notices(bool defaults)
    {
        using var run = new VolumeMatchRig();
        var rig = run.Rig;
        var other = rig.AddMicrophone("other", "Second microphone");
        if (defaults)
        {
            rig.Edge.SetDefault(EndpointFlow.Capture, run.Mic);
            Assert.True(run.Settings.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
            rig.Settle();
        }

        var offer = run.Offer();
        rig.Advance(TimeSpan.FromSeconds(11));
        Assert.False(Assert.Single(run.Mic.Streams).IsRunning);
        Task<IntentAnswer>? apply = null;
        rig.AfterView = _ =>
        {
            rig.AfterView = null;
            apply = rig.Directions.HandVolumeMatch("apply", offer.Token);
            if (defaults)
            {
                rig.Edge.SetDefault(EndpointFlow.Capture, other);
                rig.Edge.SetDefault(EndpointFlow.Capture, run.Mic);
            }
            else
            {
                run.Mic.Remove();
                run.Mic.Return();
            }
        };
        Assert.True(run.Settings.SetMonitorVolume(0.3).IsSaved);
        rig.Settle();
        Assert.False(DirectionsRig.AnswerTo(apply!).Accepted);
        Assert.Equal(0.4, run.Settings.Current.OutgoingVoiceVolume);
    }

    [Fact]
    public void A_detector_failure_between_ordinary_utterances_invalidates_the_offer_but_keeps_testing()
    {
        using var run = new VolumeMatchRig();
        var rig = run.Rig;
        rig.AcknowledgeEachEntry = true;
        run.Start(dedicated: false);
        run.Speak();
        run.Voice();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.True(run.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        rig.Settle();
        Assert.NotNull(run.Match.Offer);
        run.Mic.Feed(Enumerable.Repeat(float.NaN, 1024).ToArray());
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.NotNull(rig.View.SpeechDetectionFailure);
        Assert.True(rig.View.HeadphoneTest.Active);
        Assert.Null(run.Match.Offer);
    }

    [Fact]
    public void An_old_start_cannot_switch_capture_style_or_survive_a_call()
    {
        using var run = new VolumeMatchRig();
        var hold = run.Match.StartToken!;
        Assert.True(run.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        run.Rig.Settle();
        Assert.False(run.Act("start", hold).Accepted);
        Assert.Empty(run.Mic.Streams);
        var open = run.Match.StartToken!;
        Assert.True(run.Rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.True(run.Rig.Switch(OutgoingMode.Off).Accepted);
        Assert.False(run.Act("start", open).Accepted);
    }

    [Fact]
    public void Idle_cancel_does_nothing_and_only_the_current_preview_can_be_stopped()
    {
        using var run = new VolumeMatchRig();
        var offer = run.Offer();
        run.Rig.Cancel();
        Assert.Equal(offer, run.Match.Offer);
        Assert.True(run.Act("preview", offer.Token).Accepted);
        var old = run.Match.PreviewToken!;
        Assert.True(run.Act("preview", offer.Token).Accepted);
        Assert.False(run.Act("stop", old).Accepted);
        Assert.True(run.Rig.Ask(new Intent("replay-entry", new Dictionary<string, string> { ["number"] = "1", ["stop"] = "true" })).Accepted);
        run.Rig.Settle();
        Assert.True(run.Match.Previewing);
        Assert.True(run.Act("stop", run.Match.PreviewToken!).Accepted);
        Assert.False(run.Match.Previewing);
    }

    [Fact]
    public void Start_rejects_an_old_disclosure_even_before_the_saved_engine_reaches_directions()
    {
        using var run = new VolumeMatchRig();
        var rig = run.Rig;
        rig.Gemini.SetReady(true);
        rig.Settle();
        var local = run.Match.StartToken!;
        Task<IntentAnswer>? start = null;
        rig.AfterView = _ =>
        {
            rig.AfterView = null;
            start = rig.Directions.HandVolumeMatch("start", local);
            Assert.True(run.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        };
        Assert.True(run.Settings.SetMonitorVolume(0.2).IsSaved);
        rig.Settle();
        Assert.False(DirectionsRig.AnswerTo(start!).Accepted);
        rig.WaitForView(view => view.Engine == EngineName.Gemini);
        Assert.False(run.Act("start", local).Accepted);
        Assert.Empty(run.Mic.Streams);
        Assert.Empty(rig.Gemini.Steps);
        var disclosed = run.Match.StartToken!;
        rig.Gemini.SetReady(false);
        Assert.False(run.Act("start", disclosed).Accepted);
        Assert.Empty(run.Mic.Streams);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_engine_change_during_preparation_or_before_speech_cannot_redirect_the_test(bool preparing)
    {
        using var run = new VolumeMatchRig();
        var rig = run.Rig;
        rig.Gemini.SetReady(true);
        rig.Settle();
        using var held = preparing ? rig.Local.HoldPreparation() : null;
        if (held is not null)
        {
            Assert.True(run.Act("start", run.Match.StartToken!).Accepted);
            await held.Entered.WaitAsync(EventWait.Limit);
        }
        else
        {
            run.Start();
        }

        Assert.NotNull(run.Match.ActiveToken);
        rig.ChooseEngine(EngineName.Gemini);
        held?.Finish();
        rig.Hold();
        Assert.Null(run.Match.ActiveToken);
        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Gemini.Steps);
    }

    [Theory]
    [InlineData(OutgoingMode.Translating, false)]
    [InlineData(OutgoingMode.Translating, true)]
    [InlineData(OutgoingMode.PassThrough, false)]
    public async Task A_call_switch_wins_over_start(OutgoingMode mode, bool preparing)
    {
        using var run = new VolumeMatchRig();
        var rig = run.Rig;
        var token = run.Match.StartToken!;
        using var held = preparing ? rig.Local.HoldPreparation() : null;
        Assert.True(rig.Switch(mode).Accepted);
        if (held is not null)
        {
            await held.Entered.WaitAsync(EventWait.Limit);
        }

        Assert.False(run.Act("start", token).Accepted);
        held?.Finish();
        rig.WaitForView(view => view.Mode == mode);
        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.Null(run.Match.ActiveToken);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("clear")]
    [InlineData("test")]
    [InlineData("mode")]
    [InlineData("mic")]
    [InlineData("phones")]
    [InlineData("same mic")]
    [InlineData("same phones")]
    [InlineData("default mic")]
    [InlineData("default phones")]
    [InlineData("profile")]
    [InlineData("engine")]
    [InlineData("voice")]
    [InlineData("speed")]
    [InlineData("voice level")]
    [InlineData("original level")]
    public void A_stale_result_stops_playback_and_refuses_preview_and_apply(string change)
    {
        using var run = new VolumeMatchRig();
        var rig = run.Rig;
        var settings = run.Settings;
        if (change.StartsWith("default", StringComparison.Ordinal))
        {
            rig.Edge.SetDefault(EndpointFlow.Capture, run.Mic);
            rig.Edge.SetDefault(EndpointFlow.Render, run.Phones);
            Assert.True(settings.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
            Assert.True(settings.ChooseHeadphones(DeviceChoice.WindowsDefault).IsSaved);
            rig.Settle();
        }

        var offer = run.Offer();
        Assert.True(run.Act("preview", offer.Token).Accepted);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        Assert.True(run.Match.Previewing);
        switch (change)
        {
            case "cancel": rig.Cancel(); break;
            case "clear": Assert.True(rig.Ask(new Intent("clear-transcript", new Dictionary<string, string>())).Accepted); break;
            case "test": run.Start(dedicated: false); break;
            case "mode": Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted); break;
            case "mic": run.Mic.Remove(); break;
            case "phones": run.Phones.Remove(); break;
            case "same mic": run.Mic.Remove(); run.Mic.Return(); break;
            case "same phones": run.Phones.Remove(); run.Phones.Return(); break;
            case "default mic": rig.Edge.SetDefault(EndpointFlow.Capture, rig.AddMicrophone("other")); break;
            case "default phones": rig.Edge.SetDefault(EndpointFlow.Render, rig.Edge.AddHeadphones("other")); break;
            case "profile": rig.SelectNewProfile(Language.English, Language.English); break;
            case "engine": rig.Gemini.SetReady(true); rig.ChooseEngine(EngineName.Gemini); break;
            case "voice": Assert.True(settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved); break;
            case "speed": Assert.True(settings.SetOutgoingVoiceSpeed(VoiceSpeed.Faster).IsSaved); break;
            case "voice level": Assert.True(settings.SetOutgoingVoiceVolume(0.7).IsSaved); break;
            case "original level": Assert.True(settings.SetOutgoingOriginalVolume(0.2).IsSaved); break;
        }

        rig.Settle();
        Assert.Null(run.Match.Offer);
        Assert.False(run.Match.Previewing);
        var before = run.Phones.HandedToEveryStream.Length;
        rig.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Empty(Signals.NonSilent(run.Phones.HandedToEveryStream[before..]));
        Assert.False(run.Act("preview", offer.Token).Accepted);
        Assert.False(run.Act("apply", offer.Token).Accepted);
        Assert.Equal(change == "voice level" ? 0.7 : 0.4, settings.Current.OutgoingVoiceVolume);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("no speech")]
    [InlineData("failure")]
    [InlineData("interrupted")]
    public void Unfinished_tests_leave_no_offer_and_can_be_tried_again(string end)
    {
        using var run = new VolumeMatchRig();
        var rig = run.Rig;
        run.Start();
        var token = run.Match.ActiveToken!;
        run.Speak();
        switch (end)
        {
            case "cancel":
                Assert.False(run.Act("cancel", "old").Accepted);
                Assert.True(run.Act("cancel", token).Accepted);
                Assert.True(Assert.Single(rig.Local.Steps).IsAbandoned);
                break;
            case "no speech": rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No speech."); break;
            case "failure": rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "Recognition failed."); break;
            case "interrupted":
                run.Voice();
                rig.Acknowledge(1);
                rig.Advance(TimeSpan.FromMilliseconds(100));
                rig.Cancel();
                break;
        }

        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(run.Match.ActiveToken);
        Assert.Null(run.Match.Offer);
        Assert.Empty(rig.ClipFrames());
        run.Start();
        Assert.False(run.Act("cancel", token).Accepted);
        Assert.True(run.Match.AwaitingHold);
    }
}
