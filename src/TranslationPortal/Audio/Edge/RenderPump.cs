using System.Runtime.InteropServices;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio.Edge;

/// <summary>A render stream's clock reading: the device position of the frame now playing, in units of the clock's frequency, and Windows' stamp of it.</summary>
public readonly record struct RenderClockReading(ulong Position, ulong Frequency, Instant Stamp);

/// <summary>Windows' side of a render stream. Each call throws <see cref="COMException"/> once the stream failed (S7).</summary>
public interface IRenderBuffer
{
    /// <summary>How many frames Windows' buffer can take now.</summary>
    int FreeFrames();

    /// <summary>Hands Windows <paramref name="frames"/> frames, stored as <paramref name="bytes"/>.</summary>
    void Write(byte[] bytes, int frames);

    /// <summary>The stream's clock now, or null when Windows gives no reading.</summary>
    RenderClockReading? Read();
}

/// <summary>
/// Keeps a render stream's buffer full from its source and reports what has begun to play from the stream's clock,
/// never from what was handed. When Windows fails the stream, the source hears <see cref="IRenderSource.Failed"/> once
/// and nothing after.
/// </summary>
public sealed class RenderPump(EdgeSampleFormat format, IRenderBuffer buffer, IRenderSource source, IClock clock)
{
    private readonly PlayedPosition played = new(format.SampleRate);
    private long filled;

    public bool HasFailed { get; private set; }

    /// <summary>
    /// Reports what has begun to play, then fills what Windows' buffer can take; false once the stream has failed. The
    /// clock is read before the fill, so what it says is measured against the frames handed over before it.
    /// </summary>
    public bool Pump()
    {
        if (HasFailed || !Attempt(buffer.Read, out var reading))
        {
            return false;
        }

        if (reading is { } position && played.Take(position.Position, position.Frequency, position.Stamp, filled) is { } report)
        {
            source.Played(report.Frame, report.At);
        }

        if (Attempt(buffer.FreeFrames) is not { } free)
        {
            return false;
        }

        if (free > 0)
        {
            var samples = new float[free * format.Channels];
            // WASAPI reports what played, and ReleaseBuffer cannot reserve a presentation slot.
            source.Fill(samples, new RenderTiming(clock.Now, FirstFrameAt: null));
            var bytes = new byte[free * format.BytesPerFrame];
            SampleCodec.Encode(format, samples, bytes);
            if (!Attempt(() => buffer.Write(bytes, free)))
            {
                return false;
            }

            filled += free;
        }

        return true;
    }

    private int? Attempt(Func<int> call) => Attempt(call, out var value) ? value : null;

    private bool Attempt(Action call) => Attempt(() => { call(); return 0; }, out _);

    private bool Attempt<T>(Func<T> call, out T? value)
    {
        try
        {
            value = call();
            return true;
        }
        catch (COMException)
        {
            value = default;
            HasFailed = true;
            source.Failed();
            return false;
        }
    }
}
