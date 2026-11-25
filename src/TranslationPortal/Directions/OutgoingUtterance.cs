using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// What an utterance is stamped with when it begins (the stamp entry, G1, G16): the selected engine, the profile
/// governing its direction as it then stands, the voice for the call's language, the conversation generation, and any
/// applicable preparation failure.
/// Every step uses the stamp, never the current selection.
/// </summary>
internal sealed record UtteranceStamp(IEngine Engine, Profile Profile, string Voice, FailedPreparation? Preparation, long ConversationGeneration)
{
    /// <summary>
    /// The stamp of an utterance beginning now: the voice chosen for the call's language when the engine offers it,
    /// and otherwise the engine's default (G7: from those the engine offers).
    /// </summary>
    public static UtteranceStamp Take(
        SettingsDocument document, IEngine engine, Profile profile, FailedPreparation? preparation, long conversationGeneration)
    {
        var language = profile.CallLanguage;
        var voice = document.VoiceFor(engine.Name, language) is { } chosen && engine.Voices(language).Contains(chosen)
            ? chosen
            : engine.DefaultVoice(language);
        return new UtteranceStamp(engine, profile, voice, preparation, conversationGeneration);
    }
}

/// <summary>Where an outgoing utterance is on its way from capture to its whole clip.</summary>
internal enum UtterancePhase
{
    /// <summary>It is still being captured, or a released hold is waiting for its last samples.</summary>
    Capturing,

    /// <summary>Every sample is here; its steps have not begun.</summary>
    Captured,

    /// <summary>Recognized, translated, and synthesized one step after the other.</summary>
    InSteps,

    /// <summary>It holds its whole clip.</summary>
    Whole,
}

/// <summary>
/// One outgoing utterance: the microphone samples from <see cref="Begun"/> up to, not including, <see cref="End"/>,
/// kept in memory, then its steps' results. Directions' thread only (R1).
/// </summary>
internal sealed class OutgoingUtterance(int number, Instant begun, UtteranceStamp stamp, bool isTest, bool detected)
{
    private List<float>? heldSamples = detected ? null : [];
    private float[]? detectedSamples;

    /// <summary>Its transcript entry's number, which the transcript keeps for the run.</summary>
    public int Number { get; } = number;

    public Instant Begun { get; } = begun;

    /// <summary>The release or detected end's instant. The delay and lag limit measure from it (the G15/G27 entry).</summary>
    public Instant? End { get; private set; }

    public UtteranceStamp Stamp { get; } = stamp;

    public bool IsTest { get; } = isTest;

    public bool Detected { get; } = detected;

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

    public void CompleteDetection(SpeechEnded end)
    {
        End = end.At;
        detectedSamples = end.Samples;
        Phase = UtterancePhase.Captured;
    }

    /// <summary>
    /// Takes the samples of <paramref name="block"/> whose instants fall in the hold, a block straddling either end
    /// giving only its part inside; once the block reaches the release, every sample is here.
    /// </summary>
    public void Take(CapturedBlock block)
    {
        var from = block.First.FrameAtOrAfter(Begun, CapturedBlock.SampleRate, block.Samples.Length);
        var to = End is { } end ? block.First.FrameAtOrAfter(end, CapturedBlock.SampleRate, block.Samples.Length) : block.Samples.Length;
        if (to > from)
        {
            heldSamples!.AddRange(block.Samples.AsSpan(from, to - from));
        }

        if (End is { } released && block.End >= released)
        {
            Phase = UtterancePhase.Captured;
        }
    }

    /// <summary>Hands over every sample for recognition; the utterance keeps none afterwards.</summary>
    public float[] TakeSamples()
    {
        var all = detectedSamples ?? heldSamples!.ToArray();
        detectedSamples = null;
        heldSamples = null;
        return all;
    }
}
