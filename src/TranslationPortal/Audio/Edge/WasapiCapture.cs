using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio.Edge;

/// <summary>A WASAPI capture stream's work: each packet Windows holds is copied out, released, and pumped to the target.</summary>
internal sealed class WasapiCapture(ICaptureTarget target, IClock clock) : IWasapiFlow, ICapturePackets
{
    private AudioCaptureClient? capture;
    private CapturePump? pump;
    private EdgeSampleFormat? format;

    public void Open(AudioClient client, EdgeSampleFormat sample)
    {
        format = sample;
        capture = client.AudioCaptureClient;
        pump = new CapturePump(sample, this, target, clock);
    }

    public void BeforeStart()
    {
    }

    public bool Pump() => pump!.Pump();

    public CapturePacket? Next()
    {
        if (capture!.GetNextPacketSize() == 0)
        {
            return null;
        }

        var data = capture.GetBuffer(out var frames, out var flags, out var devicePosition, out var stamp);
        byte[] bytes;
        try
        {
            bytes = new byte[frames * format!.BytesPerFrame];
            if (!flags.HasFlag(AudioClientBufferFlags.Silent))
            {
                Marshal.Copy(data, bytes, 0, bytes.Length);
            }
        }
        finally
        {
            capture.ReleaseBuffer(frames);
        }

        var timing = new CapturePacketTiming(
            frames,
            devicePosition,
            flags.HasFlag(AudioClientBufferFlags.TimestampError) ? null : WindowsStamp.ToInstant(stamp, clock),
            flags.HasFlag(AudioClientBufferFlags.DataDiscontinuity));
        return new CapturePacket(bytes, timing, flags.HasFlag(AudioClientBufferFlags.Silent));
    }
}
