using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

/// <summary>One packet's raw peak (0 through 1), in the running microphone stream and at its capture time.</summary>
public readonly record struct MicrophoneReading(long StreamNumber, Instant First, float Peak);

public sealed partial class AudioRouter
{
    private long lastMicrophoneStream;
    private Instant? microphoneLevelFrom = new Instant(long.MinValue);

    /// <summary>Measures samples captured from this instant, or pauses measuring while neither meter is in use.</summary>
    internal void SetMicrophoneLevelFrom(Instant? first)
    {
        lock (stateGate)
        {
            microphoneLevelFrom = first;
        }
    }

    private void ReportMicrophoneLevel(CaptureLink link, AudioFormat format, ReadOnlySpan<float> frames, Instant first)
    {
        if (microphoneLevelFrom is not { } from || frames.IsEmpty)
        {
            return;
        }

        var count = frames.Length / format.Channels;
        var start = first.FrameAtOrAfter(from, format.SampleRate, count);
        if (start == count)
        {
            return;
        }

        // Measure the loudest input channel before converting it to mono or applying the call's gain.
        var peak = 0f;
        foreach (var sample in frames[(start * format.Channels)..])
        {
            var magnitude = Math.Abs(sample);
            if (magnitude > peak)
            {
                peak = magnitude;
            }
        }

        var reading = new MicrophoneReading(link.StreamNumber, first.PlusFrames(start, format.SampleRate), Math.Min(peak, 1f));
        outbox.Post(listener => listener.MicrophoneLevelMeasured(reading));
    }
}
