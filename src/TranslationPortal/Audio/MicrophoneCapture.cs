using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

/// <summary>
/// Turns one microphone stream's frames into the caller's blocks: mixed to mono, resampled to 16 kHz, cut into blocks
/// of at most <see cref="MaxBlockSamples"/>, each stamped with the capture instant of its first sample. Instants count
/// samples from the stream's first frame, so blocks are contiguous for the life of the stream. Not thread-safe.
/// </summary>
internal sealed class MicrophoneCapture(AudioFormat format, Instant firstFrame)
{
    /// <summary>20 ms: short enough that a key's instant falls within one block of where it was pressed.</summary>
    public const int MaxBlockSamples = CapturedBlock.SampleRate / 50;

    private readonly Resampler resampler = new(format.SampleRate, CapturedBlock.SampleRate, 1);
    private readonly List<float> pending = [];
    private long emitted;

    /// <summary>Takes the stream's next frames and returns the blocks they complete.</summary>
    public List<CapturedBlock> Take(ReadOnlySpan<float> frames)
    {
        var mono = ChannelMix.ToMono(frames, format.Channels);
        resampler.Process(mono, pending);
        var blocks = new List<CapturedBlock>();
        var offset = 0;
        while (offset < pending.Count)
        {
            var length = Math.Min(MaxBlockSamples, pending.Count - offset);
            blocks.Add(new CapturedBlock(pending.GetRange(offset, length).ToArray(), firstFrame.PlusFrames(emitted, CapturedBlock.SampleRate)));
            emitted += length;
            offset += length;
        }

        pending.Clear();
        return blocks;
    }
}
