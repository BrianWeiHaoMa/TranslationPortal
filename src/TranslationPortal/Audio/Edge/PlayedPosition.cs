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
    /// The report for one reading taken before any frame beyond <paramref name="filled"/> was handed over, or null when
    /// it adds nothing: no frame past the last one reported, or the position still at the stream's start, where it
    /// sits before the stream plays. A reading past every frame filled (the buffer ran dry) reports the last frame
    /// filled, at the instant it began.
    /// </summary>
    public (long Frame, Instant At)? Take(ulong position, ulong frequency, Instant stamp, long filled)
    {
        if (frequency == 0 || filled <= 0 || (position == 0 && silence == 0))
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
}
