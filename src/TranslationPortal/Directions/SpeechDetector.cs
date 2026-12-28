using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>Classifies one captured audio stream and cuts it into utterances on the Directions thread.</summary>
/// <remarks>Without <paramref name="thresholdsAt"/>, every frame is judged at <see cref="OpenMicSensitivity.Normal"/>.</remarks>
internal sealed class SpeechDetector(
    Func<Instant, SpeechTiming> timingAt, string sourceName = "microphone", Func<Instant, SpeechThresholds>? thresholdsAt = null) : IDisposable
{
    private readonly SpeechBoundaries boundaries = new(timingAt, sourceName);
    private readonly float[] frame = new float[SileroVad.FrameLength];
    private SileroVad? vad;
    private int buffered;
    private Instant frameFirst;
    private Instant? nextBlock;
    private bool taking;
    private bool disposed;

    public SpeechDetector(TimeSpan pause, TimeSpan maximum) : this(SpeechBoundaries.FixedTiming(pause, maximum))
    {
    }

    /// <summary>The oldest instant that can still produce a start. Its choices must remain available.</summary>
    public Instant? UnreportedStart => boundaries.UnreportedStart ?? (buffered > 0 ? frameFirst : nextBlock);

    /// <summary>Where the current period stands, through the last frame classified; read-only.</summary>
    public SpeechProgress Progress => boundaries.Progress;

    /// <summary>
    /// Reports boundaries synchronously, retaining a partial frame for the next delivery. Returning false or calling
    /// Reset from the observer drops the rest of the delivery. The caller identifies the stream and trims audio before
    /// its capture period. A discontinuity discards the affected delivery and returns a cause. A new delivery must wait
    /// until this call returns.
    /// </summary>
    public string? Take(CapturedBlock block, Func<SpeechBoundary, bool> observe, Action? afterFrame = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (taking)
        {
            throw new InvalidOperationException("A speech delivery is already being processed.");
        }

        if (block.Samples.Length == 0)
        {
            return null;
        }

        taking = true;
        try
        {
            return TakeBlock(block, observe, afterFrame);
        }
        finally
        {
            taking = false;
        }
    }

    private string? TakeBlock(CapturedBlock block, Func<SpeechBoundary, bool> observe, Action? afterFrame)
    {
        if (nextBlock is { } expected && block.First != expected)
        {
            Reset();
            return $"{char.ToUpperInvariant(sourceName[0])}{sourceName[1..]} capture was interrupted.";
        }

        nextBlock = block.End;
        var remaining = block.Samples.AsSpan();
        var first = block.First;
        while (!remaining.IsEmpty && nextBlock.HasValue)
        {
            if (buffered == 0)
            {
                frameFirst = first;
            }

            var count = Math.Min(frame.Length - buffered, remaining.Length);
            remaining[..count].CopyTo(frame.AsSpan(buffered));
            buffered += count;
            remaining = remaining[count..];
            first = first.PlusFrames(count, CapturedBlock.SampleRate);

            if (buffered == frame.Length && TakeFrame(frame.Length, observe, afterFrame) is { } failure)
            {
                return failure;
            }
        }

        return null;
    }

    /// <summary>
    /// Classifies the last partial frame before a style cut. Padding completes the model input,
    /// but only the real samples and their captured instants reach the boundary calculation.
    /// </summary>
    public string? Flush(Func<SpeechBoundary, bool> observe)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (taking)
        {
            throw new InvalidOperationException("A speech delivery is already being processed.");
        }

        if (buffered == 0)
        {
            return null;
        }

        taking = true;
        try
        {
            frame.AsSpan(buffered).Clear();
            return TakeFrame(buffered, observe);
        }
        finally
        {
            taking = false;
        }
    }

    /// <summary>Starts a fresh capture period, keeping any successfully opened model session.</summary>
    public void Reset()
    {
        nextBlock = null;
        buffered = 0;
        Array.Clear(frame);
        boundaries.Reset();
        vad?.Reset();
    }

    public void Dispose()
    {
        Reset();
        vad?.Dispose();
        vad = null;
        disposed = true;
    }

    private string? TakeFrame(int length, Func<SpeechBoundary, bool> observe, Action? afterFrame = null)
    {
        buffered = 0;
        bool speech;
        try
        {
            vad ??= new SileroVad();
            var thresholds = thresholdsAt?.Invoke(frameFirst) ?? OpenMicSensitivity.Normal.Thresholds();
            speech = vad.Classify(frame, thresholds.Onset, thresholds.Sustain);
        }
        catch (Exception error) when (SileroVad.IsFailure(error))
        {
            Reset();
            vad?.Dispose();
            vad = null;
            return $"The speech detector could not process {sourceName} audio.";
        }

        try
        {
            var samples = length == frame.Length ? frame : frame[..length];
            var failure = boundaries.Take(new CapturedBlock(samples, frameFirst), speech, boundary =>
            {
                if (observe(boundary))
                {
                    return true;
                }

                Reset();
                return false;
            });
            if (failure is null && nextBlock.HasValue)
            {
                afterFrame?.Invoke();
            }

            return failure;
        }
        catch
        {
            Reset();
            throw;
        }
    }
}
