using TranslationPortal.Audio;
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
        var held = new HeldMicrophoneReports();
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
    public void A_report_Audio_made_before_its_answer_cannot_undo_a_switch_the_answer_allowed()
    {
        var held = new HeldMicrophoneReports();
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

    /// <summary>Holds Audio's microphone reports back from Directions while <see cref="Holding"/>, as a drain on another thread can.</summary>
    private sealed class HeldMicrophoneReports
    {
        private readonly List<Action> held = [];

        public bool Holding { get; set; }

        public int Released { get; private set; }

        public IAudioListener Between(IAudioListener inner) => new Listener(this, inner);

        public void Release()
        {
            Holding = false;
            Released = held.Count;
            foreach (var report in held)
            {
                report();
            }
        }

        private sealed class Listener(HeldMicrophoneReports owner, IAudioListener inner) : IAudioListener
        {
            public void MicrophoneCaptured(CapturedBlock block) => inner.MicrophoneCaptured(block);

            public void MicrophoneLevelMeasured(MicrophoneReading reading) => inner.MicrophoneLevelMeasured(reading);

            public void PresenceChanged(PresenceReport report, long? microphoneStream = null) => inner.PresenceChanged(report, microphoneStream);

            public void DeviceOptionsChanged(AudioDeviceOptions options) => inner.DeviceOptionsChanged(options);

            public void VirtualCableListed(VirtualCableListing listing) => inner.VirtualCableListed(listing);

            public void ClipStarted(long clipId, TranslationPortal.Clock.Instant at) => inner.ClipStarted(clipId, at);

            public void ClipEnded(long clipId, ClipEnd end) => inner.ClipEnded(clipId, end);

            void IAudioListener.MicrophonePresenceChanged(PresenceReport report, long? microphoneStream, long order)
            {
                if (owner.Holding)
                {
                    owner.held.Add(() => inner.MicrophonePresenceChanged(report, microphoneStream, order));
                    return;
                }

                inner.MicrophonePresenceChanged(report, microphoneStream, order);
            }
        }
    }
}
