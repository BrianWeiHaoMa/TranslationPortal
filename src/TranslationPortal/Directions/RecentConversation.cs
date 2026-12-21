using TranslationPortal.Clock;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>Why the 4,000-character budget (P7) last let turns go, beyond what the length alone would have dropped.</summary>
internal enum ConversationCapEviction
{
    None,

    /// <summary>Older turns went so the rest fit; some remain.</summary>
    OldestDropped,

    /// <summary>The newest turn alone was over the budget, so nothing could stay.</summary>
    LatestTooLong,
}

/// <summary>Eligible turns for this run, written only by Directions on its own thread.</summary>
internal sealed class RecentConversation
{
    public const int MaxTextLength = 4000;
    private readonly List<RetainedConversationTurn> turns = [];
    private int length = SettingsRules.DefaultRecentConversationLength;
    private long textLength;

    public long Generation { get; private set; }
    public int Length => length;
    public int Count => turns.Count;

    /// <summary>Rises with every change to the turns held, their text, or the generation, so the window can follow them.</summary>
    public long Revision { get; private set; }

    /// <summary>The turns held, oldest first, each with the languages its utterance was stamped with.</summary>
    public IReadOnlyList<RetainedConversationTurn> Retained => turns;

    /// <summary>Set when the text budget, not the length, last let turns go; cleared once the length alone governs again.</summary>
    public ConversationCapEviction CapEviction { get; private set; }

    /// <summary>Advances the generation and empties the turns; true when there were turns to empty.</summary>
    public bool StartGeneration()
    {
        var held = turns.Count > 0;
        Generation++;
        Empty();
        return held;
    }

    private void Empty()
    {
        Revision++;
        turns.Clear();
        textLength = 0;
        CapEviction = ConversationCapEviction.None;
    }

    public void SetLength(int newLength)
    {
        if (!SettingsRules.IsRecentConversationLengthValid(newLength))
        {
            throw new ArgumentOutOfRangeException(nameof(newLength));
        }

        length = newLength;
        // The held text is already within the budget, so whatever a new length drops is the user's own choice (P7).
        Trim();
        CapEviction = ConversationCapEviction.None;
    }

    public IReadOnlyList<ConversationTurn> Snapshot(long generation) =>
        generation == Generation ? turns.Select(retained => retained.Turn).ToArray() : [];

    /// <summary>
    /// Admits entry <paramref name="entryNumber"/>'s turn with the languages its stamp gave it, never the governing profile's
    /// later ones (G16, G24).
    /// </summary>
    public void Add(long generation, int entryNumber, Language recognizedLanguage, Language translatedLanguage, ConversationTurn turn)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(entryNumber);
        if (generation != Generation)
        {
            return;
        }

        Revision++;
        // Keep turns in utterance-start order so an earlier delayed utterance never evicts a newer one (G24).
        var index = turns.Count;
        while (index > 0 && turns[index - 1].EntryNumber > entryNumber)
        {
            index--;
        }

        turns.Insert(index, new RetainedConversationTurn(entryNumber, recognizedLanguage, translatedLanguage, turn));

        textLength += TextLength(turn);
        var countTrimmed = turns.Count > length;
        if (Trim() is { } cap)
        {
            CapEviction = cap;
        }
        else if (countTrimmed)
        {
            // The length alone made room, so memory is full by count and an earlier budget eviction no longer explains it.
            CapEviction = ConversationCapEviction.None;
        }
    }

    /// <summary>Updates a retained incoming turn's translated text in place without duplicating or resurrecting it (G24).</summary>
    public void UpdateTranslatedText(long generation, int entryNumber, string translatedText)
    {
        if (generation != Generation)
        {
            return;
        }

        var index = turns.FindIndex(retained => retained.EntryNumber == entryNumber);
        if (index < 0)
        {
            return;
        }

        Revision++;
        var existing = turns[index].Turn;
        var updated = existing with { TranslatedText = translatedText };
        turns[index] = turns[index] with { Turn = updated };
        textLength += TextLength(updated) - TextLength(existing);
        if (Trim() is { } cap)
        {
            CapEviction = cap;
        }
    }

    /// <summary>
    /// The user removes entry <paramref name="entryNumber"/>'s turn (G24): only that turn goes, its text leaves the budget,
    /// and nothing dropped before returns. False when no turn of that entry is held, as after it rolled out or was forgotten.
    /// A forgotten incoming turn stays out: <see cref="UpdateTranslatedText"/> only updates a turn still held.
    /// </summary>
    public bool Forget(int entryNumber)
    {
        var index = turns.FindIndex(retained => retained.EntryNumber == entryNumber);
        if (index < 0)
        {
            return false;
        }

        Revision++;
        textLength -= TextLength(turns[index].Turn);
        turns.RemoveAt(index);
        // Memory is now smaller by the user's own act, which a budget eviction no longer explains.
        CapEviction = ConversationCapEviction.None;
        return true;
    }

    // The length first, then the budget: a turn the length would drop anyway is never the budget's eviction (P7).
    private ConversationCapEviction? Trim()
    {
        while (turns.Count > length)
        {
            DropOldest();
        }

        if (textLength <= MaxTextLength)
        {
            return null;
        }

        while (textLength > MaxTextLength)
        {
            DropOldest();
        }

        return turns.Count == 0 ? ConversationCapEviction.LatestTooLong : ConversationCapEviction.OldestDropped;
    }

    private void DropOldest()
    {
        Revision++;
        textLength -= TextLength(turns[0].Turn);
        turns.RemoveAt(0);
    }

    // String.Length counts UTF-16 code units. Keep only a suffix of whole turns, even if the newest alone exceeds the budget.
    private static long TextLength(ConversationTurn turn) =>
        (long)turn.RecognizedText.Length + (turn.TranslatedText?.Length ?? 0);
}

