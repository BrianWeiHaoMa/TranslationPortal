using TranslationPortal.Audio;
using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

/// <summary>Classifies one microphone stream and cuts it into utterances on the Directions thread.</summary>
internal sealed class SpeechDetector(TimeSpan pause, TimeSpan maximum) : IDisposable
{
    private readonly SpeechBoundaries boundaries = new(pause, maximum);
    private readonly float[] frame = new float[SileroVad.FrameLength];
    private SileroVad? vad;
    private int buffered;
    private Instant frameFirst;
    private Instant? nextBlock;
    private bool taking;
    private bool disposed;

    /// <summary>
    /// Reports boundaries synchronously, retaining a partial frame for the next delivery. Returning false or calling
    /// Reset from the observer drops the rest of the delivery. The caller identifies the stream and trims audio before
    /// its capture period. A discontinuity discards the affected delivery and returns a cause. A new delivery must wait
    /// until this call returns.
    /// </summary>
    public string? Take(CapturedBlock block, Func<SpeechBoundary, bool> observe)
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
            return TakeBlock(block, observe);
        }
        finally
        {
            taking = false;
        }
    }

    private string? TakeBlock(CapturedBlock block, Func<SpeechBoundary, bool> observe)
    {
        if (nextBlock is { } expected && block.First != expected)
        {
            Reset();
            return "Microphone capture was interrupted.";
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

            if (buffered == frame.Length && TakeFrame(Report) is { } failure)
            {
                return failure;
            }
        }

        return null;

        bool Report(SpeechBoundary boundary)
        {
            if (observe(boundary))
            {
                return true;
            }

            Reset();
            return false;
        }
    }

    /// <summary>Starts a fresh capture period with the same limits and any successfully opened session.</summary>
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

    private string? TakeFrame(Func<SpeechBoundary, bool> observe)
    {
        buffered = 0;
        bool speech;
        try
        {
            vad ??= new SileroVad();
            speech = vad.Classify(frame);
        }
        catch (Exception error) when (SileroVad.IsFailure(error))
        {
            Reset();
            vad?.Dispose();
            vad = null;
            return "The speech detector could not process microphone audio.";
        }

        try
        {
            return boundaries.Take(new CapturedBlock(frame, frameFirst), speech, observe);
        }
        catch
        {
            Reset();
            throw;
        }
    }
}
