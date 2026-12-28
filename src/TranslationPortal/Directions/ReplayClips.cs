using System.Globalization;
using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>
/// What the window shows of replay (G18): the entries held for replay, in number order, and the one replaying, if any.
/// Numbers only, nothing of what they said (N3).
/// </summary>
public sealed record ReplayState(IReadOnlyList<int> Available, int? Playing)
{
    public bool Equals(ReplayState? other) => other is not null && Playing == other.Playing && Available.SequenceEqual(other.Available);

    public override int GetHashCode() => HashCode.Combine(Playing, Available.Count);
}

/// <summary>
/// The synthesized clips of recent voiced entries, held in memory only for replay (G18, N3, R4; State, Everything else):
/// at most <see cref="MaxEntries"/> entries within <see cref="MaxSamples"/> samples, ordered by entry number, the lowest
/// number dropped first, so outgoing and incoming entries finishing out of order keep the same ones. A clip larger than
/// the whole bound is never held. Directions' thread only (R1).
/// </summary>
internal sealed class ReplayClips
{
    public const int MaxEntries = 10;

    /// <summary>16 MB of 32-bit samples.</summary>
    public const long MaxSamples = 16 * 1024 * 1024 / sizeof(float);

    private readonly SortedList<int, HeldClip> held = [];
    private long samples;

    /// <summary>Advances whenever what is held changes.</summary>
    public long Revision { get; private set; }

    public IReadOnlyList<int> Numbers => [.. held.Keys];

    /// <summary>The highest-numbered entry held, or null.</summary>
    public int? Latest => held.Count > 0 ? held.Keys[^1] : null;

    /// <summary>
    /// Holds the voice clip of <paramref name="ended"/>, an entry whose voice clip just ended, when that made it voiced:
    /// never one cut short or not voiced, and never a monitor copy, which is not its voice clip (G18).
    /// </summary>
    public void Offer(TranscriptEntry ended, SynthesizedClip clip)
    {
        if (ended.Outcome != UtteranceOutcome.Voiced || clip.Samples.Length > MaxSamples)
        {
            return;
        }

        Drop([ended.Number]);
        held.Add(ended.Number, new HeldClip(ended.Direction, clip));
        samples += clip.Samples.Length;
        while (held.Count > MaxEntries || samples > MaxSamples)
        {
            samples -= held.Values[0].Clip.Samples.Length;
            held.RemoveAt(0);
        }

        Revision++;
    }

    /// <summary>Lets go of every listed entry held.</summary>
    public void Drop(IEnumerable<int> numbers)
    {
        foreach (var number in numbers)
        {
            if (held.Remove(number, out var gone))
            {
                samples -= gone.Clip.Samples.Length;
                Revision++;
            }
        }
    }

    public HeldClip? Find(int number) => held.GetValueOrDefault(number);

    public sealed record HeldClip(Direction Direction, SynthesizedClip Clip);
}

/// <summary>
/// Replay (G11, G18): an entry held for replay plays again in the headphones only, never on the virtual microphone and
/// never into the recent conversation, beside any live incoming, test, or monitor clip, which it neither stops nor
/// delays. It supersedes only an earlier replay or a voice sample, and a sample supersedes it (the G6 entry).
/// </summary>
public sealed partial class DirectionsPart
{
    private readonly ReplayClips replayClips = new();
    private Replaying? replaying;

    // What the window was last sent, or null when a page that loaded has yet to be sent it.
    private (long Revision, int? Playing)? replaySent;

    private IntentAnswer? ReplayIntent(Intent intent)
    {
        if (intent.Name != Intent.ReplayEntryName)
        {
            return null;
        }

        if (intent.Arguments is not { Count: 1 or 2 } arguments
            || !arguments.TryGetValue(Intent.ReplayEntryNumber, out var value)
            || (arguments.Count == 2 && arguments.GetValueOrDefault(Intent.ReplayEntryStop) != "true")
            || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || number <= 0
            || number.ToString(CultureInfo.InvariantCulture) != value)
        {
            return IntentAnswer.No("Replaying takes only the entry's number, written as a whole number above zero, and stop as \"true\".");
        }

        // The entry's own button stops what it started; a stop for a replay already over changes nothing.
        if (arguments.Count == 2)
        {
            if (replaying is { VolumePreview: false } current && current.Number == number)
            {
                StopReplay();
            }

            return IntentAnswer.Yes;
        }

        if (replayClips.Find(number) is null)
        {
            return IntentAnswer.No("That entry is no longer held for replay.");
        }

        if (!headphones.IsPresent)
        {
            return IntentAnswer.No("Replay plays in the headphones. Connect them, or choose them in Audio, to replay.");
        }

        StartReplay(number);
        return IntentAnswer.Yes;
    }

    // The replay hotkey's press: the latest voiced entry still held, from its start even when it is replaying (G11).
    private void ReplayLatest()
    {
        if (replayClips.Latest is { } latest && headphones.IsPresent)
        {
            StartReplay(latest);
        }
    }

    private void StartReplay(int number, double? previewVolume = null)
    {
        var held = replayClips.Find(number)!;
        SupersedeSample();
        StopReplay();
        replaying = new Replaying(number, clips.Take(new ReplayClipOwner(this)), previewVolume.HasValue);
        // At the volume its direction's voice now plays at (G7, G13).
        var volume = held.Direction == Direction.Incoming ? document!.IncomingVoiceVolume : document!.OutgoingVoiceVolume;
        router!.PlayOnHeadphones(new Clip(replaying.ClipId, held.Clip.Samples, held.Clip.SampleRate, previewVolume ?? volume));
        // The Voices view shows a superseded sample no more.
        Publish();
    }

    private void StopReplay()
    {
        if (replaying is { } current)
        {
            replaying = null;
            router!.StopOnHeadphones(current.ClipId);
        }
    }

    // Entries cleared from the transcript are no longer held, and one of them replaying stops (G18).
    private void DropFromReplay(IReadOnlyList<int> cleared)
    {
        replayClips.Drop(cleared);
        if (replaying is { } current && cleared.Contains(current.Number))
        {
            StopReplay();
        }
    }

    // After every event, and once for a page that loaded. An entry dropped by the bound while it replays plays out.
    private void PublishReplay()
    {
        var playing = replaying is { VolumePreview: false } ? replaying.Number : (int?)null;
        var now = (replayClips.Revision, playing);
        if (replaySent == now)
        {
            return;
        }

        replaySent = now;
        listener.ReplayChanged(new ReplayState(replayClips.Numbers, playing));
    }

    // A report for a replay since superseded or stopped names an identifier no longer replaying, and changes nothing.
    private void ReplayEnded(long clipId)
    {
        if (replaying?.ClipId == clipId)
        {
            replaying = null;
        }
    }

    private sealed record Replaying(int Number, long ClipId, bool VolumePreview);

    private sealed class ReplayClipOwner(DirectionsPart part) : IClipOwner
    {
        public void ClipStarted(long clipId, Instant at)
        {
        }

        public void ClipEnded(long clipId, ClipEnd end) => part.ReplayEnded(clipId);
    }
}
