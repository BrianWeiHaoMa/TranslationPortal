using System.Runtime.InteropServices;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio.Edge;

/// <summary>One packet read from Windows' capture buffer: its samples as stored, its timing, and whether Windows marked it silent.</summary>
public sealed record CapturePacket(byte[] Bytes, CapturePacketTiming Timing, bool Silent);

/// <summary>Windows' side of a capture stream: the packets it holds. Throws <see cref="COMException"/> once the stream failed (S7).</summary>
public interface ICapturePackets
{
    /// <summary>The next packet Windows holds, released back to it, or null when none is ready.</summary>
    CapturePacket? Next();
}

/// <summary>
/// Moves a capture stream's packets to its target: decoded to floats, laid on the <see cref="CaptureTimeline"/>, and
/// delivered once each packet is whole. When Windows fails the stream, the target hears <see cref="ICaptureTarget.Failed"/>
/// once and nothing after.
/// </summary>
public sealed class CapturePump(EdgeSampleFormat format, ICapturePackets packets, ICaptureTarget target, IClock clock)
{
    private readonly CaptureTimeline timeline = new(format.SampleRate);

    public bool HasFailed { get; private set; }

    /// <summary>Delivers every packet Windows holds now; false once the stream has failed.</summary>
    public bool Pump()
    {
        while (!HasFailed)
        {
            CapturePacket? packet;
            try
            {
                packet = packets.Next();
            }
            catch (COMException)
            {
                HasFailed = true;
                target.Failed();
                return false;
            }

            if (packet is null)
            {
                return true;
            }

            Deliver(packet);
        }

        return false;
    }

    private void Deliver(CapturePacket packet)
    {
        var frames = packet.Timing.Frames;
        var plan = timeline.Take(packet.Timing, clock.Now);
        var channels = format.Channels;

        // A gap, however long, is delivered as silence a second at a time, each block after its last frame was due.
        for (long done = 0; done < plan.Silence;)
        {
            var chunk = (int)Math.Min(plan.Silence - done, format.SampleRate);
            target.Captured(new float[chunk * channels], timeline.InstantOf(plan.Index + done));
            done += chunk;
        }

        var samples = new float[(plan.Repeat + frames - plan.Drop) * channels];
        var decoded = samples.AsSpan(plan.Repeat * channels);
        if (!packet.Silent)
        {
            var bytes = packet.Bytes.AsSpan(plan.Drop * format.BytesPerFrame, (frames - plan.Drop) * format.BytesPerFrame);
            SampleCodec.Decode(format, bytes, decoded);
            if (plan.Repeat > 0)
            {
                // The packet's first frame, before any drop: a slow device clock never also drops.
                var firstFrame = decoded[..channels];
                for (var copy = 0; copy < plan.Repeat; copy++)
                {
                    firstFrame.CopyTo(samples.AsSpan(copy * channels, channels));
                }
            }
        }

        if (samples.Length > 0)
        {
            target.Captured(samples, timeline.InstantOf(plan.Index + plan.Silence));
        }
    }
}
