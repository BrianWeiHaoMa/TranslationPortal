using System.Runtime.InteropServices;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Windows' side of a WASAPI stream as a check scripts it (R8: the Windows edge of Audio): capture packets with their
/// device positions, stamps, and flags, and a render buffer with the readings of its clock. Each records what the edge's
/// code did with it.
/// </summary>
public static class ScriptedWasapi
{
    /// <summary>The HRESULT Windows fails a stream with once its endpoint has gone (S7).</summary>
    public static COMException DeviceInvalidated() => new("The endpoint went.", unchecked((int)0x88890004));
}

/// <summary>Capture packets handed out in order; a queued failure throws as Windows fails a stream whose endpoint went.</summary>
public sealed class ScriptedCapturePackets : ICapturePackets
{
    private readonly Queue<Func<CapturePacket?>> script = new();

    public int Reads { get; private set; }

    public void Packet(CapturePacket packet) => script.Enqueue(() => packet);

    /// <summary>Windows holds nothing more for now: the pump stops reading until it is pumped again.</summary>
    public void Empty() => script.Enqueue(() => null);

    public void Fail() => script.Enqueue(() => throw ScriptedWasapi.DeviceInvalidated());

    public CapturePacket? Next()
    {
        Reads++;
        return script.TryDequeue(out var next) ? next() : null;
    }

    /// <summary>A mono float packet whose sample i holds <paramref name="firstValue"/> + i, so every delivered frame can be traced.</summary>
    public static CapturePacket Counting(int frames, float firstValue, long devicePosition, Instant? stamp, bool discontinuity = false, bool silent = false)
    {
        var bytes = new byte[frames * sizeof(float)];
        for (var index = 0; index < frames; index++)
        {
            BitConverter.TryWriteBytes(bytes.AsSpan(index * sizeof(float)), firstValue + index);
        }

        return new CapturePacket(bytes, new CapturePacketTiming(frames, devicePosition, stamp, discontinuity), silent);
    }
}

/// <summary>A capture target recording every block with its instant, and every failure.</summary>
public sealed class RecordingCaptureTarget : ICaptureTarget
{
    public List<(float[] Frames, Instant First)> Blocks { get; } = [];

    public int Failures { get; private set; }

    public void Captured(ReadOnlySpan<float> frames, Instant firstFrame) => Blocks.Add((frames.ToArray(), firstFrame));

    public void Failed() => Failures++;
}

/// <summary>
/// A render buffer of <see cref="Capacity"/> frames that plays out as the check moves <see cref="PlayingFrame"/>; its clock
/// reads that frame, in units of <see cref="Frequency"/>, stamped <see cref="Stamp"/>.
/// </summary>
public sealed class ScriptedRenderBuffer(int capacity, int sampleRate) : IRenderBuffer
{
    public int Capacity { get; } = capacity;

    public ulong Frequency { get; set; } = (ulong)sampleRate;

    /// <summary>The frame the device is playing now, counting from the stream's start.</summary>
    public long PlayingFrame { get; set; }

    public Instant Stamp { get; set; }

    public bool GivesNoReading { get; set; }

    /// <summary>Runs once the free space has been counted, before it is returned.</summary>
    public Action? AfterFreeFrames { get; set; }

    public long Written { get; private set; }

    public List<byte[]> Writes { get; } = [];

    /// <summary>While set, every call throws as Windows does once the endpoint went.</summary>
    public bool Gone { get; set; }

    public int Calls { get; private set; }

    public int FreeFrames()
    {
        Call();
        var free = (int)(Capacity - Math.Max(0, Written - PlayingFrame));
        AfterFreeFrames?.Invoke();
        return free;
    }

    public void Write(byte[] bytes, int frames)
    {
        Call();
        Writes.Add(bytes[..(frames * (bytes.Length / frames))]);
        Written += frames;
    }

    public RenderClockReading? Read()
    {
        Call();
        return GivesNoReading ? null
            : new RenderClockReading((ulong)((UInt128)(ulong)PlayingFrame * Frequency / (ulong)sampleRate), Frequency, Stamp);
    }

    private void Call()
    {
        Calls++;
        if (Gone)
        {
            throw ScriptedWasapi.DeviceInvalidated();
        }
    }
}

/// <summary>A render source filling every frame with a running count, and recording what it was told played.</summary>
public sealed class RecordingRenderSource : IRenderSource
{
    private float next;

    public List<(long Frame, Instant At)> Played { get; } = [];

    public int Filled { get; private set; }

    public int Failures { get; private set; }

    public int CallsAfterFailure { get; private set; }

    public void Fill(Span<float> frames, RenderTiming timing)
    {
        Heard();
        for (var index = 0; index < frames.Length; index++)
        {
            frames[index] = next++;
        }

        Filled += frames.Length;
    }

    void IRenderSource.Played(long frame, Instant at)
    {
        Heard();
        Played.Add((frame, at));
    }

    public void Failed()
    {
        Heard();
        Failures++;
    }

    private void Heard()
    {
        if (Failures > 0)
        {
            CallsAfterFailure++;
        }
    }
}
