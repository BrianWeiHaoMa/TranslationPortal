using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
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
    [InlineData(false)]
    [InlineData(true)]
    public void A_timed_cable_clip_waits_without_a_guaranteed_slot_and_expires_on_the_fresh_clock(bool missingPosition)
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k, cableRenderAhead: TimeSpan.Zero);
        var buffer = new ScriptedRenderBuffer(960, Rate) { Stamp = rig.Clock.Now };
        var pump = new RenderPump(
            new EdgeSampleFormat(Rate, 1, SampleEncoding.Float32), buffer, rig.Cable!.Stream!.Source!, rig.Clock);
        Assert.True(pump.Pump());
        var deadline = rig.Clock.Now + TimeSpan.FromMilliseconds(35);
        rig.Router.Play(new Clip(1, [0.5f, 0.5f], Rate, 1) { LatestStart = deadline });

        rig.Clock.Advance(TimeSpan.FromMilliseconds(10));
        buffer.PlayingFrame = 480;
        buffer.Stamp = rig.Clock.Now;
        buffer.GivesNoReading = missingPosition;
        Assert.True(pump.Pump());
        Assert.Equal(1_440, buffer.Written);
        Assert.DoesNotContain(buffer.Writes[^1], sample => sample != 0);
        Assert.Empty(rig.ClipEvents);

        rig.Clock.Advance(TimeSpan.FromMilliseconds(10));
        buffer.PlayingFrame = 960;
        buffer.Stamp = rig.Clock.Now;
        buffer.BeforeFreeFrames = () =>
        {
            // The preceding position could imply an on-time first frame. The device drains before the next packet.
            rig.Clock.Advance(TimeSpan.FromMilliseconds(25));
            buffer.PlayingFrame = 2_160;
            buffer.Stamp = rig.Clock.Now;
        };

        Assert.True(pump.Pump());
        Assert.Equal(2_400, buffer.Written);
        Assert.DoesNotContain(buffer.Writes[^1], sample => sample != 0);
        Assert.Equal([new ClipEvent(1, null, ClipEnd.Expired)], rig.ClipEvents);
    }
}
