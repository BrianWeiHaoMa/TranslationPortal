using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

public sealed class MonitorTests
{
    private const int Rate = 48_000;
    private const long CableId = 1;
    private const long MonitorId = 2;

    [Theory]
    [InlineData(60, 20)]
    [InlineData(20, 60)]
    public void Each_copy_follows_confirmed_cable_frames_even_when_the_render_buffers_differ(int cableMs, int headphoneMs)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k, cableRenderAhead: TimeSpan.FromMilliseconds(cableMs));
        var headphones = rig.ChooseHeadphones(renderAhead: TimeSpan.FromMilliseconds(headphoneMs));
        var cable = rig.Cable!;
        var voice = Voice();
        rig.Router.SetMonitorVolume(1);
        rig.Router.Play(new Clip(CableId, voice, Rate, 0.25), MonitorId);

        for (var i = 0; i < 85; i++)
        {
            rig.Edge.Advance(StandInAudioEdge.Period);
            var playedToTheCall = Signals.NonSilent(cable.Handed[..(int)cable.PlayedFrames]);
            var handedToHeadphones = Signals.NonSilent(headphones.Handed);
            Assert.True(handedToHeadphones.Length <= playedToTheCall.Length, "The monitor got a frame before the cable played it.");
        }

        var headphoneFrames = headphones.Handed;
        var first = Signals.FirstAbove(headphoneFrames, 0f);
        Assert.True(first >= 0);
        var last = Signals.LastAbove(headphoneFrames, 0f);
        Assert.Equal(voice, headphoneFrames[first..(last + 1)]);
        Assert.Equal(voice.Select(sample => sample * 0.25f), Signals.NonSilent(cable.Handed));
        var cableStart = Assert.Single(rig.ClipEvents, e => e.ClipId == CableId && e.StartedAt.HasValue).StartedAt!.Value;
        var monitorStart = Assert.Single(rig.ClipEvents, e => e.ClipId == MonitorId && e.StartedAt.HasValue).StartedAt!.Value;
        Assert.True(monitorStart >= cableStart && monitorStart < cableStart.PlusFrames(voice.Length, Rate));
        Assert.Contains(new ClipEvent(MonitorId, null, ClipEnd.PlayedWhole), rig.ClipEvents);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(1001)]
    public void The_whole_copy_including_a_partial_final_buffer_is_converted_for_the_headphones(int samples)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var headphones = rig.ChooseHeadphones(format: AudioFormat.Mono16k);
        var clip = Enumerable.Repeat(0.5f, samples).ToArray();
        rig.Router.SetMonitorVolume(1);
        rig.Router.Play(new Clip(CableId, clip, Rate, 1), MonitorId);

        rig.Edge.Advance(TimeSpan.FromMilliseconds(150));

        Assert.Equal(Resampler.ConvertWhole(clip, Rate, 16_000), Signals.NonSilent(headphones.Handed));
        Assert.Equal(new ClipEvent(MonitorId, null, ClipEnd.PlayedWhole), rig.ClipEvents.Last());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Lost_cable_playback_leaves_no_more_of_the_copy(bool alreadyPlaying)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var headphones = rig.ChooseHeadphones();
        rig.Router.SetMonitorVolume(1);
        rig.Router.Play(new Clip(CableId, Voice(), Rate, 1), MonitorId);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(alreadyPlaying ? 80 : 10));
        Assert.NotEmpty(Signals.NonSilent(rig.Cable!.Handed));
        Assert.Equal(alreadyPlaying, Signals.NonSilent(headphones.Handed).Length > 0);
        var atLoss = headphones.FramesHanded;

        rig.Cable.Remove();
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.Empty(Signals.NonSilent(headphones.Handed[atLoss..]));
        Assert.Contains(new ClipEvent(CableId, null, ClipEnd.LostWithEndpoint), rig.ClipEvents);
        Assert.Contains(new ClipEvent(MonitorId, null, ClipEnd.LostWithEndpoint), rig.ClipEvents);
        Assert.Equal(alreadyPlaying, rig.ClipEvents.Any(e => e.ClipId == MonitorId && e.StartedAt.HasValue));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Headphones_arriving_mid_clip_pick_up_from_the_current_position(bool startedPresent)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var headphones = rig.ChooseHeadphones();
        if (!startedPresent)
        {
            headphones.Remove();
        }

        var voice = Voice();
        rig.Router.SetMonitorVolume(1);
        rig.Router.Play(new Clip(CableId, voice, Rate, 1), MonitorId);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(70));
        if (startedPresent)
        {
            Assert.Contains(0.125f, headphones.Handed);
            headphones.Remove();
        }

        rig.Edge.Advance(TimeSpan.FromMilliseconds(200));
        headphones.Return();
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        var late = Signals.NonSilent(headphones.Handed);
        Assert.NotEmpty(late);
        Assert.All(late, frame => Assert.Equal(0.25f, frame));
        Assert.Equal(voice, Signals.NonSilent(rig.Cable!.Handed));
        Assert.Single(rig.ClipEvents, e => e.ClipId == MonitorId && e.StartedAt.HasValue);
        Assert.Contains(new ClipEvent(MonitorId, null, ClipEnd.LostWithEndpoint), rig.ClipEvents);
    }

    [Fact]
    public void Stopping_the_monitor_by_its_own_identifier_leaves_the_cable_playing()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var headphones = rig.ChooseHeadphones();
        var voice = Voice();
        rig.Router.SetMonitorVolume(1);
        rig.Router.Play(new Clip(CableId, voice, Rate, 1), MonitorId);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
        var atStop = headphones.FramesHanded;
        Assert.NotEmpty(Signals.NonSilent(headphones.Handed));

        rig.Router.StopOnHeadphones(MonitorId);
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.Empty(Signals.NonSilent(headphones.Handed[atStop..]));
        Assert.Equal(voice, Signals.NonSilent(rig.Cable!.Handed));
        Assert.Contains(new ClipEvent(MonitorId, null, ClipEnd.Stopped), rig.ClipEvents);
        Assert.Contains(new ClipEvent(CableId, null, ClipEnd.PlayedWhole), rig.ClipEvents);
    }

    [Fact]
    public void Stopping_only_the_cable_allows_its_already_submitted_frames_to_be_monitored()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var headphones = rig.ChooseHeadphones();
        rig.Router.SetMonitorVolume(1);
        rig.Router.Play(new Clip(CableId, Voice(), Rate, 1), MonitorId);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
        var cableFrames = Signals.NonSilent(rig.Cable!.Handed);
        Assert.True(Signals.NonSilent(headphones.Handed).Length < cableFrames.Length);

        rig.Router.Stop(CableId);
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(cableFrames, Signals.NonSilent(rig.Cable.Handed));
        Assert.Equal(cableFrames, Signals.NonSilent(headphones.Handed));
        Assert.Contains(new ClipEvent(CableId, null, ClipEnd.Stopped), rig.ClipEvents);
        Assert.Contains(new ClipEvent(MonitorId, null, ClipEnd.Stopped), rig.ClipEvents);
    }

    [Theory]
    [InlineData(false, ClipEnd.PlayedWhole)]
    [InlineData(true, ClipEnd.LostWithEndpoint)]
    public void A_monitor_stop_after_its_last_fill_reports_what_the_headphones_actually_play(bool unplug, ClipEnd outcome)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var headphones = rig.ChooseHeadphones(renderAhead: TimeSpan.FromMilliseconds(60));
        var voice = Enumerable.Repeat(0.5f, Rate / 100).ToArray();
        rig.Router.SetMonitorVolume(1);
        rig.Router.Play(new Clip(CableId, voice, Rate, 1), MonitorId);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(voice, Signals.NonSilent(headphones.Handed));
        Assert.DoesNotContain(rig.ClipEvents, e => e.ClipId == MonitorId && e.End.HasValue);

        rig.Router.StopOnHeadphones(MonitorId);
        if (unplug)
        {
            headphones.Remove();
        }

        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(new ClipEvent(MonitorId, null, outcome), rig.ClipEvents.Last());
    }

    private static float[] Voice() =>
        [.. Enumerable.Repeat(0.125f, Rate / 10), .. Enumerable.Repeat(0.25f, Rate / 2)];

}
