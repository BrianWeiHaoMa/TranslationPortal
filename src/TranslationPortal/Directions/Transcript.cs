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
/// One utterance's transcript entry, whole, as the window is sent it (G18, Composition Window): its number for the run,
/// its revision (a later revision of the same number replaces the earlier), its direction, the recognized and translated
/// text as far as the engine produced them, its outcome once it has one, when a step failed the engine's failure, and,
/// once voicing starts, the delay from the utterance's end to that start (the G15/G27 entry's two instants), and the
/// language each text is in, from the profile the utterance was stamped with (G16), and the engine it was stamped with
/// (the One stamp per utterance entry), so a late failure is told against the engine that ran it, not the selection;
/// with the delay, where it went (<see cref="StepTimes"/>); and whether its sound is still being captured, which only
/// Directions knows (R1), so the window never guesses it.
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
    bool Capturing = false);

/// <summary>
/// The transcript of the current run, Directions' own state (the G18 entry): every entry's latest revision, numbered
/// in the order the utterances began. Each revision is published whole as it is made. Directions' thread only (R1).
/// </summary>
internal sealed class Transcript(IDirectionsListener listener)
{
    // Kept whole for the run, so the window can be sent every entry again once it recovers (the G18 entry).
    private readonly List<TranscriptEntry> entries = [];

    /// <summary>
    /// A new entry for an utterance just begun, with the next number and no text yet, and the languages its utterance
    /// is recognized in and translated into under its stamp (G16), and the engine it is stamped with.
    /// </summary>
    public TranscriptEntry Open(
        Direction direction, bool isTest, Language recognizedLanguage, Language translatedLanguage, EngineName engine,
        bool capturing = false)
    {
        var entry = new TranscriptEntry(entries.Count + 1, 1, direction, null, null, null, null, IsTest: isTest,
            RecognizedLanguage: recognizedLanguage, TranslatedLanguage: translatedLanguage, Engine: engine, Capturing: capturing);
        entries.Add(entry);
        listener.EntryChanged(entry, replayed: false);
        return entry;
    }

    /// <summary>The next revision of entry <paramref name="number"/>: <paramref name="change"/> applied to its latest.</summary>
    public TranscriptEntry Revise(int number, Func<TranscriptEntry, TranscriptEntry> change)
    {
        var latest = entries[number - 1];
        var revised = change(latest) with { Number = number, Revision = latest.Revision + 1 };
        // An outcome ends capture whatever ended the utterance: a discard, a failure, or its voicing.
        if (revised.Outcome is not null)
        {
            revised = revised with { Capturing = false };
        }

        entries[number - 1] = revised;
        listener.EntryChanged(revised, replayed: false);
        return revised;
    }

    /// <summary>Publishes every entry's latest revision again, in number order, for a window that lost what it showed (the G18 entry).</summary>
    public void PublishAll()
    {
        foreach (var entry in entries)
        {
            listener.EntryChanged(entry, replayed: true);
        }
    }

    /// <summary>The latest revision published of entry <paramref name="number"/>, or null when there is no such entry.</summary>
    public int? LatestRevision(int number) => number >= 1 && number <= entries.Count ? entries[number - 1].Revision : null;
}
