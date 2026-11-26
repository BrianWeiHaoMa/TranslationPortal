using System.Runtime.InteropServices;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio.Edge;

/// <summary>
/// A render stream keeps Windows' buffer full from its source and says what began to play from the device position,
/// never from what was handed: frame f began to play at the reported instant, never decreasing (IAudioEdge.cs; G18's
/// delay; S7).
/// </summary>
public sealed class RenderPumpTests
{
    private const int Rate = 48_000;
    private static readonly EdgeSampleFormat StereoFloat = new(Rate, 2, SampleEncoding.Float32);

    private readonly StandInClock clock = new();
    private readonly RecordingRenderSource source = new();

    [Fact]
    public void The_first_pump_fills_the_whole_buffer_and_reports_nothing_played_while_the_device_sits_at_its_start()
    {
        var buffer = new ScriptedRenderBuffer(960, Rate) { Stamp = clock.Now };
        var pump = new RenderPump(StereoFloat, buffer, source, clock);

        Assert.True(pump.Pump());

        Assert.Equal(960, buffer.Written);
        Assert.Equal(960 * 2, source.Filled);
        Assert.Empty(source.Played);
    }

    [Fact]
    public void What_played_is_the_device_positions_frame_at_its_stamp_though_far_more_was_handed()
    {
        var buffer = new ScriptedRenderBuffer(960, Rate);
        var pump = new RenderPump(StereoFloat, buffer, source, clock);
        pump.Pump();

        buffer.PlayingFrame = 480;
        buffer.Stamp = clock.Now + TimeSpan.FromMilliseconds(30);
        pump.Pump();

        Assert.Equal(960 + 480, buffer.Written);
        Assert.Equal([(480L, buffer.Stamp)], source.Played);
    }

    [Fact]
    public void A_device_position_in_other_units_is_converted_by_the_clocks_frequency()
    {
        // Some endpoints count their position in 100-nanosecond units, others in bytes.
        var buffer = new ScriptedRenderBuffer(960, Rate) { Frequency = 10_000_000 };
        var pump = new RenderPump(StereoFloat, buffer, source, clock);
        pump.Pump();

        buffer.PlayingFrame = 720;
        buffer.Stamp = clock.Now;
        pump.Pump();

        Assert.Equal(720L, source.Played.Single().Frame);
    }

    [Fact]
    public void Reports_never_go_backwards_and_a_reading_that_adds_nothing_reports_nothing()
    {
        var buffer = new ScriptedRenderBuffer(960, Rate);
        var pump = new RenderPump(StereoFloat, buffer, source, clock);
        pump.Pump();
        buffer.PlayingFrame = 600;
        buffer.Stamp = clock.Now;
        pump.Pump();

        buffer.PlayingFrame = 590;
        pump.Pump();
        buffer.PlayingFrame = 600;
        pump.Pump();
        buffer.GivesNoReading = true;
        pump.Pump();
        buffer.GivesNoReading = false;
        buffer.PlayingFrame = 900;
        buffer.Stamp = clock.Now + TimeSpan.FromMilliseconds(6.25);
        pump.Pump();

        Assert.Equal([(600L, clock.Now), (900L, clock.Now + TimeSpan.FromMilliseconds(6.25))], source.Played);
    }

    [Fact]
    public void After_the_buffer_ran_dry_the_frames_filled_later_count_from_where_the_device_had_moved_on()
    {
        var buffer = new ScriptedRenderBuffer(960, Rate);
        var pump = new RenderPump(StereoFloat, buffer, source, clock);
        pump.Pump();

        // The device played all 960 frames, then 1,040 frames of silence, before this reading.
        buffer.PlayingFrame = 2_000;
        buffer.Stamp = clock.Now;
        pump.Pump();
        Assert.Equal((959L, clock.Now.PlusFrames(959 - 2_000, Rate)), source.Played.Single());
        Assert.Equal(1_920, buffer.Written);

        // Frame 960, the first filled after the reading, plays at the device's next position.
        buffer.PlayingFrame = 2_481;
        buffer.Stamp = clock.Now + TimeSpan.FromMilliseconds(10);
        pump.Pump();
        Assert.Equal((1_440L, clock.Now + TimeSpan.FromMilliseconds(10)), source.Played[^1]);
    }