/// <summary>
/// One turn the recent conversation holds: its transcript entry's number, the languages its utterance was stamped with
/// (G16), and the turn an engine is given (G24).
/// </summary>
public sealed record RetainedConversationTurn(int EntryNumber, Language RecognizedLanguage, Language TranslatedLanguage, ConversationTurn Turn);

public sealed partial class DirectionsPart
{
    private readonly RecentConversation conversation = new();

    private void TakeConversationSettings(SettingsDocument? before, SettingsDocument handed)
    {
        // A save of the same profile changes its stamp and preserves the current conversation; changing which profile
        // governs either direction empties it and advances the generation (G24).
        if (before?.GoverningProfileId(Direction.Outgoing) != handed.GoverningProfileId(Direction.Outgoing)
            || before?.GoverningProfileId(Direction.Incoming) != handed.GoverningProfileId(Direction.Incoming))
        {
            StartConversationGeneration(new ConversationSelection(ConversationEmptying.Profile, null,
                handed.GoverningProfileId(Direction.Outgoing), handed.GoverningProfileId(Direction.Incoming)));
        }

        if (before?.RecentConversationLength != handed.RecentConversationLength)
        {
            conversation.SetLength(handed.RecentConversationLength);
        }
    }

    // Only a selection says so: the Empty control answers for itself, and a length of zero or an empty conversation changes nothing worth saying.
    private void StartConversationGeneration(ConversationSelection selection)
    {
        if (conversation.StartGeneration())
        {
            listener.ConversationEmptied(selection);
        }
    }

    private IntentAnswer EmptyConversation(Intent intent)
    {
        if (intent.Arguments is not { Count: 0 })
        {
            return IntentAnswer.No("Clearing conversation memory takes no arguments.");
        }

        EmptyConversationAt(clock.Now);
        Publish();
        return new(true, "Conversation memory cleared.");
    }

    // The one emptying by the user, by the main window's control, with a transcript clear, or by the clear-memory hotkey
    // at its press's instant. It raises the generation even when nothing is held, so an utterance already begun never
    // enters what follows, and restamps the running routes at that instant, so speech begun after it does (G24).
    private void EmptyConversationAt(Instant at)
    {
        conversation.StartGeneration();
        RememberOutgoingStamp(at);
        RememberIncomingStamp(at);
    }

    // The clear-memory hotkey's emptying: the window's own, at any time and whatever is held, answered by the eighth
    // sound so it is heard without a look at the window; the window's control plays none (G11, G24, G30).
    private void EmptyConversationByHotkey(Instant at)
    {
        EmptyConversationAt(at);
        Publish();
        PlayConversationEmptiedSound();
    }

    private RecentConversationView RecentConversationState() => new(
        document?.RecentConversationLength ?? SettingsRules.DefaultRecentConversationLength, conversation.Count,
        conversation.CapEviction, ConversationCanEmpty());

    /// <summary>
    /// Whether the main window's control would change anything: turns held, a budget eviction told, or an utterance of the
    /// current generation that could still enter (G24).
    /// </summary>
    private bool ConversationCanEmpty() =>
        conversation.Count > 0 || conversation.CapEviction != ConversationCapEviction.None
        || outgoing.MayEnterConversation(conversation.Generation) || incoming.MayEnterConversation(conversation.Generation);
}
