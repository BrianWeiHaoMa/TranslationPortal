using TranslationPortal.Audio;
using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

/// <summary>What hands Audio a clip, and hears that clip's start and end.</summary>
internal interface IClipOwner
{
    void ClipStarted(long clipId, Instant at);

    void ClipEnded(long clipId, ClipEnd end);
}

/// <summary>
/// The one source of clip identifiers for the run, wherever a clip plays, virtual microphone or headphones, and the way
/// each clip's start and end reach only whoever handed that clip over (Composition Audio, a clip; the "Whole, in order"
/// entry's stops by identifier). Directions' thread only (R1).
/// </summary>
internal sealed class ClipReports
{
    private readonly Dictionary<long, IClipOwner> owners = [];
    private long last;

    /// <summary>A new identifier, never given before in the run, whose reports go to <paramref name="owner"/>.</summary>
    public long Take(IClipOwner owner)
    {
        var id = ++last;
        owners[id] = owner;
        return id;
    }

    public void Started(long clipId, Instant at)
    {
        if (owners.TryGetValue(clipId, out var owner))
        {
            owner.ClipStarted(clipId, at);
        }
    }

    /// <summary>A clip ends once; its owner hears of it and the identifier names nothing more.</summary>
    public void Ended(long clipId, ClipEnd end)
    {
        if (owners.Remove(clipId, out var owner))
        {
            owner.ClipEnded(clipId, end);
        }
    }
}
