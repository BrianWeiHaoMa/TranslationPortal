using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// What an utterance is stamped with when it begins (the stamp entry, G1, G16): the selected engine, the profile
/// governing its direction as it then stands, the voice for the call's language, the conversation generation, any
/// applicable preparation failure, the outgoing lag limit then saved, null for none (G27), and its direction's voice
/// speed then saved (G7, G13). Every step uses the stamp, never the current selection.
/// </summary>
internal sealed record UtteranceStamp(
    IEngine Engine, Profile Profile, string Voice, FailedPreparation? Preparation, long ConversationGeneration, TimeSpan? LagLimit,
    VoiceSpeed Speed)
{
    /// <summary>
    /// The stamp of an utterance beginning now: the voice chosen for the call's language when the engine offers it,
    /// and otherwise the engine's default (G7: from those the engine offers).
    /// </summary>
    public static UtteranceStamp Take(
        SettingsDocument document, IEngine engine, Profile profile, FailedPreparation? preparation, long conversationGeneration)
    {
        var voice = VoiceInUse(document, engine, profile.CallLanguage);
        var lagLimit = document.OutgoingLagLimitMilliseconds is { } milliseconds ? TimeSpan.FromMilliseconds(milliseconds) : (TimeSpan?)null;
        return new UtteranceStamp(engine, profile, voice, preparation, conversationGeneration, lagLimit, document.OutgoingVoiceSpeed);
    }

    /// <summary>The voice chosen for <paramref name="language"/> when <paramref name="engine"/> offers it, and otherwise the engine's default.</summary>
    public static string VoiceInUse(SettingsDocument document, IEngine engine, Language language) =>
        document.VoiceFor(engine.Name, language) is { } chosen && engine.Voices(language).Contains(chosen)
            ? chosen
            : engine.DefaultVoice(language);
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
    private SpeechEnded? detection;

    /// <summary>Its transcript entry's number, which the transcript keeps for the run.</summary>
    public int Number { get; } = number;

    public Instant Begun { get; } = begun;

    /// <summary>Where its samples stop: the release, never before what was already confirmed, or the detected end.</summary>
    public Instant? End { get; private set; }

    /// <summary>
    /// The instant it ended: the release as its key reported it, or the detected end. The delay and the lag limit
    /// measure from it (the G15/G27 entry), even when its samples stop later.
    /// </summary>
    public Instant? Ended { get; private set; }

    /// <summary>
    /// The latest instant its first sample may begin to play on the virtual microphone: its end plus its stamped lag
    /// limit; null for none, before it ends, and for a test, which G27 does not reach (G29).
    /// </summary>
    public Instant? LatestStart => !IsTest && Ended is { } ended && Stamp.LagLimit is { } limit ? ended + limit : null;

    public UtteranceStamp Stamp { get; } = stamp;

    public bool IsTest { get; } = isTest;

    public VolumeMatchLevel? MicrophoneLevel { get; private set; }

    public bool Detected { get; } = detected;

    /// <summary>A line the user typed: its submitted text stands as its recognized text, with no samples (G7).</summary>
    public bool Typed { get; private set; }

    public UtterancePhase Phase { get; set; } = UtterancePhase.Capturing;

    /// <summary>Monotonic sequence assigned on Directions' thread when capture completes (<see cref="UtterancePhase.Captured"/>).</summary>
    public long CaptureCompletedOrder { get; set; }

    /// <summary>Abandons its steps: an abandoned step's result is discarded (Composition Engines).</summary>
    public CancellationTokenSource Abandon { get; } = new();

    public SynthesizedClip? Clip { get; set; }

    public UtteranceTimings Timings { get; } = new();

    /// <summary>The revision of its entry that first carried the translated text, once published (the G18 entry).</summary>
    public int? TextRevision { get; set; }

    /// <summary>Whether the page has acknowledged a revision of its entry carrying the translated text (the G18 entry).</summary>
    public bool Acknowledged { get; set; }

    /// <summary>
    /// Ends the hold, released at <paramref name="released"/>, with its samples up to <paramref name="end"/>. When the
    /// block covering it was already handled, through <paramref name="capturedThrough"/>, every sample is here.
    /// </summary>
    public void Release(Instant released, Instant end, Instant? capturedThrough)
    {
        Ended = released;
        End = end;
        if (capturedThrough is { } through && through >= end)
        {
            Phase = UtterancePhase.Captured;
        }
    }

    /// <summary>A typed line submitted at <paramref name="at"/>: it begins and ends there, its steps ready to begin.</summary>
    public void Submit(Instant at)
    {
        Typed = true;
        End = at;
        Ended = at;
        heldSamples = null;
        Phase = UtterancePhase.Captured;
    }

    public void CompleteDetection(SpeechEnded end)
    {
        End = end.At;
        Ended = end.At;
        detection = end;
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

    /// <summary>
    /// Hands over every sample for recognition, a detected utterance's after the sound right before it; the utterance keeps
    /// none afterwards.
    /// </summary>
    public float[] TakeSamples()
    {
        var all = detection?.Samples ?? heldSamples!.ToArray();
        if (IsTest)
        {
            MicrophoneLevel = VolumeMatchLevel.Measure(all, CapturedBlock.SampleRate);
        }

        var before = detection?.Before ?? [];
        detection = null;
        heldSamples = null;
        return before.Length == 0 ? all : [.. before, .. all];
    }
}
