using TranslationPortal.Audio;
using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

internal abstract record SpeechBoundary(Instant At);

internal sealed record SpeechStarted(Instant At) : SpeechBoundary(At);

internal sealed record SpeechEnded(Instant At, float[] Samples) : SpeechBoundary(At);

/// <summary>
/// Cuts contiguous, speech-classified microphone frames into utterances on the capture timeline.
/// Directions owns this state and calls it on its thread (R1).
/// </summary>
internal sealed class SpeechBoundaries
{
    private const int SampleRate = CapturedBlock.SampleRate;
    private readonly TimeSpan pause;
    private readonly TimeSpan maximum;
    private List<float> captured = [];
    private Instant? nextFrame;
    private Instant? pauseAt;
    private Instant? maximumAt;

    public SpeechBoundaries(TimeSpan pause, TimeSpan maximum)
    {
        var sample = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / SampleRate);
        ArgumentOutOfRangeException.ThrowIfLessThan(pause, sample);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximum, sample);
        this.pause = pause;
        this.maximum = maximum;
    }

    /// <summary>
    /// Reports boundaries synchronously in capture order. An end contains the samples from the start up to the end.
    /// The observer can discard the rest of this delivery by returning false or resetting the stream.
    /// A new delivery must wait for this call to return.
    /// A gap in the supplied frames resets the period and returns a safe cause.
    /// </summary>
    public string? Take(CapturedBlock frame, bool speech, Func<SpeechBoundary, bool> observe)
    {
        if (frame.Samples.Length == 0)
        {
            return null;
        }

        if (nextFrame is { } expected && frame.First != expected)
        {
            Reset();
            return "Microphone capture was interrupted.";
        }

        nextFrame = frame.End;
        if (maximumAt is null && (!speech || !Begin(frame.First, observe)))
        {
            return null;
        }

        pauseAt = speech ? null : pauseAt ?? frame.First + pause;
        TakeSamples(frame, observe);
        return null;
    }

    /// <summary>Discards the current period so the next frame can belong to a different route or microphone.</summary>
    public void Reset()
    {
        nextFrame = null;
        maximumAt = null;
        pauseAt = null;
        captured = [];
    }

    private void TakeSamples(CapturedBlock frame, Func<SpeechBoundary, bool> observe)
    {
        var offset = 0;
        while (maximumAt is { } maximumEnd)
        {
            // A pause that has already reached its limit has no speech to continue at a tied maximum.
            var end = pauseAt is { } quietEnd && quietEnd <= maximumEnd ? quietEnd : maximumEnd;
            var to = frame.First.FrameAtOrAfter(end, SampleRate, frame.Samples.Length);
            captured.AddRange(frame.Samples.AsSpan(offset, to - offset));
            if (end > frame.End)
            {
                return;
            }

            var samples = captured.ToArray();
            captured.Clear();
            maximumAt = null;
            if (!Report(new SpeechEnded(end, samples), observe))
            {
                return;
            }

            if (end == pauseAt)
            {
                pauseAt = null;
                return;
            }

            if (!Begin(end, observe))
            {
                return;
            }

            offset = to;
        }
    }

    private bool Begin(Instant at, Func<SpeechBoundary, bool> observe)
    {
        maximumAt = at + maximum;
        return Report(new SpeechStarted(at), observe);
    }

    private bool Report(SpeechBoundary boundary, Func<SpeechBoundary, bool> observe)
    {
        try
        {
            if (observe(boundary))
            {
                return nextFrame.HasValue;
            }
        }
        catch
        {
            Reset();
            throw;
        }

        Reset();
        return false;
    }
}
