using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio.Edge;

/// <summary>
/// A WASAPI render stream's work: opted out of ducking other programs and of being ducked before it starts (S14), it
/// fills its whole buffer from the source before starting, keeps it full, and reports play from the stream's clock.
/// </summary>
internal sealed class WasapiRender(IRenderSource source, IClock clock) : IWasapiFlow, IRenderBuffer
{
    private AudioClient? client;
    private AudioRenderClient? render;
    private AudioClockClient? audioClock;
    private RenderPump? pump;
    private EdgeSampleFormat? format;
    private int bufferFrames;

    public void Open(AudioClient opened, EdgeSampleFormat sample)
    {
        client = opened;
        format = sample;
        render = opened.AudioRenderClient;
        audioClock = opened.AudioClockClient;
        bufferFrames = opened.BufferSize;
        WasapiDucking.OptOut(opened);
        pump = new RenderPump(sample, this, source, clock);
    }

    public void BeforeStart()
    {
        if (!pump!.Pump())
        {
            throw new AudioEdgeException("The endpoint went before its stream started.");
        }
    }

    public bool Pump() => pump!.Pump();

    public int FreeFrames() => bufferFrames - client!.CurrentPadding;

    public void Write(byte[] bytes, int frames)
    {
        var data = render!.GetBuffer(frames);
        Marshal.Copy(bytes, 0, data, frames * format!.BytesPerFrame);
        render.ReleaseBuffer(frames, AudioClientBufferFlags.None);
    }

    public RenderClockReading? Read() =>
        audioClock!.GetPosition(out var position, out var stamp)
            ? new RenderClockReading(position, audioClock.Frequency, WindowsStamp.ToInstant((long)stamp, clock))
            : null;
}
