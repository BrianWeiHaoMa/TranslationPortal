using TranslationPortal.Audio;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// One clip at a time on the virtual microphone, converted to the endpoint's format, with its start, its one end, and a
/// stop that hands nothing more of it (Composition Audio; G6, G12, G18).
/// </summary>
public sealed class ClipTests
{
    private const int Rate = 48_000;

    [Fact]
    public void A_one_second_24_kHz_clip_occupies_one_second_at_the_edge_on_every_channel_at_its_gain()
    {
        var rig = new AudioRig(StandInAudioEdge.Stereo48k);

        rig.Router.Play(new Clip(1, Signals.Tone(1_000, 0.8, TimeSpan.FromSeconds(1), 24_000), 24_000, 0.5));
        rig.Edge.Advance(TimeSpan.FromSeconds(1.5));

        var handed = rig.Cable!.Handed;
        var left = Signals.Channel(handed, 2, 0);
        Assert.Equal(left, Signals.Channel(handed, 2, 1));
        var first = Signals.FirstAbove(left, 0.01f);
        var last = Signals.LastAbove(left, 0.01f);
        Assert.InRange(last - first, Rate - 60, Rate + 60);
        var middle = left.AsSpan(first + 4_800, 38_400);
        Assert.InRange(Signals.Decibels(Signals.AmplitudeAt(middle, 1_000, Rate), 0.4), -0.5, 0.5);
        Assert.True(Signals.AmplitudeAt(middle, 2_000, Rate) < 0.005, "The clip played at the wrong pitch.");
    }

