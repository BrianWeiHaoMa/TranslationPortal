using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The microphone held only while something needs it (Captured sound, Presence; G21, G33): a run resting in off holds
/// no stream yet reports the microphone present; Audio's chooser in a visible window, pass-through, translating and the
/// headphone test open it; it closes ten seconds after the last of them ends, at once when the microphone is unchosen
/// or gone; and a switch commits only on Audio's own answer that the stream opened and started.
/// </summary>
public sealed class MicrophoneCaptureDemandTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void A_run_resting_in_off_holds_no_stream_and_reports_the_microphone_present()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.Advance(Second);

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Empty(microphone.Streams);
        Assert.True(rig.View.Microphone.Present);
        Assert.Equal(OutgoingLacks.None, rig.View.PassThroughLacks);
        Assert.Equal(OutgoingLacks.None, rig.View.TranslatingLacks);
    }

    [Fact]
    public void The_chooser_in_a_visible_window_opens_the_stream_and_closes_it_ten_seconds_after_the_window_hides()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();

        rig.ShowMicrophoneChooser();
        Assert.True(microphone.Stream!.IsRunning);
        microphone.Feed(Signals.Constant(0.5f, Ms(100), 48_000, channels: 2));
        rig.Advance(Ms(100));
        Assert.NotEmpty(rig.MicrophoneLevels);

        rig.ShowWindow(false);
        Rest(rig, 9 * Second);
        Assert.True(microphone.Stream.IsRunning);
        Rest(rig, Second);
        Assert.True(microphone.Stream.IsDisposed);
        Assert.True(rig.View.Microphone.Present);

        rig.ShowWindow(true);
        Assert.Equal(2, microphone.Streams.Count);
        Assert.True(microphone.Stream!.IsRunning);
    }

    [Fact]
    public void Leaving_the_chooser_closes_after_ten_seconds_and_coming_back_first_keeps_the_one_stream()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.ShowMicrophoneChooser(1);

        rig.ShowMicrophoneChooser(null);
        Rest(rig, 5 * Second);
        rig.ShowMicrophoneChooser(2);
        Rest(rig, 20 * Second);
        Assert.True(Assert.Single(microphone.Streams).IsRunning);

        rig.ShowMicrophoneChooser(null);
        Rest(rig, 10 * Second);
        Assert.True(Assert.Single(microphone.Streams).IsDisposed);
    }

    [Fact]
    public void Choosing_an_absent_microphone_or_losing_it_during_the_rest_closes_the_capture_at_once()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.ShowMicrophoneChooser();
        rig.ShowMicrophoneChooser(null);

        rig.ChooseMicrophone("mic-elsewhere", "Desk Microphone");
        Assert.True(microphone.Stream!.IsDisposed);
        // The capture went with it: choosing the first again opens nothing until something demands it.
        rig.ChooseMicrophone();
        Assert.Single(microphone.Streams);

        rig.ShowMicrophoneChooser();
        rig.ShowMicrophoneChooser(null);
        microphone.Remove();
        rig.Settle();
        Assert.True(microphone.Stream!.IsDisposed);
        Assert.False(rig.View.Microphone.Present);
    }

    [Fact]
    public void Closing_directions_during_the_rest_closes_the_stream_at_once()
    {
        var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.ShowMicrophoneChooser();
        rig.ShowMicrophoneChooser(null);

        rig.Dispose();

        Assert.True(microphone.Stream!.IsDisposed);
    }

    [Fact]
    public void Closing_directions_in_pass_through_closes_the_stream_and_opens_no_other()
    {
        var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);

        rig.Dispose();

        Assert.True(Assert.Single(microphone.Streams).IsDisposed);
    }

    [Fact]
    public void A_refused_switch_does_not_put_off_the_close()
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        rig.ShowMicrophoneChooser();
        rig.ShowMicrophoneChooser(null);
        rig.Local.SetReady(false);
        Rest(rig, 9 * Second);

        Assert.False(rig.Switch(OutgoingMode.Translating).Accepted);
        Rest(rig, Second);

        Assert.True(Assert.Single(microphone.Streams).IsDisposed);
    }

    [Fact]
    public void A_microphone_that_will_not_reopen_when_preparation_ends_refuses_translating()
    {
        var held = new HeldAudioReports();
        using var rig = new DirectionsRig(audioListener: held.Between);
        var microphone = rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        held.Holding = true;
        microphone.RefusesToOpen = true;
        microphone.FailStream();

        var cueStart = headphones.Handed.Length;
        preparation.Finish();
        rig.WaitForView(view => view.Setback is not null);
        rig.Advance(Ms(800));

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(new OutgoingSetback(OutgoingMode.Translating, Refused: true, OutgoingLacks.Microphone), rig.View.Setback);
        HeardCues.AssertCue(ProductSound.Warning, Signals.Channel(headphones.Handed[cueStart..], 2, 0), tolerance: 1e-4f);
    }

    [Theory]
    [InlineData(OutgoingMode.PassThrough)]
    [InlineData(OutgoingMode.Translating)]
    public void A_mode_that_carries_the_microphone_holds_it_and_off_lets_it_go_ten_seconds_later(OutgoingMode mode)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();

        Assert.True(rig.Switch(mode).Accepted);
        Assert.Equal(mode, rig.View.Mode);
        Rest(rig, 30 * Second);
        Assert.True(Assert.Single(microphone.Streams).IsRunning);

        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        Rest(rig, 9 * Second);
        Assert.True(microphone.Stream!.IsRunning);
        Rest(rig, Second);
        Assert.True(microphone.Stream.IsDisposed);
    }

    [Fact]
    public void The_headphone_test_holds_the_microphone_while_it_is_on()
    {
        using var rig = new DirectionsRig(withCable: false);
        var microphone = rig.MakeEverythingPresent();
        ChooseHeadphones(rig);

        Assert.True(rig.Ask(StartTest).Accepted);
        Rest(rig, 30 * Second);
        Assert.True(Assert.Single(microphone.Streams).IsRunning);

        Assert.True(rig.Ask(StopTest).Accepted);
        Rest(rig, 10 * Second);
        Assert.True(microphone.Stream!.IsDisposed);
    }

    [Theory]
    [InlineData(OutgoingMode.PassThrough, false)]
    [InlineData(OutgoingMode.PassThrough, true)]
    [InlineData(OutgoingMode.Translating, false)]
    [InlineData(OutgoingMode.Translating, true)]
    public void A_stream_Windows_will_not_open_or_start_refuses_the_switch_with_the_warning_alone(OutgoingMode mode, bool failStart)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Refuse(microphone, failStart, true);
        var preparations = rig.Local.PreparationCount;

        var cueStart = headphones.Handed.Length;
        var answer = rig.Switch(mode);
        rig.Advance(Ms(800));

        Assert.False(answer.Accepted);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(new OutgoingSetback(mode, Refused: true, OutgoingLacks.Microphone), rig.View.Setback);
        Assert.Equal(preparations, rig.Local.PreparationCount);
        HeardCues.AssertCue(ProductSound.Warning, Signals.Channel(headphones.Handed[cueStart..], 2, 0), tolerance: 1e-4f);

        // Windows lets the same listed endpoint open again: the next switch retries it, with no unplugging.
        Refuse(microphone, failStart, false);
        Assert.True(rig.Switch(mode).Accepted);
        Assert.Equal(mode, rig.View.Mode);
        Assert.True(microphone.Stream!.IsRunning);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stream_Windows_will_not_open_or_start_refuses_the_headphone_test_and_the_chooser_recovers_it(bool failStart)
    {
        using var rig = new DirectionsRig(withCable: false);
        var microphone = rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        Refuse(microphone, failStart, true);

        var answer = rig.Ask(StartTest);

        Assert.False(answer.Accepted);
        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.Equal(new HeadphoneTestSetback(Refused: true, OutgoingLacks.Microphone), rig.View.HeadphoneTest.Setback);
        Assert.False(rig.View.Microphone.Present);

        // A visit to Audio's chooser tries the still-listed endpoint again.
        Refuse(microphone, failStart, false);
        rig.ShowMicrophoneChooser();
        Assert.True(rig.View.Microphone.Present);
        Assert.True(microphone.Stream!.IsRunning);
        Assert.True(rig.Ask(StartTest).Accepted);
    }

    [Fact]
    public void A_chooser_refresh_that_discovers_a_missing_default_ends_pass_through()
    {
        using var rig = new DirectionsRig();
        var mic = rig.MakeEverythingPresent();
        rig.Edge.SetDefault(EndpointFlow.Capture, mic);
        Assert.True(rig.Settings.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.Edge.SetDefault(EndpointFlow.Capture, null, notify: false);

        rig.ShowMicrophoneChooser();
        rig.Settle();
        Assert.False(rig.View.Microphone.Present);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
    }

    [Fact]
    public void A_report_Audio_made_before_its_answer_cannot_undo_a_switch_the_answer_allowed()
    {
        var held = new HeldAudioReports();
        using var rig = new DirectionsRig(audioListener: held.Between);
        var microphone = rig.MakeEverythingPresent();
        microphone.RefusesToOpen = true;
        held.Holding = true;
        rig.ShowMicrophoneChooser();
        rig.ShowMicrophoneChooser(null);
        Assert.False(rig.View.Microphone.Present);

        microphone.RefusesToOpen = false;
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        held.Release();
        rig.Settle();

        Assert.True(held.Released > 0);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        Assert.Null(rig.View.Setback);
        Assert.True(microphone.Stream!.IsRunning);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(true, false, true)]
    public async Task A_device_swap_takes_its_answer_even_while_another_notice_is_being_delivered(
        bool test, bool windowsDefault, bool refuse)
    {
        var notices = new HeldAudioReports();
        using var rig = new DirectionsRig(audioListener: notices.Between) { AcknowledgeEachEntry = true };
        var mic = rig.MakeEverythingPresent();
        var first = test ? ChooseHeadphones(rig) : mic;
        var second = test ? rig.Edge.AddHeadphones("b", "Second") : rig.AddMicrophone("b", "Second");
        var flow = test ? EndpointFlow.Render : EndpointFlow.Capture;
        var spare = rig.AddMicrophone("spare", "Unused");
        void Choose(StandInEndpoint endpoint)
        {
            rig.Edge.SetDefault(flow, endpoint, notify: false);
            var device = windowsDefault ? DeviceChoice.WindowsDefault : new DeviceChoice(endpoint.Endpoint.Id, endpoint.Endpoint.Name);
            Assert.True((test ? rig.Settings.ChooseHeadphones(device) : rig.Settings.ChooseMicrophone(device)).IsSaved);
            rig.Settle();
        }

        Choose(first);
        Assert.True((test ? rig.Ask(StartTest) : rig.Switch(OutgoingMode.Translating)).Accepted);
        rig.Settle();
        bool Active() => test ? rig.View.HeadphoneTest.Active : rig.View.Mode == OutgoingMode.Translating;
        AudioDeviceView Device() => test ? rig.View.Headphones : rig.View.Microphone;
        await notices.WhileDelivering(spare, () =>
        {
            Choose(second);
            Assert.True(Active());
            Assert.True(Device().Present);
            Assert.Equal("b", Device().EndpointId);
            Assert.True(second.Stream!.IsRunning);

            // A -> B -> A, or a default that moves twice without a separate Windows notification.
            first.RefusesToOpen = refuse;
            Choose(first);
            Assert.Equal(!refuse, Active());
            Assert.Equal(!refuse, Device().Present);
            Assert.Equal(first.Endpoint.Id, Device().EndpointId);
        });
        rig.Settle();
        Assert.Equal(!refuse, Active());
        Assert.Equal(!refuse, Device().Present);
        if (refuse)
        {
            return;
        }

        mic.Sound = _ => 0.25f;
        rig.Hold();
        Assert.Empty(rig.ClipFrames());
        Assert.Contains(rig.EndRecognize("speech").Samples, sample => sample > 0);
        rig.EndTranslate("translated");
        rig.EndSynthesize();
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(test, rig.Entry(1).IsTest);
        Assert.Contains((test ? first : rig.Cable!).Handed, sample => sample != 0);
        if (test)
        {
            Assert.Empty(rig.ClipFrames());
        }

        // A real loss must end the route even if the same endpoint has already reopened by delivery.
        await notices.WhileDelivering(spare, () =>
        {
            var old = first.Stream!;
            first.FailStream();
            Choose(first);
            Assert.False(Active());
            Assert.True(Device().Present);
            Assert.NotSame(old, first.Stream);
        });
        rig.Settle();
        Assert.False(Active());
        Assert.True(Device().Present);
    }

    private static void Refuse(StandInEndpoint microphone, bool failStart, bool refuse)
    {
        if (failStart)
        {
            microphone.RefusesToStart = refuse;
        }
        else
        {
            microphone.RefusesToOpen = refuse;
        }
    }

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }

    private static Intent StartTest => new(Intent.StartHeadphoneTestName, new Dictionary<string, string>());

    private static Intent StopTest => new(Intent.StopHeadphoneTestName, new Dictionary<string, string>());

    // An intent is answered before Directions' after-event judgement runs, so it settles before time moves.
    private static void Rest(DirectionsRig rig, TimeSpan span)
    {
        rig.Settle();
        rig.Clock.Advance(span);
        rig.Settle();
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
