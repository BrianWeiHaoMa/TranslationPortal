using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

/// <summary>
/// What one virtual-microphone stream plays: its exactly two inputs, the microphone through its gain and one clip at a
/// time, summed (R2, the G6 entry). Microphone frames wait, converted to the stream's format and stamped with their
/// capture instants, until the gain is confirmed through them; a clip is converted whole and handed from the next fill.
/// Not thread-safe: <see cref="AudioRouter"/> guards it, and hands on the notices it returns.
/// </summary>
internal sealed class VirtualMicrophoneMix(AudioFormat format, MicrophoneGain gain)
{
    /// <summary>
    /// Microphone frames waiting longer than this for their gain to be confirmed are let go, oldest first, so a caller
    /// that stops confirming cannot grow the queue without bound; a caller confirming as it handles blocks never nears it.
    /// </summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// After running dry, the microphone resumes only once this much is confirmed and waiting: confirmation trails
    /// capture by the 16 kHz conversion and the caller's handling, so without the margin every fill would catch up
    /// with it and cut silence into the user's voice.
    /// </summary>
    private static readonly TimeSpan Margin = TimeSpan.FromMilliseconds(20);

    private readonly Queue<WaitingFrames> waiting = new();
    private bool flowing;
    private long waitingFrames;
    private object? microphoneStream;
    private Resampler? converter;
    private bool spreadMono;
    private Instant converterStart;
    private long converterFrames;
    private Instant? newestWaiting;
    private ClipPlayback? clip;
    private long filled;

    public AudioFormat Format { get; } = format;

    public bool HasClip => clip is not null;

    /// <summary>
    /// Takes frames of a microphone stream, <paramref name="firstFrame"/> being the capture instant of the first.
    /// A new <paramref name="stream"/> starts a new conversion, timed from its first frames here.
    /// </summary>
    public void TakeMicrophone(object stream, AudioFormat microphone, ReadOnlySpan<float> frames, Instant firstFrame)
    {
        if (!ReferenceEquals(stream, microphoneStream))
        {
            microphoneStream = stream;
            spreadMono = microphone.Channels != Format.Channels;
            converter = new Resampler(microphone.SampleRate, Format.SampleRate, spreadMono ? 1 : Format.Channels);
            converterStart = firstFrame;
            converterFrames = 0;
        }

        var converted = new List<float>();
        converter!.Process(spreadMono ? ChannelMix.ToMono(frames, microphone.Channels) : frames, converted);
        var samples = spreadMono ? ChannelMix.Spread(converted, Format.Channels) : converted.ToArray();
        var count = samples.Length / Format.Channels;
        if (count == 0)
        {
            return;
        }

        waiting.Enqueue(new WaitingFrames(converterStart, converterFrames, samples));
        converterFrames += count;
        waitingFrames += count;
        newestWaiting = converterStart.PlusFrames(converterFrames - 1, Format.SampleRate);
        while (waitingFrames > LongestWait.Ticks * Format.SampleRate / TimeSpan.TicksPerSecond)
        {
            var oldest = waiting.Dequeue();
            waitingFrames -= oldest.Remaining(Format.Channels);
        }
    }

    /// <summary>The microphone's gain became 0: nothing waiting is ever handed (G6).</summary>
    public void DropWaitingMicrophone()
    {
        waiting.Clear();
        waitingFrames = 0;
    }

    /// <summary>
    /// Takes the clip, converted, to hand from the next fill. One that converted to no frames has nothing to play and
    /// ends at once, played whole with no start, so it never holds the place of the clips after it.
    /// </summary>
    public void Play(long clipId, float[] samples, List<Action<IAudioListener>> notices)
    {
        clip = new ClipPlayback(clipId, samples);
        if (samples.Length == 0)
        {
            End(ClipEnd.PlayedWhole, notices);
        }
    }

    /// <summary>Hands nothing more of the clip; it ends once what was handed has played, at once if none was.</summary>
    public void Stop(long clipId, List<Action<IAudioListener>> notices)
    {
        if (clip is null || clip.Id != clipId || clip.Stopped)
        {
            return;
        }

        clip.Stopped = true;
        if (clip.FirstFrame is null)
        {
            End(ClipEnd.Stopped, notices);
        }
    }

    /// <summary>The stream failed or its endpoint went: a clip not yet ended is lost with it.</summary>
    public void Lose(List<Action<IAudioListener>> notices)
    {
        if (clip is not null)
        {
            End(ClipEnd.LostWithEndpoint, notices);
        }

        DropWaitingMicrophone();
    }

