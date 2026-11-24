using TranslationPortal.Clock;

namespace TranslationPortal.Audio.Edge;

/// <summary>
/// One capture packet as Windows gives it: its frames, the device position of its first frame, and, unless Windows
/// marked a timestamp error, the instant on the product's clock that Windows stamped its first frame with.
/// </summary>
public readonly record struct CapturePacketTiming(int Frames, long DevicePosition, Instant? Stamp, bool Discontinuity);

/// <summary>
/// How to deliver one packet so the stream stays contiguous: <see cref="Silence"/> frames of silence first (a gap
/// Windows reported), then <see cref="Repeat"/> copies of the packet's first frame (the device clock running slow),
/// then the packet without its first <see cref="Drop"/> frames (the device clock running fast). The first frame
/// delivered is frame <see cref="Index"/> of the stream, captured at <see cref="FirstFrame"/>.
/// </summary>
public readonly record struct CapturePlan(long Silence, int Repeat, int Drop, long Index, Instant FirstFrame)
{
    public long Delivered(int packetFrames) => Silence + Repeat + packetFrames - Drop;
}

/// <summary>
/// Turns Windows' capture packets into the edge's promise: frame n of the stream was captured at the first frame's
/// instant plus n frames, exactly. The instants come from counting frames, never from when a packet arrived or from
/// each packet's stamp as it jitters; a gap Windows reports is filled with as much silence as its stamp, or else its
/// device position, says was lost; and the device clock's drift from the product's clock is corrected a few frames a
/// packet, up to 2% of each packet, so for drift up to 1% every delivered packet's instant stays within
/// <see cref="DriftBound"/> plus one packet's drift of Windows' own stamp.
/// </summary>
public sealed class CaptureTimeline(int sampleRate)
{
    /// <summary>How far the counted instants may stray from Windows' stamps before a frame is added or dropped.</summary>
    public static readonly TimeSpan DriftBound = TimeSpan.FromMilliseconds(1);

    private Instant? first;
    private long delivered;
    private long expectedPosition;

    /// <summary>The instant of the next frame to be delivered, once the first packet has been taken.</summary>
    public Instant? Next => first?.PlusFrames(delivered, sampleRate);

    /// <summary>The instant frame <paramref name="index"/> of the stream was captured at: the first frame's plus that many frames.</summary>
    public Instant InstantOf(long index) => first!.Value.PlusFrames(index, sampleRate);

    /// <summary>
    /// Plans one packet. <paramref name="arrived"/> is when it was read, used only for a first packet Windows gave no
    /// stamp: its last frame is then taken as captured just before.
    /// </summary>
    public CapturePlan Take(CapturePacketTiming packet, Instant arrived)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(packet.Frames);
        if (first is null)
        {
            first = packet.Stamp ?? arrived.PlusFrames(-packet.Frames, sampleRate);
            expectedPosition = packet.DevicePosition + packet.Frames;
            delivered = packet.Frames;
            return new CapturePlan(0, 0, 0, 0, first.Value);
        }

        var start = Next!.Value;
        long silence = 0;
        if (packet.Discontinuity)
        {
            // The stamp says where the packet belongs on the product's clock; the device position counts a gap the
            // stamp is too coarse to show, and stands in when there is no stamp.
            var byStamp = packet.Stamp is { } stamped
                ? (long)Math.Round((double)(stamped - start).Ticks * sampleRate / TimeSpan.TicksPerSecond)
                : 0;
            silence = Math.Max(0, byStamp > 0 ? byStamp : packet.DevicePosition - expectedPosition);
        }

        expectedPosition = packet.DevicePosition + packet.Frames;
        var repeat = 0;
        var drop = 0;
        if (packet.Stamp is { } stamp)
        {
            // Positive: the counted instant of the packet's first frame is later than Windows says it was captured.
            var ahead = start.PlusFrames(silence, sampleRate) - stamp;
            var most = Math.Max(1, packet.Frames / 50);
            var excess = (int)Math.Min(most, (Math.Abs(ahead.Ticks) - DriftBound.Ticks) * sampleRate / TimeSpan.TicksPerSecond);
            if (excess > 0 && ahead > TimeSpan.Zero)
            {
                drop = Math.Min(excess, packet.Frames);
            }
            else if (excess > 0)
            {
                repeat = packet.Frames > 0 ? excess : 0;
            }
        }

        var plan = new CapturePlan(silence, repeat, drop, delivered, start);
        delivered += plan.Delivered(packet.Frames);
        return plan;
    }
}
