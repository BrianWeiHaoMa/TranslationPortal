using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio.Edge;

/// <summary>
/// Windows' capture packets become the edge's blocks: frame n captured at the first frame's instant plus n frames,
/// exactly, whatever the packets' arrival and stamps do; a reported gap filled with silence; the device clock's drift
/// kept within a bound of Windows' stamps; a failed stream reported once (IAudioEdge.cs; G6, G8; S7).
/// </summary>
public sealed class CapturePumpTests
{
    private const int Rate = 48_000;
    private static readonly EdgeSampleFormat MonoFloat = new(Rate, 1, SampleEncoding.Float32);

    private readonly StandInClock clock = new();
    private readonly ScriptedCapturePackets packets = new();
    private readonly RecordingCaptureTarget target = new();

    [Fact]
    public void Blocks_are_exactly_contiguous_though_packet_sizes_arrival_and_stamps_jitter()
    {
        var pump = new CapturePump(MonoFloat, packets, target, clock);
        var origin = clock.Now + TimeSpan.FromSeconds(3);
        long position = 0;
        int[] sizes = [480, 441, 520, 480, 17, 960, 479, 481];
        int[] jitterMicroseconds = [0, 300, -250, 120, -300, 280, -90, 200];
        for (var round = 0; round < 50; round++)
        {
            for (var index = 0; index < sizes.Length; index++)
            {
                var stamp = origin.PlusFrames(position, Rate) + TimeSpan.FromTicks(jitterMicroseconds[index] * 10);
                packets.Packet(ScriptedCapturePackets.Counting(sizes[index], position, position, stamp));
                position += sizes[index];
            }

            // Packets arrive in bursts, with the clock moving irregularly between them.
            Assert.True(pump.Pump());
            clock.Advance(TimeSpan.FromMilliseconds(round % 3 == 0 ? 3 : 61));
        }

        var first = target.Blocks[0].First;
        Assert.Equal(origin, first);
        long delivered = 0;
        foreach (var (frames, at) in target.Blocks)
        {
            Assert.Equal(first.PlusFrames(delivered, Rate), at);
            Assert.Equal(delivered, (long)frames[0]);
            delivered += frames.Length;
        }

        Assert.Equal(position, delivered);
        Assert.Equal(0, target.Failures);
    }

    [Fact]
    public void A_gap_Windows_reports_is_delivered_as_that_many_frames_of_silence_and_the_instants_stay_contiguous()
    {
        var pump = new CapturePump(MonoFloat, packets, target, clock);
        var origin = clock.Now;
        packets.Packet(ScriptedCapturePackets.Counting(480, 1, 0, origin));
        packets.Packet(ScriptedCapturePackets.Counting(480, 481, 480, origin.PlusFrames(480, Rate)));

        // 960 frames the device captured never reached the buffer.
        packets.Packet(ScriptedCapturePackets.Counting(480, 2_000, 1_920, origin.PlusFrames(1_920, Rate), discontinuity: true));
        packets.Packet(ScriptedCapturePackets.Counting(480, 3_000, 2_400, origin.PlusFrames(2_400, Rate)));
        pump.Pump();

        Assert.Equal(5, target.Blocks.Count);
        var gap = target.Blocks[2];
        Assert.Equal(origin.PlusFrames(960, Rate), gap.First);
        Assert.Equal(960, gap.Frames.Length);
        Assert.All(gap.Frames, sample => Assert.Equal(0f, sample));
        Assert.Equal(origin.PlusFrames(1_920, Rate), target.Blocks[3].First);
        Assert.Equal(2_000f, target.Blocks[3].Frames[0]);
        Assert.Equal(origin.PlusFrames(2_400, Rate), target.Blocks[4].First);
        Assert.Equal(3_000f, target.Blocks[4].Frames[0]);
    }

    [Fact]
    public void A_reported_gap_of_one_frame_is_filled_though_the_stamps_jitter_hides_it()
    {
        var pump = new CapturePump(MonoFloat, packets, target, clock);
        var origin = clock.Now;
        packets.Packet(ScriptedCapturePackets.Counting(480, 1, 0, origin));
        packets.Packet(ScriptedCapturePackets.Counting(480, 482, 481, origin + TimeSpan.FromTicks(100_008), discontinuity: true));
        pump.Pump();

        Assert.Equal(3, target.Blocks.Count);
        Assert.Equal([0f], target.Blocks[1].Frames);
        Assert.Equal(origin.PlusFrames(481, Rate), target.Blocks[2].First);
    }

    [Fact]
    public void A_gap_of_many_seconds_is_filled_whole_a_second_at_a_time_and_the_next_packet_lands_on_its_stamp()
    {
        var pump = new CapturePump(MonoFloat, packets, target, clock);
        var origin = clock.Now;
        packets.Packet(ScriptedCapturePackets.Counting(480, 1, 0, origin));

        // Twelve seconds lost after the first packet.
        var resumed = 480 + (12 * Rate);
        packets.Packet(ScriptedCapturePackets.Counting(480, 7, resumed, origin.PlusFrames(resumed, Rate), discontinuity: true));
        pump.Pump();

        var silence = target.Blocks.Skip(1).SkipLast(1).ToList();
        Assert.Equal(12, silence.Count);
        Assert.All(silence, block => Assert.True(block.Frames.Length == Rate && block.Frames.All(sample => sample == 0)));
        long delivered = 0;
        foreach (var (frames, at) in target.Blocks)
        {
            Assert.Equal(origin.PlusFrames(delivered, Rate), at);
            delivered += frames.Length;
        }

        Assert.Equal(origin.PlusFrames(resumed, Rate), target.Blocks[^1].First);
        Assert.Equal(7f, target.Blocks[^1].Frames[0]);
    }