    [Fact]
    public void The_clip_and_the_microphone_arrive_summed_and_the_microphone_going_to_0_leaves_the_clip_playing()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k) { ConfirmEachBlock = true };
        var microphone = rig.ChooseMicrophone();
        rig.Router.SetMicrophoneGain(1, rig.Clock.Now);
        microphone.Feed(Signals.Constant(0.25f, TimeSpan.FromSeconds(2), Rate));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));

        rig.Router.Play(new Clip(1, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Contains(0.75f, rig.Cable!.Handed);

        var handedBefore = rig.Cable.FramesHanded;
        rig.Router.SetMicrophoneGain(0, rig.Clock.Now);
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        var before = rig.Cable.Handed[..handedBefore];
        var after = rig.Cable.Handed[handedBefore..];
        Assert.DoesNotContain(0.75f, after);
        Assert.DoesNotContain(0.25f, after);
        Assert.Equal(Rate - before.Count(sample => sample == 0.75f), after.Count(sample => sample == 0.5f));
        Assert.Equal(new ClipEvent(1, null, ClipEnd.PlayedWhole), rig.ClipEvents.Last());
    }

    [Fact]
    public void The_start_is_the_instant_the_first_sample_began_to_play_and_a_clip_played_whole_ends_once_after_its_last()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(35));

        rig.Router.Play(new Clip(7, Signals.Constant(0.5f, TimeSpan.FromMilliseconds(200), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        var handed = rig.Cable!.Handed;
        var firstFrame = Signals.FirstAbove(handed, 0);
        var lastFrame = Signals.LastAbove(handed, 0);
        Assert.Equal(9_600, lastFrame - firstFrame + 1);
        var events = rig.ClipEvents.ToList();
        Assert.Equal(2, events.Count);
        var started = events[0];
        Assert.Equal(7, started.ClipId);
        var firstPlayed = rig.Cable.InstantOfFrame(firstFrame);
        Assert.InRange((started.StartedAt!.Value - firstPlayed).Ticks, -1, 1);
        Assert.True(rig.ArrivalOf(started) >= firstPlayed, "The start was reported before the clip began to play.");
        Assert.Equal(new ClipEvent(7, null, ClipEnd.PlayedWhole), events[1]);
        Assert.True(rig.ArrivalOf(events[1]) >= rig.Cable.InstantOfFrame(lastFrame + 1), "The end was reported before the last sample played.");
    }

    [Fact]
    public void A_stop_hands_nothing_more_of_the_clip_and_it_ends_stopped_once_what_was_handed_has_played()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.Router.Play(new Clip(3, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));

        var handedAtStop = rig.Cable!.FramesHanded;
        rig.Router.Stop(3);
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        var handed = rig.Cable.Handed;
        Assert.All(handed[handedAtStop..], sample => Assert.Equal(0f, sample));
        var events = rig.ClipEvents.ToList();
        Assert.Equal(2, events.Count);
        Assert.NotNull(events[0].StartedAt);
        Assert.Equal(new ClipEvent(3, null, ClipEnd.Stopped), events[1]);
        Assert.True(rig.ArrivalOf(events[1]) >= rig.Cable.InstantOfFrame(Signals.LastAbove(handed, 0) + 1), "The end was reported while handed samples could still play.");
    }

    [Fact]
    public void A_clip_stopped_before_any_of_it_was_handed_ends_stopped_with_no_start()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.Router.Play(new Clip(4, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Router.Stop(4);
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.All(rig.Cable!.Handed, sample => Assert.Equal(0f, sample));
        Assert.Equal([new ClipEvent(4, null, ClipEnd.Stopped)], rig.ClipEvents);
    }

    [Fact]
    public void A_clip_whose_first_samples_were_handed_before_the_stop_still_plays_them_and_reports_its_start_before_its_end()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.Router.Play(new Clip(5, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(StandInAudioEdge.Period);
        Assert.Contains(0.5f, rig.Cable!.Handed);
        Assert.Empty(rig.ClipEvents);

        rig.Router.Stop(5);
        var handedAtStop = rig.Cable.FramesHanded;
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));

        Assert.All(rig.Cable.Handed[handedAtStop..], sample => Assert.Equal(0f, sample));
        var events = rig.ClipEvents.ToList();
        Assert.Equal(2, events.Count);
        Assert.Equal(5, events[0].ClipId);
        Assert.NotNull(events[0].StartedAt);
        Assert.Equal(new ClipEvent(5, null, ClipEnd.Stopped), events[1]);
    }

    [Fact]
    public void A_clip_that_had_played_whole_before_the_stop_arrived_ends_played_whole()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.Router.Play(new Clip(6, Signals.Constant(0.5f, TimeSpan.FromMilliseconds(50), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(200));

        rig.Router.Stop(6);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));

        Assert.Equal(ClipEnd.PlayedWhole, Assert.Single(rig.ClipEvents, clipEvent => clipEvent.End is not null).End);
    }

    [Fact]
    public void The_endpoint_going_while_a_clip_plays_ends_it_lost()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.Router.Play(new Clip(8, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));

        rig.Cable!.Remove();
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));

        var events = rig.ClipEvents.ToList();
        Assert.Equal(2, events.Count);
        Assert.NotNull(events[0].StartedAt);
        Assert.Equal(new ClipEvent(8, null, ClipEnd.LostWithEndpoint), events[1]);
    }

    [Fact]
    public void A_clip_whose_stream_fails_while_it_plays_ends_lost_and_the_next_clip_can_follow()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.Router.Play(new Clip(9, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));

        rig.Cable!.FailStream();

        Assert.Equal(new ClipEvent(9, null, ClipEnd.LostWithEndpoint), rig.ClipEvents.Last());
        rig.Router.Play(new Clip(10, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        Assert.Equal(new ClipEvent(10, null, ClipEnd.LostWithEndpoint), rig.ClipEvents.Last());
    }

    [Fact]
    public void A_clip_given_while_the_virtual_microphone_is_missing_ends_lost_with_no_start()
    {
        var rig = new AudioRig(withCable: false);

        rig.Router.Play(new Clip(11, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));

        Assert.Equal([new ClipEvent(11, null, ClipEnd.LostWithEndpoint)], rig.ClipEvents);
    }

    [Theory]
    [InlineData(24_000)]
    [InlineData(Rate)]
    public void A_clip_with_no_samples_ends_played_whole_once_with_no_start_and_the_next_clip_plays(int rate)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);

        rig.Router.Play(new Clip(15, [], rate, 1));
        Assert.Equal([new ClipEvent(15, null, ClipEnd.PlayedWhole)], rig.ClipEvents);
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal([new ClipEvent(15, null, ClipEnd.PlayedWhole)], rig.ClipEvents);
        Assert.All(rig.Cable!.Handed, sample => Assert.Equal(0f, sample));
        rig.Router.Play(new Clip(16, Signals.Constant(0.5f, TimeSpan.FromMilliseconds(50), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Contains(0.5f, rig.Cable.Handed);
        Assert.Equal(new ClipEvent(16, null, ClipEnd.PlayedWhole), rig.ClipEvents.Last());
    }

    [Fact]
    public void A_second_clip_before_the_first_has_ended_is_refused()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.Router.Play(new Clip(12, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));

        Assert.Throws<InvalidOperationException>(() => rig.Router.Play(new Clip(13, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1)));
    }

    [Theory]
    [InlineData(0, 1.0)]
    [InlineData(24_000, -0.1)]
    [InlineData(24_000, 1.1)]
    [InlineData(24_000, double.NaN)]
    public void A_clip_with_no_rate_or_a_gain_outside_0_to_1_is_refused(int rate, double gain)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);

        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Router.Play(new Clip(14, [0.5f], rate, gain)));
        Assert.Empty(rig.ClipEvents);
    }
}
