using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>An utterance's outcome once it has one (G18); one that only waits has none.</summary>
public enum UtteranceOutcome
{
    /// <summary>Discarded before any of it was voiced (G12).</summary>
    NotVoiced,

    /// <summary>A step failed: it is not voiced and not retried (G19).</summary>
    Failed,
}

/// <summary>
/// One utterance's transcript entry, whole, as the window is sent it (G18, Composition Window): its number for the run,
/// its revision (a later revision of the same number replaces the earlier), its direction, the recognized and translated
/// text as far as the engine produced them, its outcome once it has one, and, when a step failed, the engine's failure.
/// </summary>
public sealed record TranscriptEntry(
    int Number,
    int Revision,
    Direction Direction,
    string? RecognizedText,
    string? TranslatedText,
    UtteranceOutcome? Outcome,
    StepFailure? Failure);

/// <summary>
/// The transcript of the current run, Directions' own state (the G18 entry): every entry's latest revision, numbered
/// in the order the utterances began. Each revision is published whole as it is made. Directions' thread only (R1).
/// </summary>
internal sealed class Transcript(IDirectionsListener listener)
{
    // Kept whole for the run, so the window can be sent every entry again once it recovers (the G18 entry).
    private readonly List<TranscriptEntry> entries = [];

    /// <summary>A new entry for an utterance just begun, with the next number and nothing else yet.</summary>
    public TranscriptEntry Open(Direction direction)
    {
        var entry = new TranscriptEntry(entries.Count + 1, 1, direction, null, null, null, null);
        entries.Add(entry);
        listener.EntryChanged(entry);
        return entry;
    }

    /// <summary>The next revision of entry <paramref name="number"/>: <paramref name="change"/> applied to its latest.</summary>
    public TranscriptEntry Revise(int number, Func<TranscriptEntry, TranscriptEntry> change)
    {
        var latest = entries[number - 1];
        var revised = change(latest) with { Number = number, Revision = latest.Revision + 1 };
        entries[number - 1] = revised;
        listener.EntryChanged(revised);
        return revised;
    }
}
