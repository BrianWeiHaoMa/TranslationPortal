using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

/// <summary>
/// One clip on one stream, already in the stream's rate and at its gain: what of it was handed, when it started, and
/// whether it ended (Composition Audio, a clip). The one home of a clip's start and end, for every stream that plays
/// clips. Not thread-safe: the mix holding it is guarded by <see cref="AudioRouter"/>.
/// </summary>
internal sealed class ClipPlayback(long id, float[] samples)
{
    /// <summary>
    /// The clip to hand from the next fill, or null for one that converted to no frames: that has nothing to play and
    /// ends at once, played whole with no start, so it never holds the place of the clips after it.
    /// </summary>
    public static ClipPlayback? Take(long id, float[] samples, List<Action<IAudioListener>> notices)
    {
        if (samples.Length == 0)
        {
            notices.Add(listener => listener.ClipEnded(id, ClipEnd.PlayedWhole));
            return null;
        }

        return new ClipPlayback(id, samples);
    }

    public long Id { get; } = id;

    /// <summary>The clip in the stream's rate, at its gain, one sample per frame for every channel.</summary>
    public float[] Samples { get; } = samples;

    public int Handed { get; private set; }

    /// <summary>The stream frame its first sample was handed in, once it was.</summary>
    public long? FirstFrame { get; private set; }

    public bool Started { get; private set; }

    public bool Stopped { get; private set; }

    /// <summary>Adds its next samples to <paramref name="frames"/>, the first of which is stream frame <paramref name="filled"/>.</summary>
    public void AddTo(Span<float> frames, int channels, long filled)
    {
        if (Stopped)
        {
            return;
        }

        var count = frames.Length / channels;
        for (var frame = 0; frame < count && Handed < Samples.Length; frame++)
        {
            FirstFrame ??= filled + frame;
            var sample = Samples[Handed++];
            for (var channel = 0; channel < channels; channel++)
            {
                frames[(frame * channels) + channel] += sample;
            }
        }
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
        return FirstFrame is null;
    }

    /// <summary>
    /// Stream frame <paramref name="frame"/> began to play at <paramref name="at"/>: adds the clip's start to
    /// <paramref name="notices"/> once its first sample has played, and gives its end once its last handed sample has.
    /// </summary>
    public ClipEnd? Played(long frame, Instant at, int sampleRate, List<Action<IAudioListener>> notices)
    {
        if (FirstFrame is not { } first)
        {
            return null;
        }

        if (!Started && frame >= first)
        {
            Started = true;
            var startedAt = at - TimeSpan.FromTicks((frame - first) * TimeSpan.TicksPerSecond / sampleRate);
            notices.Add(listener => listener.ClipStarted(Id, startedAt));
        }

        // A clip stopped once every sample was already handed plays whole all the same, and is reported so.
        var whole = Handed == Samples.Length;
        return (whole || Stopped) && frame >= first + Handed ? (whole ? ClipEnd.PlayedWhole : ClipEnd.Stopped) : null;
    }
}
