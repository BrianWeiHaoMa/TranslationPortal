using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

/// <summary>
/// Mixes one or more active call-app root process-loopback streams onto a single contiguous 16 kHz mono timeline
/// anchored on <see cref="IClock"/> (Composition Audio, G14, R7). Single-root audio emits immediately; multi-root audio
/// aligns roots by capture instant with a bounded holdback so a silent or delayed root never stalls the stream.
/// Not thread-safe: <see cref="AudioRouter"/> guards it under stateGate.
/// </summary>
internal sealed class CallAppMix(long streamNumber, Instant anchor)
{
    private const int SampleRate = CapturedBlock.SampleRate;
    private const int MaxSilenceBlock = SampleRate;
    private const int AlignmentHoldbackFrames = SampleRate / 20; // 50 ms when multiple roots are active

    private readonly Dictionary<ProcessIdentity, RootState> roots = new();
    private readonly List<float> mixBuffer = [];
    private long emittedFrames;
    private long latestDelivered;

    public void Attach(ProcessIdentity root)
    {
        if (!roots.ContainsKey(root))
        {
            roots[root] = new RootState(emittedFrames);
        }
    }

    public List<CapturedBlock> Detach(ProcessIdentity root)
    {
        roots.Remove(root);
        return DrainReady();
    }

    /// <summary>
    /// Flushes frames held back waiting for a quiet sibling root once the shared clock has moved past the holdback
    /// window, so a final packet from one root is never retained indefinitely when another root sends nothing.
    /// </summary>
    public List<CapturedBlock> FlushThrough(Instant now)
    {
        if (roots.Count <= 1 || mixBuffer.Count == 0)
        {
            return [];
        }

        var dueFrame = FrameIndex(now) - AlignmentHoldbackFrames;
        var target = Math.Min(emittedFrames + mixBuffer.Count, dueFrame);
        return target > emittedFrames ? EmitUpTo(target) : [];
    }

    public List<CapturedBlock> Take(ProcessIdentity root, AudioFormat format, ReadOnlySpan<float> frames, Instant firstFrame)
    {
        if (!roots.TryGetValue(root, out var state))
        {
            return [];
        }

        if (state.Resampler is null)
        {
            state.Resampler = new Resampler(format.SampleRate, SampleRate, 1);
            state.FirstInstant = firstFrame;
        }

        var converted = new List<float>();
        state.Resampler.Process(ChannelMix.ToMono(frames, format.Channels), converted);
        if (converted.Count == 0)
        {
            return [];
        }

        var packetStart = state.FirstInstant!.Value.PlusFrames(state.ConvertedSamples, SampleRate);
        state.ConvertedSamples += converted.Count;

        var startIndex = FrameIndex(packetStart);
        var endIndex = startIndex + converted.Count;

        if (endIndex > emittedFrames)
        {
            var requiredLength = (int)(endIndex - emittedFrames);
            while (mixBuffer.Count < requiredLength)
            {
                mixBuffer.Add(0f);
            }

            var skip = startIndex < emittedFrames ? (int)(emittedFrames - startIndex) : 0;
            var offset = (int)(Math.Max(startIndex, emittedFrames) - emittedFrames);
            for (var index = skip; index < converted.Count; index++)
            {
                mixBuffer[offset + (index - skip)] += converted[index];
            }
        }

        if (endIndex > state.DeliveredThrough)
        {
            state.DeliveredThrough = endIndex;
        }

        if (endIndex > latestDelivered)
        {
            latestDelivered = endIndex;
        }

        return DrainReady();
    }

    private List<CapturedBlock> DrainReady()
    {
        if (roots.Count == 0)
        {
            return EmitUpTo(emittedFrames + mixBuffer.Count);
        }

        var minDelivered = long.MaxValue;
        foreach (var root in roots.Values)
        {
            if (root.DeliveredThrough < minDelivered)
            {
                minDelivered = root.DeliveredThrough;
            }
        }

        var target = roots.Count == 1
            ? minDelivered
            : Math.Max(minDelivered, latestDelivered - AlignmentHoldbackFrames);

        return target > emittedFrames ? EmitUpTo(target) : [];
    }

    private List<CapturedBlock> EmitUpTo(long targetFrame)
    {
        var blocks = new List<CapturedBlock>();
        var totalToEmit = targetFrame - emittedFrames;
        if (totalToEmit <= 0)
        {
            return blocks;
        }

        var fromBuffer = (int)Math.Min(totalToEmit, mixBuffer.Count);
        var offset = 0;
        while (offset < fromBuffer)
        {
            var length = Math.Min(MicrophoneCapture.MaxBlockSamples, fromBuffer - offset);
            var samples = mixBuffer.GetRange(offset, length).ToArray();
            blocks.Add(new CapturedBlock(samples, anchor.PlusFrames(emittedFrames, SampleRate)) { CallAppStream = streamNumber });
            emittedFrames += length;
            offset += length;
        }

        if (fromBuffer > 0)
        {
            mixBuffer.RemoveRange(0, fromBuffer);
        }

        var remainingSilence = targetFrame - emittedFrames;
        while (remainingSilence > 0)
        {
            var chunk = (int)Math.Min(MaxSilenceBlock, remainingSilence);
            blocks.Add(new CapturedBlock(new float[chunk], anchor.PlusFrames(emittedFrames, SampleRate)) { CallAppStream = streamNumber });
            emittedFrames += chunk;
            remainingSilence -= chunk;
        }

        return blocks;
    }

    private long FrameIndex(Instant instant) =>
        (long)Math.Round((double)(instant - anchor).Ticks * SampleRate / TimeSpan.TicksPerSecond);

    private sealed class RootState(long deliveredThrough)
    {
        public Resampler? Resampler { get; set; }

        public Instant? FirstInstant { get; set; }

        public long ConvertedSamples { get; set; }

        public long DeliveredThrough { get; set; } = deliveredThrough;
    }
}
