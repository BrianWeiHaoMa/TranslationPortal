using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>Eligible turns for this run, written only by Directions on its own thread.</summary>
internal sealed class RecentConversation
{
    private const int MaxTextLength = 4000;
    private readonly List<RetainedTurn> turns = [];
    private int length = SettingsRules.DefaultRecentConversationLength;
    private long textLength;

    public long Generation { get; private set; }
    public int Count => turns.Count;

    /// <summary>Advances the generation and empties the turns; true when there were turns to empty.</summary>
    public bool StartGeneration()
    {
        var held = turns.Count > 0;
        Generation++;
        Empty();
        return held;
    }

    public void Empty()
    {
        turns.Clear();
        textLength = 0;
    }

    public void SetLength(int newLength)
    {
        if (!SettingsRules.IsRecentConversationLengthValid(newLength))
        {
            throw new ArgumentOutOfRangeException(nameof(newLength));
        }

        length = newLength;
        Trim();
    }

    public IReadOnlyList<ConversationTurn> Snapshot(long generation) =>
        generation == Generation ? turns.Select(retained => retained.Turn).ToArray() : [];

    public void Add(long generation, ConversationTurn turn, int? entryNumber = null)
    {
        if (generation != Generation)
        {
            return;
        }

        var retained = new RetainedTurn(entryNumber, turn);
        if (entryNumber is { } number)
        {
            // Keep turns in utterance-start order so an earlier delayed utterance never evicts a newer one (G24).
            var index = turns.Count;
            while (index > 0 && turns[index - 1].EntryNumber is { } prior && prior > number)
            {
                index--;
            }

            turns.Insert(index, retained);
        }
        else
        {
            turns.Add(retained);
        }

        textLength += TextLength(turn);
        Trim();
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

        var existing = turns[index].Turn;
        var updated = existing with { TranslatedText = translatedText };
        turns[index] = new RetainedTurn(entryNumber, updated);
        textLength += TextLength(updated) - TextLength(existing);
        Trim();
    }

    private void Trim()
    {
        while (turns.Count > length || textLength > MaxTextLength)
        {
            textLength -= TextLength(turns[0].Turn);
            turns.RemoveAt(0);
        }
    }

    // String.Length counts UTF-16 code units. Keep only a suffix of whole turns, even if the newest alone exceeds the budget.
    private static long TextLength(ConversationTurn turn) =>
        (long)turn.RecognizedText.Length + (turn.TranslatedText?.Length ?? 0);

    private readonly record struct RetainedTurn(int? EntryNumber, ConversationTurn Turn);
}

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

        EmptyConversationFromWindow();
        Publish();
        return new(true, "Conversation memory cleared.");
    }

    // The main window's one emptying, by its own control or with a transcript clear (G24).
    private void EmptyConversationFromWindow() => conversation.Empty();
}