    [Fact]
    public void The_first_frame_is_reported_once_the_device_has_moved_past_it()
    {
        var buffer = new ScriptedRenderBuffer(1, Rate);
        var pump = new RenderPump(StereoFloat, buffer, source, clock);
        pump.Pump();

        buffer.PlayingFrame = 1;
        buffer.Stamp = clock.Now;
        pump.Pump();

        Assert.Equal((0L, clock.Now.PlusFrames(-1, Rate)), source.Played.Single());
    }

    [Fact]
    public void A_stream_whose_endpoint_goes_reports_failed_once_and_nothing_after()
    {
        var buffer = new ScriptedRenderBuffer(960, Rate);
        var pump = new RenderPump(StereoFloat, buffer, source, clock);
        pump.Pump();

        buffer.Gone = true;
        Assert.False(pump.Pump());
        var calls = buffer.Calls;
        Assert.False(pump.Pump());
        Assert.False(pump.Pump());

        Assert.Equal(1, source.Failures);
        Assert.Equal(0, source.CallsAfterFailure);
        Assert.Equal(calls, buffer.Calls);
    }

    [Fact]
    public void What_the_source_fills_reaches_Windows_in_its_format()
    {
        var format = new EdgeSampleFormat(Rate, 1, SampleEncoding.Int16);
        var buffer = new ScriptedRenderBuffer(4, Rate);
        var pump = new RenderPump(format, buffer, source, clock);

        pump.Pump();

        // The source filled 0, 1, 2, 3, which clip at full scale past 1.
        Assert.Equal([0, 0, 0xFF, 0x7F, 0xFF, 0x7F, 0xFF, 0x7F], buffer.Writes.Single());
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-1, false)]
    public void A_timed_cable_clip_is_judged_by_the_position_read_last_before_its_first_samples(long deadlineTicks, bool plays)
    {
        var cable = new TimedCable();
        var judged = (cable.Rig.Clock.Now + TimeSpan.FromMilliseconds(10)).PlusFrames(480, Rate);
        cable.Play(new Instant(judged.Ticks + deadlineTicks));

        var first = cable.Buffer.Written;
        cable.PumpAt(playingFrame: first - 480);

        if (plays)
        {
            Assert.Equal([0.5f, 0.5f], cable.LastWrite()[..2]);
            Assert.Empty(cable.Rig.ClipEvents);
            cable.PumpAt(playingFrame: first);
            cable.PumpAt(playingFrame: first + 480);
            Assert.Equal([new ClipEvent(1, judged, null), new ClipEvent(1, null, ClipEnd.PlayedWhole)], cable.Rig.ClipEvents);
        }
        else
        {
            Assert.DoesNotContain(cable.LastWrite(), sample => sample != 0);
            Assert.Equal([new ClipEvent(1, null, ClipEnd.Expired)], cable.Rig.ClipEvents);
        }
    }

    [Theory]
    [InlineData(48, 14, false)] // Stalled: the next frame, 10 ms away at the earlier reading, is 9 ms from the later one.
    [InlineData(288, 12, true)] // Playing on: the next frame is 4 ms from the later reading.
    public void A_position_that_moved_after_the_free_space_was_counted_is_the_one_judged(int movedFrames, int deadlineMs, bool plays)
    {
        var cable = new TimedCable();
        var clock = cable.Rig.Clock;
        clock.Advance(TimeSpan.FromMilliseconds(10));
        var deadline = clock.Now + TimeSpan.FromMilliseconds(deadlineMs);
        cable.Play(deadline);
        cable.Buffer.PlayingFrame = cable.Buffer.Written - 480;
        cable.Buffer.Stamp = clock.Now;
        cable.Buffer.AfterFreeFrames = () =>
        {
            clock.Advance(TimeSpan.FromMilliseconds(6));
            cable.Buffer.PlayingFrame += movedFrames;
            cable.Buffer.Stamp = clock.Now;
        };

        Assert.True(cable.Pump.Pump());

        Assert.True(clock.Now < deadline);
        if (plays)
        {
            Assert.Equal([0.5f, 0.5f], cable.LastWrite()[..2]);
            Assert.Empty(cable.Rig.ClipEvents);
        }
        else
        {
            Assert.DoesNotContain(cable.LastWrite(), sample => sample != 0);
            Assert.Equal([new ClipEvent(1, null, ClipEnd.Expired)], cable.Rig.ClipEvents);
        }
    }

    [Fact]
    public void A_device_position_between_frames_is_judged_from_its_exact_place()
    {
        // A 10 MHz device clock reading 200,208 is frame 960.9984: frame 1,440 is 479.0016 frames, 99,792 ticks, away.
        var cable = new TimedCable();
        cable.Buffer.Frequency = 10_000_000;
        cable.Play(cable.Rig.Clock.Now + TimeSpan.FromMilliseconds(10) + TimeSpan.FromTicks(99_800));

        cable.PumpAt(playingFrame: 961);

        Assert.Equal([0.5f, 0.5f], cable.LastWrite()[..2]);
        Assert.Empty(cable.Rig.ClipEvents);
    }

    [Fact]
    public void An_endpoint_that_goes_after_the_free_space_was_counted_loses_a_timed_clip_past_its_latest_start()
    {
        var cable = new TimedCable();
        cable.Play(cable.Rig.Clock.Now + TimeSpan.FromMilliseconds(5));
        var writes = cable.Buffer.Writes.Count;
        cable.Buffer.AfterFreeFrames = () => cable.Buffer.Gone = true;

        cable.Rig.Clock.Advance(TimeSpan.FromMilliseconds(10));
        Assert.False(cable.Pump.Pump());

        Assert.Equal(writes, cable.Buffer.Writes.Count);
        Assert.Equal([new ClipEvent(1, null, ClipEnd.LostWithEndpoint)], cable.Rig.ClipEvents);
    }

    [Theory]
    [InlineData("no reading")]
    [InlineData("at the start")]
    [InlineData("run dry")]
    [InlineData("already past")]
    public void A_timed_clip_waits_while_the_readings_cannot_tell_and_plays_from_the_next_that_can(string reading)
    {
        var cable = new TimedCable(warm: reading != "at the start");
        var clock = cable.Rig.Clock;
        cable.Play(clock.Now + TimeSpan.FromMilliseconds(100));

        var silence = 0L;
        switch (reading)
        {
            case "no reading":
                cable.Buffer.GivesNoReading = true;
                cable.PumpAt(playingFrame: cable.Buffer.Written - 480);
                cable.Buffer.GivesNoReading = false;
                break;
            case "at the start":
                // Windows has taken frames from the buffer, but the device position still reads the stream's start.
                cable.Buffer.Frequency = 1;
                cable.PumpAt(playingFrame: 480);
                cable.Buffer.Frequency = Rate;
                break;
            case "run dry":
                // The device played every frame handed, then 100 frames of silence, before this reading.
                silence = 100;
                cable.PumpAt(playingFrame: cable.Buffer.Written + silence - 1);
                break;
            case "already past":
                // A reading 20 ms old puts the next frame 10 ms ago: the buffer has run dry since.
                clock.Advance(TimeSpan.FromMilliseconds(10));
                cable.Buffer.PlayingFrame = cable.Buffer.Written - 480;
                cable.Buffer.Stamp = clock.Now - TimeSpan.FromMilliseconds(20);
                Assert.True(cable.Pump.Pump());
                break;
        }

        Assert.DoesNotContain(cable.LastWrite(), sample => sample != 0);
        Assert.Empty(cable.Rig.ClipEvents);

        var first = cable.Buffer.Written;
        var judged = (clock.Now + TimeSpan.FromMilliseconds(10)).PlusFrames(480, Rate);
        cable.PumpAt(playingFrame: first + silence - 480);
        Assert.Equal([0.5f, 0.5f], cable.LastWrite()[..2]);

        // The device position after it shows the clip starting where it was judged to.
        cable.PumpAt(playingFrame: first + silence);
        cable.PumpAt(playingFrame: first + silence + 480);
        Assert.Equal([new ClipEvent(1, judged, null), new ClipEvent(1, null, ClipEnd.PlayedWhole)], cable.Rig.ClipEvents);
    }

    [Fact]
    public void A_timed_clip_with_no_judgement_by_its_latest_start_expires_on_the_fresh_clock()
    {
        var cable = new TimedCable();
        var deadline = cable.Rig.Clock.Now + TimeSpan.FromMilliseconds(15);
        cable.Play(deadline);
        cable.Buffer.GivesNoReading = true;

        cable.PumpAt(playingFrame: cable.Buffer.Written - 480);
        Assert.Empty(cable.Rig.ClipEvents);
        cable.PumpAt(playingFrame: cable.Buffer.Written - 480);

        Assert.True(cable.Rig.Clock.Now > deadline);
        Assert.All(cable.Buffer.Writes.Skip(2), write => Assert.DoesNotContain(write, value => value != 0));
        Assert.Equal([new ClipEvent(1, null, ClipEnd.Expired)], cable.Rig.ClipEvents);
    }

    [Fact]
    public void An_admitted_clip_that_starts_later_than_judged_plays_whole_and_reports_the_start_the_device_shows()
    {
        var cable = new TimedCable();
        var clock = cable.Rig.Clock;
        var judged = (clock.Now + TimeSpan.FromMilliseconds(10)).PlusFrames(480, Rate);
        cable.Play(judged);
        var first = cable.Buffer.Written;
        cable.PumpAt(playingFrame: first - 480);
        Assert.Equal([0.5f, 0.5f], cable.LastWrite()[..2]);

        // The device's clock shows the clip's 41st frame playing 5 ms later than the judgement allowed for.
        clock.Advance(TimeSpan.FromMilliseconds(20));
        cable.Buffer.PlayingFrame = first + 40;
        cable.Buffer.Stamp = judged.PlusFrames(40, Rate) + TimeSpan.FromMilliseconds(5);
        Assert.True(cable.Pump.Pump());

        var started = cable.Buffer.Stamp.PlusFrames(-40, Rate);
        Assert.True(started > judged);
        Assert.Equal([new ClipEvent(1, started, null), new ClipEvent(1, null, ClipEnd.PlayedWhole)], cable.Rig.ClipEvents);
    }

    /// <summary>
    /// The virtual microphone's mix behind the production pump on a scripted 960-frame buffer: pumped once at the stream's
    /// start and, when warm, once more 10 ms on from a reading that could judge, before any clip.
    /// </summary>
    private sealed class TimedCable
    {
        public TimedCable(bool warm = true)
        {
            Rig = new AudioRig(StandInAudioEdge.Mono48k, cableRenderAhead: TimeSpan.Zero);
            Buffer = new ScriptedRenderBuffer(960, Rate) { Stamp = Rig.Clock.Now };
            Pump = new RenderPump(new EdgeSampleFormat(Rate, 1, SampleEncoding.Float32), Buffer, Rig.Cable!.Stream!.Source!, Rig.Clock);
            Assert.True(Pump.Pump());
            if (warm)
            {
                PumpAt(playingFrame: 480);
            }
        }

        public AudioRig Rig { get; }

        public ScriptedRenderBuffer Buffer { get; }

        public RenderPump Pump { get; }

        public void Play(Instant latestStart) => Rig.Router.Play(new Clip(1, [0.5f, 0.5f], Rate, 1) { LatestStart = latestStart });

        /// <summary>Moves 10 ms on, where the device reads <paramref name="playingFrame"/> now, and pumps once.</summary>
        public void PumpAt(long playingFrame)
        {
            Rig.Clock.Advance(TimeSpan.FromMilliseconds(10));
            Buffer.PlayingFrame = playingFrame;
            Buffer.Stamp = Rig.Clock.Now;
            Assert.True(Pump.Pump());
        }

        public float[] LastWrite() => MemoryMarshal.Cast<byte, float>(Buffer.Writes[^1]).ToArray();
    }
}
