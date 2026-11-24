using TranslationPortal.Audio;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// Audio's shutdown closes every stream it opened and ends its subscription to the edge: the virtual microphone falls
/// silent, a clip playing is reported ended once, and nothing is reported after (Composition Audio, R2).
/// </summary>
public sealed class ShutdownTests
{
    private const int Rate = 48_000;

    [Fact]
    public void After_shutdown_every_stream_Audio_opened_is_disposed_and_a_playing_clip_is_reported_ended_once()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k) { ConfirmEachBlock = true };
        var microphone = rig.ChooseMicrophone(StandInAudioEdge.Mono48k);
        rig.Router.SetMicrophoneGain(1, rig.Clock.Now);
        microphone.Feed(Signals.Constant(0.25f, TimeSpan.FromSeconds(2), Rate));
        rig.Router.Play(new Clip(7, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Contains(new ClipEvent(7, null, null), rig.ClipEvents.Select(clip => clip with { StartedAt = null }));

        rig.Router.Shutdown();

        Assert.True(rig.Cable!.Stream!.IsDisposed);
        Assert.True(microphone.Stream!.IsDisposed);
        Assert.Equal([new ClipEvent(7, null, ClipEnd.LostWithEndpoint)], rig.ClipEvents.Where(clip => clip.End is not null));
    }

    [Fact]
    public void After_shutdown_the_edges_notice_reaches_nothing_and_no_report_follows()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k) { ConfirmEachBlock = true };
        var microphone = rig.ChooseMicrophone(StandInAudioEdge.Mono48k);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
        var opened = rig.Edge.Opened.Count;
        var heard = rig.Events.Count;
        var handed = rig.Cable!.FramesHanded;

        rig.Router.Shutdown();
        rig.Edge.AddMicrophone("mic-2", "USB Microphone");
        microphone.Remove();
        microphone.Return();
        rig.Router.ChooseMicrophone(new DeviceChoice("mic-2", "USB Microphone"));
        rig.Router.Play(new Clip(8, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Router.Stop(8);
        rig.Edge.Advance(TimeSpan.FromSeconds(1));
        rig.Router.Shutdown();

        Assert.Equal(opened, rig.Edge.Opened.Count);
        Assert.Equal(heard, rig.Events.Count);
        Assert.Equal(handed, rig.Cable.FramesHanded);
    }

    [Fact]
    public void A_notice_already_on_its_way_at_shutdown_lists_nothing_and_opens_nothing()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.ChooseMicrophone(StandInAudioEdge.Mono48k);
        var onItsWay = rig.Edge.NoticeOnItsWay();
        var opened = rig.Edge.Opened.Count;
        var heard = rig.Events.Count;

        rig.Router.Shutdown();
        onItsWay();

        Assert.Equal(opened, rig.Edge.Opened.Count);
        Assert.Equal(heard, rig.Events.Count);
    }

    [Fact]
    public void Shutdown_returns_only_once_a_playing_clips_end_has_reached_the_listener_through_another_threads_report()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.Router.ChooseMicrophone(new DeviceChoice("mic-2", "USB Microphone"));
        rig.Router.Play(new Clip(9, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        rig.Answer = heard =>
        {
            if (heard is PresenceReport { Device: AudioDevice.Microphone, IsPresent: true })
            {
                held.Set();
                release.Wait();
            }
        };

        // Another thread is in the middle of handing the listener a report when shutdown begins.
        var arrival = new Thread(() => rig.Edge.AddMicrophone("mic-2", "USB Microphone")) { IsBackground = true };
        arrival.Start();
        Assert.True(held.Wait(TimeSpan.FromSeconds(10)));
        var heardBeforeReturning = false;
        var shutdown = new Thread(() =>
        {
            rig.Router.Shutdown();
            heardBeforeReturning = rig.ClipEvents.Contains(new ClipEvent(9, null, ClipEnd.LostWithEndpoint));
        })
        { IsBackground = true };
        shutdown.Start();

        // Released once shutdown has returned or is waiting; either way the end must be heard by the time it returns.
        while (shutdown.IsAlive && (shutdown.ThreadState & ThreadState.WaitSleepJoin) == 0)
        {
            Thread.Yield();
        }

        release.Set();
        shutdown.Join();
        arrival.Join();

        Assert.True(heardBeforeReturning, "Shutdown returned while the clip's end was still on its way.");
    }

    [Fact]
    public void A_listener_that_threw_leaves_no_drain_for_shutdown_to_wait_on()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        rig.Answer = heard => throw new InvalidOperationException("The listener failed.");
        Assert.Throws<InvalidOperationException>(() => rig.Router.ChooseMicrophone(new DeviceChoice("mic-2", "USB Microphone")));
        rig.Answer = null;

        var shutdown = new Thread(rig.Router.Shutdown) { IsBackground = true };
        shutdown.Start();

        Assert.True(shutdown.Join(TimeSpan.FromSeconds(10)), "Shutdown waited on a drain that had ended.");
    }
}
