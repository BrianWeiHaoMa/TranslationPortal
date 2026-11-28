using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>Eligible turns for this run, written only by Directions on its own thread.</summary>
internal sealed class RecentConversation
{
    private const int MaxTextLength = 4000;
    private readonly List<ConversationTurn> turns = [];
    private int length = SettingsRules.DefaultRecentConversationLength;
    private long textLength;

    public long Generation { get; private set; }

    public void StartGeneration()
    {
        Generation++;
        Empty();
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
        generation == Generation ? turns.ToArray() : [];

    public void Add(long generation, ConversationTurn turn)
    {
        if (generation != Generation)
        {
            return;
        }

        turns.Add(turn);
        textLength += TextLength(turn);
        Trim();
    }

    private void Trim()
    {
        while (turns.Count > length || textLength > MaxTextLength)
        {
            textLength -= TextLength(turns[0]);
            turns.RemoveAt(0);
        }
    }

    // String.Length counts UTF-16 code units. Keep only a suffix of whole turns, even if the newest alone exceeds the budget.
    private static long TextLength(ConversationTurn turn) =>
        (long)turn.RecognizedText.Length + (turn.TranslatedText?.Length ?? 0);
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
            conversation.StartGeneration();
        }

        if (before?.RecentConversationLength != handed.RecentConversationLength)
        {
            conversation.SetLength(handed.RecentConversationLength);
        }
    }

    private IntentAnswer EmptyConversation(Intent intent)
    {
        if (intent.Arguments is not { Count: 0 })
        {
            return IntentAnswer.No("Emptying the recent conversation takes no arguments.");
        }

        conversation.Empty();
        return new(true, "Recent conversation emptied.");
    }
}