    public void Fill(Span<float> frames)
    {
        frames.Clear();
        var count = frames.Length / Format.Channels;
        FillMicrophone(frames, count);
        if (clip is { Stopped: false } playing)
        {
            for (var frame = 0; frame < count && playing.Handed < playing.Samples.Length; frame++)
            {
                playing.FirstFrame ??= filled + frame;
                var sample = playing.Samples[playing.Handed++];
                for (var channel = 0; channel < Format.Channels; channel++)
                {
                    frames[(frame * Format.Channels) + channel] += sample;
                }
            }
        }

        filled += count;
    }

    /// <summary>Frame <paramref name="frame"/> of the stream began to play at <paramref name="at"/>.</summary>
    public void Played(long frame, Instant at, List<Action<IAudioListener>> notices)
    {
        if (clip is not { FirstFrame: { } first } playing)
        {
            return;
        }

        if (!playing.Started && frame >= first)
        {
            playing.Started = true;
            var startedAt = at - TimeSpan.FromTicks((frame - first) * TimeSpan.TicksPerSecond / Format.SampleRate);
            var id = playing.Id;
            notices.Add(listener => listener.ClipStarted(id, startedAt));
        }

        // A clip stopped once every sample was already handed plays whole all the same, and is reported so.
        var whole = playing.Handed == playing.Samples.Length;
        if ((whole || playing.Stopped) && frame >= first + playing.Handed)
        {
            End(whole ? ClipEnd.PlayedWhole : ClipEnd.Stopped, notices);
        }
    }

    private void FillMicrophone(Span<float> frames, int count)
    {
        flowing = flowing || ConfirmedWaiting() >= Margin.Ticks * Format.SampleRate / TimeSpan.TicksPerSecond;
        var frame = 0;
        while (flowing && frame < count)
        {
            if (!waiting.TryPeek(out var head) || !gain.IsConfirmed(head.InstantOfNext(Format.SampleRate)))
            {
                flowing = false;
                break;
            }

            var captured = head.InstantOfNext(Format.SampleRate);

            var level = (float)gain.GainAt(captured);
            if (level != 0)
            {
                for (var channel = 0; channel < Format.Channels; channel++)
                {
                    frames[(frame * Format.Channels) + channel] = head.Samples[(head.Consumed * Format.Channels) + channel] * level;
                }

                frame++;
            }

            head.Consumed++;
            waitingFrames--;
            if (head.Remaining(Format.Channels) == 0)
            {
                waiting.Dequeue();
            }
        }

        if (waiting.TryPeek(out var next))
        {
            gain.ForgetBefore(next.InstantOfNext(Format.SampleRate));
        }
        else if (newestWaiting is { } newest)
        {
            gain.ForgetBefore(newest);
        }
    }

    /// <summary>How many waiting frames, from the oldest, the gain is confirmed through.</summary>
    private long ConfirmedWaiting()
    {
        if (!waiting.TryPeek(out var head) || gain.ConfirmedThrough is not { } confirmed)
        {
            return 0;
        }

        var oldest = head.InstantOfNext(Format.SampleRate);
        return confirmed < oldest ? 0 : Math.Min(waitingFrames, ((confirmed - oldest).Ticks * Format.SampleRate / TimeSpan.TicksPerSecond) + 1);
    }

    private void End(ClipEnd end, List<Action<IAudioListener>> notices)
    {
        var id = clip!.Id;
        clip = null;
        notices.Add(listener => listener.ClipEnded(id, end));
    }

    /// <summary>Converted microphone frames, frame n of the conversion begun at <see cref="Start"/> being <see cref="FirstFrame"/>.</summary>
    private sealed class WaitingFrames(Instant start, long firstFrame, float[] samples)
    {
        public Instant Start { get; } = start;

        public long FirstFrame { get; } = firstFrame;

        public float[] Samples { get; } = samples;

        public int Consumed { get; set; }

        public int Remaining(int channels) => (Samples.Length / channels) - Consumed;

        public Instant InstantOfNext(int sampleRate) => Start.PlusFrames(FirstFrame + Consumed, sampleRate);
    }

    private sealed class ClipPlayback(long id, float[] samples)
    {
        public long Id { get; } = id;

        /// <summary>The clip in the stream's rate, at its gain, one sample per frame for every channel.</summary>
        public float[] Samples { get; } = samples;

        public int Handed { get; set; }

        /// <summary>The stream frame its first sample was handed in, once it was.</summary>
        public long? FirstFrame { get; set; }

        public bool Started { get; set; }

        public bool Stopped { get; set; }
    }
}
