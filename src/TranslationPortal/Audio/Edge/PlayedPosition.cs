using TranslationPortal.Clock;

namespace TranslationPortal.Audio.Edge;

/// <summary>
/// Turns a render stream's clock readings (the device position of the frame now playing, in the clock's own units,
/// and Windows' stamp of that reading) into the edge's <see cref="IRenderSource.Played"/> reports: frame f began to
/// play at the instant reported, every frame before it had, and frames never go backwards. What was handed to Windows
/// says nothing about what plays: only the device position does. The device position moves on while the buffer runs
/// dry, so once a reading is past every frame filled, the frames filled after it are counted from the next position.
/// </summary>
public sealed class PlayedPosition(int sampleRate)
{
    private long reported = -1;
    private long silence;

    /// <summary>
    /// When frame <paramref name="filled"/>, the next to be handed over, would begin to play by one reading taken before
    /// it is, or null when the reading cannot tell: the position still at the stream's start, or past every frame filled
    /// (the buffer ran dry, and the next frames start wherever the device has moved on to). Call it before
    /// <see cref="Take"/> with the same reading. Counted from the position's exact place between frames, rounded up to
    /// the clock's tick, so the instant is never early.
    /// </summary>
    public Instant? NextFrameAt(ulong position, ulong frequency, Instant stamp, long filled)
    {
        if (!Tells(position, frequency))
        {
            return null;
        }

        // How far the next frame is from the position, in units of 1 / (frequency × sampleRate) seconds.
        var ahead = ((Int128)(filled + silence) * frequency) - ((Int128)position * sampleRate);
        if (ahead <= 0)
        {
            return null;
        }

        var scale = (Int128)frequency * sampleRate;
        return new Instant(stamp.Ticks + (long)(((ahead * TimeSpan.TicksPerSecond) + scale - 1) / scale));
    }

    /// <summary>
    /// The report for one reading taken before any frame beyond <paramref name="filled"/> was handed over, or null when
    /// it adds nothing: no frame past the last one reported, or the position still at the stream's start, where it
    /// sits before the stream plays. A reading past every frame filled (the buffer ran dry) reports the last frame
    /// filled, at the instant it began.
    /// </summary>
    public (long Frame, Instant At)? Take(ulong position, ulong frequency, Instant stamp, long filled)
    {
        if (filled <= 0 || !Tells(position, frequency))
        {
            return null;
        }

        var frame = (long)((UInt128)position * (UInt128)sampleRate / frequency) - silence;
        var at = stamp;
        if (frame >= filled)
        {
            var past = frame - (filled - 1);
            at = stamp.PlusFrames(-past, sampleRate);
            silence += past;
            frame = filled - 1;
        }

        if (frame <= reported)
        {
            return null;
        }

        reported = frame;
        return (frame, at);
    }

    /// <summary>A reading says where the stream is unless its clock has no units or it still sits at the stream's start.</summary>
    private bool Tells(ulong position, ulong frequency) => frequency != 0 && (position != 0 || silence != 0);
}
