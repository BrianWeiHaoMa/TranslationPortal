using TranslationPortal.Audio;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

public sealed class CableLatestStartTests
{
    private const int Rate = 48_000;
    private static readonly TimeSpan VoiceLength = TimeSpan.FromMilliseconds(150);

    [Theory]
    [InlineData(20, true)]
    [InlineData(60, false)]
    public void The_same_deadline_admits_equality_and_expires_a_later_first_frame(int aheadMs, bool plays)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k, cableRenderAhead: TimeSpan.FromMilliseconds(aheadMs));
        var deadline = rig.Clock.Now + TimeSpan.FromMilliseconds(20);
        var voice = Signals.Constant(0.5f, VoiceLength, Rate);
        rig.Router.Play(new Clip(1, voice, Rate, 1) { LatestStart = deadline });

        rig.Edge.Advance(StandInAudioEdge.Period);
        Assert.True(rig.Clock.Now < deadline);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(350));

        var cable = rig.Cable!;
        if (plays)
        {
            var first = Signals.FirstAbove(cable.Handed, 0);
            Assert.Equal(deadline, cable.InstantOfFrame(first));
            Assert.Equal(voice, Signals.NonSilent(cable.Handed));
            Assert.Equal([new ClipEvent(1, deadline, null), new ClipEvent(1, null, ClipEnd.PlayedWhole)], rig.ClipEvents);
        }
        else
        {
            Assert.Empty(Signals.NonSilent(cable.Handed));
            Assert.Equal([new ClipEvent(1, null, ClipEnd.Expired)], rig.ClipEvents);
        }
    }

    [Fact]
    public void Expiry_releases_the_monitor_and_leaves_the_independent_microphone_mixed_with_the_next_clip()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k, cableRenderAhead: TimeSpan.FromMilliseconds(60))
        {
            ConfirmEachBlock = true,
        };
        var cable = rig.Cable!;
        var headphones = rig.ChooseHeadphones(renderAhead: TimeSpan.FromMilliseconds(20));
        var microphone = rig.ChooseMicrophone();
        rig.Router.SetMonitorVolume(0.5);
        rig.Router.SetMicrophoneGain(0.5, rig.Clock.Now);
        microphone.Feed(Signals.Constant(0.25f, TimeSpan.FromSeconds(1), Rate));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
        var beforeExpiry = cable.FramesHanded;

        var expired = Signals.Constant(0.5f, VoiceLength, Rate);
        rig.Router.Play(new Clip(1, expired, Rate, 1) { LatestStart = rig.Clock.Now + TimeSpan.FromMilliseconds(20) }, 2);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));

        Assert.Equal([0.125f], cable.Handed[beforeExpiry..].Distinct());
        Assert.Empty(Signals.NonSilent(headphones.Handed));
        Assert.Equal([new ClipEvent(1, null, ClipEnd.Expired), new ClipEvent(2, null, ClipEnd.Expired)], rig.ClipEvents);

        var next = Signals.Constant(0.25f, VoiceLength, Rate);
        rig.Router.Play(new Clip(3, next, Rate, 1) { LatestStart = rig.Clock.Now + TimeSpan.FromMilliseconds(100) }, 4);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(350));

        var playedCable = cable.Handed[..(int)cable.PlayedFrames];
        var playedHeadphones = headphones.Handed[..(int)headphones.PlayedFrames];
        Assert.Equal(next.Length, playedCable.Count(sample => sample == 0.375f));
        Assert.DoesNotContain(0.625f, playedCable);
        Assert.Equal(next.Select(sample => sample * 0.5f), Signals.NonSilent(playedHeadphones));
        var cableStart = cable.InstantOfFrame(Array.IndexOf(playedCable, 0.375f));
        var monitorStart = headphones.InstantOfFrame(Signals.FirstAbove(playedHeadphones, 0));
        Assert.Equal(
            [
                new ClipEvent(3, cableStart, null),
                new ClipEvent(4, monitorStart, null),
                new ClipEvent(3, null, ClipEnd.PlayedWhole),
                new ClipEvent(4, null, ClipEnd.PlayedWhole),
            ],
            rig.ClipEvents.Skip(2));
    }

    [Fact]
    public void A_stand_in_buffer_that_has_already_run_dry_cannot_promise_a_past_frame()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k, cableRenderAhead: TimeSpan.Zero);
        var deadline = rig.Clock.Now + StandInAudioEdge.Period;
        rig.Router.Play(new Clip(1, [0.5f, 0.5f], Rate, 1) { LatestStart = deadline });

        rig.Edge.Advance(StandInAudioEdge.Period);
        Assert.Empty(Signals.NonSilent(rig.Cable!.Handed));
        Assert.Empty(rig.ClipEvents);

        rig.Edge.Advance(StandInAudioEdge.Period);
        Assert.Equal([new ClipEvent(1, null, ClipEnd.Expired)], rig.ClipEvents);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stopping_or_losing_a_timed_clip_before_a_fill_keeps_the_existing_reason(bool removeCable)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var voice = Signals.Constant(0.5f, VoiceLength, Rate);
        rig.Router.Play(new Clip(1, voice, Rate, 1) { LatestStart = rig.Clock.Now });

        if (removeCable)
        {
            rig.Cable!.Remove();
        }
        else
        {
            rig.Router.Stop(1);
        }

        rig.Edge.Advance(TimeSpan.FromMilliseconds(350));

        var expected = removeCable ? ClipEnd.LostWithEndpoint : ClipEnd.Stopped;
        Assert.Equal([new ClipEvent(1, null, expected)], rig.ClipEvents);
        Assert.Empty(Signals.NonSilent(rig.Cable!.Handed));
    }
}
