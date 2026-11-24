using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// What an utterance is stamped with when it begins (the stamp entry, G1, G16): the selected engine, the profile
/// governing its direction as it then stands, and the voice for the call's language. Every step uses the stamp, never
/// the current selection.
/// </summary>
internal sealed record UtteranceStamp(IEngine Engine, Profile Profile, string Voice)
{
    /// <summary>
    /// The stamp of an utterance beginning now: the voice chosen for the call's language when the engine offers it,
    /// and otherwise the engine's default (G7: from those the engine offers).
    /// </summary>
    public static UtteranceStamp Take(SettingsDocument document, IEngine engine, Profile profile)
    {
        var language = profile.CallLanguage;
        var voice = document.VoiceFor(engine.Name, language) is { } chosen && engine.Voices(language).Contains(chosen)
            ? chosen
            : engine.DefaultVoice(language);
        return new UtteranceStamp(engine, profile, voice);
    }
}

/// <summary>Where an outgoing utterance is on its way from the hold to its whole clip.</summary>
internal enum UtterancePhase
{
    /// <summary>Its hold is on, or released with samples up to the release still to arrive.</summary>
    Capturing,

    /// <summary>Every sample of its hold is here; its steps have not begun.</summary>
    Captured,

    /// <summary>Recognized, translated, and synthesized one step after the other.</summary>
    InSteps,

    /// <summary>It holds its whole clip.</summary>
    Whole,
}

/// <summary>
/// One outgoing push-to-talk utterance (G8, the G8 entry): the microphone samples whose capture instants fall from
/// <see cref="Begun"/> up to, not including, <see cref="End"/>, kept in memory with no limit on length, then its steps'
/// results. Directions' thread only (R1).
/// </summary>
internal sealed class OutgoingUtterance(int number, Instant begun, UtteranceStamp stamp)
{
    private List<float>? samples = [];

    /// <summary>Its transcript entry's number, which the transcript keeps for the run.</summary>
    public int Number { get; } = number;

    public Instant Begun { get; } = begun;

    /// <summary>The release's instant, once released; the delay and a lag limit measure from it (the G15/G27 entry).</summary>
    public Instant? End { get; private set; }

    public UtteranceStamp Stamp { get; } = stamp;

    public UtterancePhase Phase { get; set; } = UtterancePhase.Capturing;

    /// <summary>Abandons its steps: an abandoned step's result is discarded (Composition Engines).</summary>
    public CancellationTokenSource Abandon { get; } = new();

    public SynthesizedClip? Clip { get; set; }

    /// <summary>The revision of its entry that first carried the translated text, once published (the G18 entry).</summary>
    public int? TextRevision { get; set; }

    /// <summary>Whether the page has acknowledged a revision of its entry carrying the translated text (the G18 entry).</summary>
    public bool Acknowledged { get; set; }

    /// <summary>
    /// Ends the hold at <paramref name="end"/>. When the block covering it was already handled, through
    /// <paramref name="capturedThrough"/>, every sample is here.
    /// </summary>
    public void Release(Instant end, Instant? capturedThrough)
    {
        End = end;
        if (capturedThrough is { } through && through >= end)
        {
            Phase = UtterancePhase.Captured;
        }
    }

    /// <summary>
    /// Takes the samples of <paramref name="block"/> whose instants fall in the hold, a block straddling either end
    /// giving only its part inside; once the block reaches the release, every sample is here.
    /// </summary>
    public void Take(CapturedBlock block)
    {
        var from = FrameAtOrAfter(block, Begun);
        var to = End is { } end ? FrameAtOrAfter(block, end) : block.Samples.Length;
        if (to > from)
        {
            samples!.AddRange(block.Samples.AsSpan(from, to - from));
        }

        if (End is { } released && block.End >= released)
        {
            Phase = UtterancePhase.Captured;
        }
    }

    /// <summary>Hands over every sample for recognition; the utterance keeps none afterwards.</summary>
    public float[] TakeSamples()
    {
        var all = samples!.ToArray();
        samples = null;
        return all;
    }

    /// <summary>The first sample of <paramref name="block"/> captured at or after <paramref name="at"/>, or its length.</summary>
    private static int FrameAtOrAfter(CapturedBlock block, Instant at)
    {
        if (at <= block.First)
        {
            return 0;
        }

        var frame = (((at - block.First).Ticks * CapturedBlock.SampleRate) + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond;
        while (block.First.PlusFrames(frame, CapturedBlock.SampleRate) < at)
        {
            frame++;
        }

        while (frame > 0 && block.First.PlusFrames(frame - 1, CapturedBlock.SampleRate) >= at)
        {
            frame--;
        }

        return (int)Math.Min(frame, block.Samples.Length);
    }
}
