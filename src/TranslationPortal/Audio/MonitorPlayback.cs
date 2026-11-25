using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

/// <summary>A headphone copy of one outgoing clip. All access is under Audio's state lock.</summary>
internal sealed class MonitorPlayback(long id, Clip original, ClipPlayback source, int cableRate)
{
    private readonly ClipOutput output = new(id);
    private Resampler? resampler;
    private int headphoneRate;
    private long length;
    private long next;
    private bool missed;
    private bool lostBufferedFrames;
    private bool skippedWhileSilent;
    private bool stopped;

    public long Id { get; } = id;

    public void Attach(AudioFormat format)
    {
        headphoneRate = format.SampleRate;
        resampler = new Resampler(original.SampleRate, headphoneRate, 1);
        length = Resampler.FramesAtRate(original.Samples.Length, original.SampleRate, headphoneRate);
        next = ConfirmedThrough();
        missed |= next != 0;
    }

    public void Detach()
    {
        lostBufferedFrames |= !output.IsDrained;
        missed |= lostBufferedFrames;
        output.Detach();
        resampler = null;
    }

    public void SkipWhileSilent()
    {
        if (resampler is not null && ConfirmedThrough() > next)
        {
            next = ConfirmedThrough();
            skippedWhileSilent = true;
        }
    }

    public void Stop() => stopped = true;

    public bool HasMoreToHand(float volume) =>
        resampler is not null && volume > 0 && !stopped && source.End is not (ClipEnd.LostWithEndpoint or ClipEnd.Expired)
        && next < (source.End == ClipEnd.Stopped ? ConfirmedThrough() : length);

    public int Fill(Span<float> frames, int channels, long firstFrame, float volume)
    {
        if (!HasMoreToHand(volume))
        {
            return 0;
        }

        var wanted = frames.Length / channels;
        var ready = ConfirmedThrough() - next;
        // Start with a full fill to avoid a sliver of voice every time the two clocks report out of phase.
        // At the end the last part of the clip can be shorter than a fill.
        if (ready < wanted && source.End is null)
        {
            return 0;
        }

        var count = (int)Math.Min(wanted, ready);
        for (var frame = 0; frame < count; frame++)
        {
            var sample = resampler!.ReadMonoFrame(original.Samples, next++) * volume;
            for (var channel = 0; channel < channels; channel++)
            {
                frames[(frame * channels) + channel] += sample;
            }
        }

        output.Handed(firstFrame, count);
        return count;
    }

    public void Played(long frame, Instant at, List<Action<IAudioListener>> notices) =>
        output.Played(frame, at, headphoneRate, notices);

    public ClipEnd? EndWhenDrained(float volume)
    {
        if (!output.IsDrained)
        {
            return null;
        }

        if (source.End is ClipEnd.LostWithEndpoint or ClipEnd.Expired)
        {
            return source.End;
        }

        if (resampler is null && lostBufferedFrames && (stopped || source.End is not null))
        {
            return ClipEnd.LostWithEndpoint;
        }

        if (next == length && resampler is not null && !missed && !skippedWhileSilent)
        {
            return ClipEnd.PlayedWhole;
        }

        if (stopped)
        {
            return ClipEnd.Stopped;
        }

        if (source.End is null || HasMoreToHand(volume))
        {
            return null;
        }

        if (resampler is null || missed)
        {
            return ClipEnd.LostWithEndpoint;
        }

        return ClipEnd.Stopped;
    }

    // Even the cable's already-filled buffer can be lost before playing. Its playback reports release the copy.
    private long ConfirmedThrough() => Math.Min(length, Resampler.FramesAtRate(source.PlayedFrames, cableRate, headphoneRate));
}