    [Fact]
    public void A_packet_Windows_marks_silent_is_delivered_as_silence_whatever_its_buffer_holds()
    {
        var pump = new CapturePump(MonoFloat, packets, target, clock);
        packets.Packet(ScriptedCapturePackets.Counting(480, 1, 0, clock.Now));
        packets.Packet(ScriptedCapturePackets.Counting(480, 481, 480, clock.Now.PlusFrames(480, Rate), silent: true));
        pump.Pump();

        Assert.Equal(480, target.Blocks[1].Frames.Length);
        Assert.All(target.Blocks[1].Frames, sample => Assert.Equal(0f, sample));
        Assert.Equal(clock.Now.PlusFrames(480, Rate), target.Blocks[1].First);
    }

    [Theory]
    [InlineData(1.001, 480, 10)]
    [InlineData(0.999, 480, 10)]
    [InlineData(1.01, 441, 1)]
    [InlineData(0.99, 441, 1)]
    public void A_device_clock_off_by_up_to_one_percent_stays_within_the_bound_of_Windows_stamps(double speed, int packetFrames, int minutes)
    {
        // The device delivers packetFrames frames a packet, but at speed × 48 kHz of the product's clock.
        var pump = new CapturePump(MonoFloat, packets, target, clock);
        var origin = clock.Now;
        var stamps = new List<Instant>();
        var count = (int)(TimeSpan.FromMinutes(minutes).TotalSeconds * Rate * speed / packetFrames);
        for (var index = 0; index < count; index++)
        {
            var position = (long)index * packetFrames;
            var stamp = origin + TimeSpan.FromTicks((long)(position * TimeSpan.TicksPerSecond / (Rate * speed)));
            stamps.Add(stamp);
            packets.Packet(ScriptedCapturePackets.Counting(packetFrames, index % 1_000 * 1_000, position, stamp));
            if (index % 1_000 == 999)
            {
                pump.Pump();
            }
        }

        pump.Pump();

        Assert.Equal(count, target.Blocks.Count);
        var bound = CaptureTimeline.DriftBound + TimeSpan.FromMilliseconds(0.25);
        long delivered = 0;
        var worst = TimeSpan.Zero;
        for (var index = 0; index < count; index++)
        {
            var (frames, at) = target.Blocks[index];
            Assert.Equal(origin.PlusFrames(delivered, Rate), at);
            delivered += frames.Length;
            var off = (at - stamps[index]).Duration();
            worst = off > worst ? off : worst;

            // Only the packet's own frames, its first repeated or its first few dropped, never anything else.
            var first = index % 1_000 * 1_000;
            Assert.Equal(first + packetFrames - 1, frames[^1]);
            var repeats = frames.TakeWhile(sample => sample == first).Count();
            Assert.True(frames[0] == first ? frames.Length == packetFrames - 1 + repeats : frames[0] - first == packetFrames - frames.Length);
        }

        Assert.True(worst <= bound, $"Strayed {worst.TotalMilliseconds} ms from Windows' stamps.");
    }

    [Fact]
    public void A_stream_whose_endpoint_goes_reports_failed_once_and_nothing_after()
    {
        var pump = new CapturePump(MonoFloat, packets, target, clock);
        packets.Packet(ScriptedCapturePackets.Counting(480, 0, 0, clock.Now));
        packets.Fail();
        packets.Packet(ScriptedCapturePackets.Counting(480, 480, 480, clock.Now.PlusFrames(480, Rate)));

        Assert.False(pump.Pump());
        Assert.False(pump.Pump());
        Assert.False(pump.Pump());

        Assert.Single(target.Blocks);
        Assert.Equal(1, target.Failures);
        Assert.Equal(2, packets.Reads);
    }

    [Fact]
    public void A_first_packet_without_a_stamp_is_placed_just_before_it_was_read()
    {
        var pump = new CapturePump(MonoFloat, packets, target, clock);
        packets.Packet(ScriptedCapturePackets.Counting(480, 0, 0, stamp: null));
        packets.Packet(ScriptedCapturePackets.Counting(480, 480, 480, stamp: null));
        pump.Pump();

        Assert.Equal(clock.Now - TimeSpan.FromMilliseconds(10), target.Blocks[0].First);
        Assert.Equal(clock.Now, target.Blocks[1].First);
    }

    [Fact]
    public void Windows_stamps_are_placed_on_the_clock_handed_in_not_on_the_performance_counter()
    {
        // The stand-in clock is nowhere near the performance counter's reading.
        var before = Counter();
        var stamp = before - TimeSpan.FromMilliseconds(5);

        var instant = WindowsStamp.ToInstant(stamp.Ticks, clock);
        var after = Counter();

        Assert.True(instant >= clock.Now - (after - stamp) && instant <= clock.Now - (before - stamp), $"{instant} is off the clock.");
    }

    [Fact]
    public void On_the_products_own_clock_a_stamp_is_its_instant_exactly()
    {
        var stamp = Counter() - TimeSpan.FromMilliseconds(5);

        Assert.Equal(stamp, WindowsStamp.ToInstant(stamp.Ticks, new SystemClock()));
    }

    private static Instant Counter() => SystemClock.FromPerformanceCounter(System.Diagnostics.Stopwatch.GetTimestamp());
}
