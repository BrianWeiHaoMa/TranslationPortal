using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>An utterance's outcome once it has one (G18); one that only waits has none.</summary>
public enum UtteranceOutcome
{
    /// <summary>Its whole clip played (G7, G29).</summary>
    Voiced,

    /// <summary>Its clip was stopped, or lost with its endpoint, after it began to play (G12, G21).</summary>
    CutShort,

    /// <summary>Discarded, stopped, or lost before any of it played (G12, G21).</summary>
    NotVoiced,

    /// <summary>Recognized while listening with the incoming direction off; never voiced (G25).</summary>
    Heard,

    /// <summary>A step failed: it is not voiced and not retried (G19).</summary>
    Failed,
}

/// <summary>
/// Why an utterance was not voiced (G18), which only Directions knows (R1): a fixed word about the outcome, never
/// anything of the utterance (N3, R4).
/// </summary>
public enum NotVoicedReason
{
    /// <summary>A cancel discarded or stopped it (G12).</summary>
    Cancelled,

    /// <summary>It would have started later than its direction's lag limit allows (G15, G27).</summary>
    PastLagLimit,

    /// <summary>Its direction, or its test, ended or stopped before it was voiced (G12, G13, G21, G29).</summary>
    Ended,
}

/// <summary>
/// One utterance's transcript entry, whole, as the window is sent it (G18, Composition Window): its number for the run,
/// its revision (a later revision of the same number replaces the earlier), its direction, the recognized and translated
/// text as far as the engine produced them, its outcome once it has one, when a step failed the engine's failure, and,
/// once voicing starts, the delay from the utterance's end to that start (the G15/G27 entry's two instants), and the
/// language each text is in, from the profile the utterance was stamped with (G16), and the engine it was stamped with
/// (the One stamp per utterance entry), so a late failure is told against the engine that ran it, not the selection;
/// with the delay, where it went (<see cref="StepTimes"/>); whether its sound is still being captured, which only
/// Directions knows (R1), so the window never guesses it; and, given in the same revision as a not voiced outcome, why.
/// </summary>
public sealed record TranscriptEntry(
    int Number,
    int Revision,
    Direction Direction,
    string? RecognizedText,
    string? TranslatedText,
    UtteranceOutcome? Outcome,
    StepFailure? Failure,
    TimeSpan? Delay = null,
    bool IsTest = false,
    Language? RecognizedLanguage = null,
    Language? TranslatedLanguage = null,
    EngineName? Engine = null,
    StepTimes? Steps = null,
    bool Capturing = false,
    NotVoicedReason? WhyNotVoiced = null);

/// <summary>
/// The transcript of the current run, Directions' own state (the G18 entry): every entry's latest revision, numbered
/// in the order the utterances began. Each revision is published whole as it is made. An entry can be withdrawn, as an
/// utterance with no words, or one a cancel discards before any, leaves none (G18), and the user can clear every finished
/// entry; a number that left is never given again. Directions' thread only (R1).
/// </summary>
internal sealed class Transcript(IDirectionsListener listener)
{
    // Kept whole for the run, so the window can be sent every entry again once it recovers (the G18 entry). Found by
    // number, never by place: a withdrawn entry leaves a gap.
    private readonly SortedDictionary<int, TranscriptEntry> entries = [];
    private int lastNumber;

    /// <summary>
    /// A new entry for an utterance just begun, with the next number and no text yet, and the languages its utterance
    /// is recognized in and translated into under its stamp (G16), and the engine it is stamped with.
    /// </summary>
    public TranscriptEntry Open(
        Direction direction, bool isTest, Language recognizedLanguage, Language translatedLanguage, EngineName engine,
        bool capturing = false, string? recognizedText = null)
    {
        var entry = new TranscriptEntry(++lastNumber, 1, direction, recognizedText, null, null, null, IsTest: isTest,
            RecognizedLanguage: recognizedLanguage, TranslatedLanguage: translatedLanguage, Engine: engine, Capturing: capturing);
        entries.Add(entry.Number, entry);
        listener.EntryChanged(entry, replayed: false);
        return entry;
    }

    /// <summary>The next revision of entry <paramref name="number"/>: <paramref name="change"/> applied to its latest.</summary>
    public TranscriptEntry Revise(int number, Func<TranscriptEntry, TranscriptEntry> change)
    {
        var latest = entries[number];
        var revised = change(latest) with { Number = number, Revision = latest.Revision + 1 };
        // An outcome ends capture whatever ended the utterance: a discard, a failure, or its voicing.
        if (revised.Outcome is not null)
        {
            revised = revised with { Capturing = false };
        }

        entries[number] = revised;
        listener.EntryChanged(revised, replayed: false);
        return revised;
    }

    /// <summary>Entry <paramref name="number"/> leaves the transcript: from here on it is neither held nor sent again (G18).</summary>
    public void Withdraw(int number)
    {
        if (entries.Remove(number))
        {
            listener.EntryWithdrawn(number);
        }
    }

    /// <summary>
    /// Every entry with an outcome leaves the transcript (G18): from here on neither held nor sent again. An entry still
    /// without one stays, to be revised, acknowledged, and voiced as before; numbers go on from the last given.
    /// </summary>
    public IReadOnlyList<int> ClearFinished()
    {
        var removed = entries.Values.Where(entry => entry.Outcome is not null).Select(entry => entry.Number).ToList();
        foreach (var number in removed)
        {
            entries.Remove(number);
        }

        if (removed.Count > 0)
        {
            listener.TranscriptCleared(removed);
        }

        return removed;
    }

    /// <summary>Publishes every entry's latest revision again, in number order, for a window that lost what it showed (the G18 entry).</summary>
    public void PublishAll()
    {
        foreach (var entry in entries.Values)
        {
            listener.EntryChanged(entry, replayed: true);
        }
    }

    /// <summary>The latest revision of entry <paramref name="number"/>, or null when there is no such entry or it was withdrawn.</summary>
    public TranscriptEntry? Latest(int number) => entries.GetValueOrDefault(number);

    /// <summary>The latest revision published of entry <paramref name="number"/>, or null when there is no such entry.</summary>
    public int? LatestRevision(int number) => Latest(number)?.Revision;
}

public sealed partial class DirectionsPart
{
    private const string EmptyConversationArgument = "emptyConversation";

    // One event: the finished entries leave and, when asked, the recent conversation empties at the same instant (G18, G24).
    private IntentAnswer ClearTranscript(Intent intent)
    {
        var arguments = intent.Arguments ?? new Dictionary<string, string>();
        var alsoConversation = arguments.TryGetValue(EmptyConversationArgument, out var value);
        if (arguments.Count > (alsoConversation ? 1 : 0) || (alsoConversation && value != "true"))
        {
            return IntentAnswer.No("Clearing the transcript takes only emptyConversation, and only as \"true\".");
        }

        DropFromReplay(transcript.ClearFinished());
        if (alsoConversation)
        {
            EmptyConversationAt(clock.Now);
        }

        Publish();
        return new(true, alsoConversation ? "Transcript and conversation memory cleared." : "Transcript cleared.");
    }
}
