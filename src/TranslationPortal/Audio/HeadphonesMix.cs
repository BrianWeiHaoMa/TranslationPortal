using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

/// <summary>
/// What the headphones' stream plays: every clip and sound handed to it, summed, each from the next fill and none
/// waiting for another (Composition Audio: "The headphones take clips and the product's sounds, mixed"). A clip has its
/// start, its end, and a stop by its identifier; a sound has none of them. Not thread-safe: <see cref="AudioRouter"/>
/// guards it, and hands on the notices it returns.
/// </summary>
internal sealed class HeadphonesMix(AudioFormat format)
{
    private readonly List<ClipPlayback> clips = [];
    private readonly List<ClipPlayback> sounds = [];
    public AudioFormat Format { get; } = format;

    public long FilledFrames { get; private set; }

    public bool HasClip(long clipId) => clips.Any(clip => clip.Id == clipId);

    /// <summary>A sound handed to it has not yet played to its last sample.</summary>
    public bool HasSounds => sounds.Count > 0;

    /// <summary>Takes the clip beside whatever plays (<see cref="ClipPlayback.Take"/>).</summary>
    public void Play(Clip clip, List<Action<IAudioListener>> notices)
    {
        if (ClipPlayback.Take(clip, Format.SampleRate, notices) is { } playback)
        {
            clips.Add(playback);
        }
    }

    /// <summary>Takes a sound beside whatever plays.</summary>
    public void PlaySound(float[] samples, int sampleRate, double gain)
    {
        if (ClipPlayback.TakeSound(samples, sampleRate, Format.SampleRate, gain) is { } playback)
        {
            sounds.Add(playback);
        }
    }

    /// <summary>Hands nothing more of that one clip; it ends once what was handed has played, at once if none was.</summary>
    public void Stop(long clipId, List<Action<IAudioListener>> notices)
    {
        if (clips.FirstOrDefault(clip => clip.Id == clipId) is { } clip && clip.Stop())
        {
            End(clip, ClipEnd.Stopped, notices);
        }
    }

    /// <summary>The stream failed or its endpoint went: every clip not yet ended is lost with it, and the sounds with it.</summary>
    public void Lose(List<Action<IAudioListener>> notices)
    {
        foreach (var clip in clips.ToList())
        {
            End(clip, ClipEnd.LostWithEndpoint, notices);
        }

        sounds.Clear();
    }

    /// <summary>
    /// Expires any pending clip whose latest start is already passed by <paramref name="timing"/> without handing any
    /// samples yet, so draining those expiry notices cannot race with a concurrent clip or monitor copy already written
    /// into the current render buffer.
    /// </summary>
    public void ExpirePending(RenderTiming timing, List<Action<IAudioListener>> notices)
    {
        foreach (var playing in clips.ToList())
        {
            if (playing.IsExpiredAt(timing))
            {
                End(playing, ClipEnd.Expired, notices);
            }
        }
    }

    public void Fill(Span<float> frames, RenderTiming timing, List<Action<IAudioListener>> notices)
    {
        frames.Clear();
        foreach (var playing in clips.ToList())
        {
            if (playing.PendingLatestStart is not null)
            {
                if (playing.IsExpiredAt(timing))
                {
                    End(playing, ClipEnd.Expired, notices);
                    continue;
                }

                if (timing.FirstFrameAt is null)
                {
                    continue;
                }
            }

            playing.AddTo(frames, Format.Channels, FilledFrames);
        }

        foreach (var sound in sounds)
        {
            sound.AddTo(frames, Format.Channels, FilledFrames);
        }

        FilledFrames += frames.Length / Format.Channels;
    }

    /// <summary>Frame <paramref name="frame"/> of the stream began to play at <paramref name="at"/>.</summary>
    public void Played(long frame, Instant at, List<Action<IAudioListener>> notices)
    {
        foreach (var clip in clips.ToList())
        {
            if (clip.Played(frame, at, Format.SampleRate, notices) is { } end)
            {
                End(clip, end, notices);
            }
        }

        // A sound reports nothing: it is let go once its last sample has played.
        sounds.RemoveAll(sound => sound.Played(frame, at, Format.SampleRate, []) is not null);
    }

    private void End(ClipPlayback clip, ClipEnd end, List<Action<IAudioListener>> notices)
    {
        clips.Remove(clip);
        var id = clip.Id;
        notices.Add(listener => listener.ClipEnded(id, end));
    }
}
