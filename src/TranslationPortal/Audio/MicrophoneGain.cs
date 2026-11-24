using TranslationPortal.Clock;

namespace TranslationPortal.Audio;

/// <summary>
/// The microphone's gain on the virtual microphone, by capture instant (Composition Audio). A sample takes the gain set
/// from the latest instant at or before the one it was captured at, 0 when none was set (the G6 entry), and may pass
/// only once the caller has confirmed the gain through its instant. Not thread-safe: <see cref="AudioRouter"/> guards it.
/// </summary>
internal sealed class MicrophoneGain
{
    private readonly List<(Instant From, double Gain)> timeline = [];
    private Instant? confirmedThrough;

    /// <summary>
    /// Samples captured before this instant never pass: once the gain has become 0, what had not been handed to the
    /// endpoint by then is dropped, those captured just before it and still on their way included (G6, the G6 entry).
    /// </summary>
    public Instant? DroppedBefore { get; private set; }

    /// <summary>Sets the gain from an instant, replacing whatever was set from that instant or later.</summary>
    public void Set(double gain, Instant from)
    {
        timeline.RemoveAll(entry => entry.From >= from);
        timeline.Add((from, gain));
        if (gain == 0)
        {
            DroppedBefore = DroppedBefore is { } dropped ? Instant.Max(dropped, from) : from;
        }
    }

    public void Confirm(Instant through) =>
        confirmedThrough = confirmedThrough is { } confirmed ? Instant.Max(confirmed, through) : through;

    public Instant? ConfirmedThrough => confirmedThrough;

    public bool IsConfirmed(Instant captured) => confirmedThrough is { } confirmed && captured <= confirmed;

    /// <summary>The gain a sample captured at <paramref name="captured"/> takes; 0 for one that must never pass.</summary>
    public double GainAt(Instant captured)
    {
        if (DroppedBefore is { } dropped && captured < dropped)
        {
            return 0;
        }

        for (var index = timeline.Count - 1; index >= 0; index--)
        {
            if (timeline[index].From <= captured)
            {
                return timeline[index].Gain;
            }
        }

        return 0;
    }

    /// <summary>Forgets the entries no sample captured at or after <paramref name="oldest"/> can take.</summary>
    public void ForgetBefore(Instant oldest)
    {
        var governing = timeline.FindLastIndex(entry => entry.From <= oldest);
        if (governing > 0)
        {
            timeline.RemoveRange(0, governing);
        }
    }
}
