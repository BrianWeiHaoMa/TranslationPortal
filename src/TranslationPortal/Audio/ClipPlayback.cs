using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

/// <summary>
/// One clip on one stream, converted frame by frame into the stream's rate at its gain as each fill hands it: what of
/// it was handed, when it started, and whether it ended (Composition Audio, a clip). Resampling on fill keeps starting
/// long clips on high-rate endpoints off the caller's thread. The one home of a clip's start and end, for every stream
/// that plays clips. Not thread-safe: the mix holding it is guarded by <see cref="AudioRouter"/>.
/// </summary>
internal sealed class ClipPlayback(long id, float[] sourceSamples, int inRate, int outRate, float gain, long totalFrames, Instant? latestStart = null)
{
    private readonly ClipOutput output = new(id);
    private readonly Resampler resampler = new(inRate, outRate, 1);

    /// <summary>
    /// The clip to hand from the next fill, or null for one that converts to no frames: that has nothing to play and
    /// ends at once, played whole with no start, so it never holds the place of the clips after it.
    /// </summary>
    public static ClipPlayback? Take(Clip clip, int outRate, List<Action<IAudioListener>> notices)
    {
        var totalFrames = Resampler.FramesAtRate(clip.Samples.Length, clip.SampleRate, outRate);
        if (totalFrames == 0)
        {
            notices.Add(listener => listener.ClipEnded(clip.Id, ClipEnd.PlayedWhole));
            return null;
        }

        return new ClipPlayback(clip.Id, clip.Samples, clip.SampleRate, outRate, (float)clip.Gain, totalFrames, clip.LatestStart);
    }

    /// <summary>A product sound to hand from the next fill, or null when it has no frames.</summary>
    public static ClipPlayback? TakeSound(float[] samples, int inRate, int outRate, double gain)
    {
        var totalFrames = Resampler.FramesAtRate(samples.Length, inRate, outRate);
        return totalFrames == 0 ? null : new ClipPlayback(0, samples, inRate, outRate, (float)gain, totalFrames);
    }

    public long Id { get; } = id;

    public long Handed { get; private set; }

    public Instant? PendingLatestStart => Handed == 0 ? latestStart : null;

    /// <summary>The one home of the clip-expiry deadline comparison across both endpoints (G15, G27, Composition Audio).</summary>
    public bool IsExpiredAt(RenderTiming timing) =>
        PendingLatestStart is { } deadline
        && (timing.Now > deadline || (timing.FirstFrameAt is { } first && first > deadline));

    /// <summary>How much of this clip the endpoint's clock has confirmed played, including the current frame.</summary>
    public int PlayedFrames { get; private set; }

    public bool Stopped { get; private set; }

    public ClipEnd? End { get; set; }

    /// <summary>Adds its next samples to <paramref name="frames"/>, the first of which is stream frame <paramref name="filled"/>.</summary>
    public void AddTo(Span<float> frames, int channels, long filled)
    {
        if (Stopped)
        {
            return;
        }

        var count = (int)Math.Min(frames.Length / channels, totalFrames - Handed);
        for (var frame = 0; frame < count; frame++)
        {
            var sample = resampler.ReadMonoFrame(sourceSamples, Handed++) * gain;
            for (var channel = 0; channel < channels; channel++)
            {
                frames[(frame * channels) + channel] += sample;
            }
        }

        output.Handed(filled, count);
    }

    /// <summary>
    /// Hands nothing more of it. True when it ends now, stopped, because none of it was handed; otherwise it ends once
    /// what was handed has played. A clip already stopped is left alone and gives false.
    /// </summary>
    public bool Stop()
    {
        if (Stopped)
        {
            return false;
        }

        Stopped = true;
        return output.FirstFrame is null;
    }

    /// <summary>
    /// Stream frame <paramref name="frame"/> began to play at <paramref name="at"/>: adds the clip's start to
    /// <paramref name="notices"/> once its first sample has played, and gives its end once its last handed sample has.
    /// </summary>
    public ClipEnd? Played(long frame, Instant at, int sampleRate, List<Action<IAudioListener>> notices)
    {
        if (output.FirstFrame is not { } first)
        {
            return null;
        }

        output.Played(frame, at, sampleRate, notices);
        PlayedFrames = (int)Math.Clamp(frame - first + 1, 0, Handed);

        // A clip stopped once every sample was already handed plays whole all the same, and is reported so.
        var whole = Handed == totalFrames;
        return (whole || Stopped) && output.IsDrained ? (whole ? ClipEnd.PlayedWhole : ClipEnd.Stopped) : null;
    }
}

/// <summary>Tracks the frames handed to one render stream and reports the clip's first audible frame once.</summary>
internal sealed class ClipOutput(long id)
{
    private bool started;
    private long through;
    private long played;

    public long? FirstFrame { get; private set; }

    public bool IsDrained => FirstFrame is null || played >= through;

    public void Handed(long first, int count)
    {
        if (count > 0)
        {
            FirstFrame ??= first;
            through = first + count;
        }
    }

    public void Played(long frame, Instant at, int rate, List<Action<IAudioListener>> notices)
    {
        played = frame;
        if (!started && FirstFrame is { } first && frame >= first)
        {
            started = true;
            var startedAt = at.PlusFrames(first - frame, rate);
            notices.Add(listener => listener.ClipStarted(id, startedAt));
        }
    }

    /// <summary>The old stream can no longer play, and the next one's frame numbering starts from zero.</summary>
    public void Detach()
    {
        FirstFrame = null;
        through = 0;
        played = 0;
    }
}
