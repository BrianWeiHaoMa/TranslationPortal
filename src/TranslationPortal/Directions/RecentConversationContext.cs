using System.Globalization;

namespace TranslationPortal.Directions;

/// <summary>
/// The recent conversation as the window inspects it (G24): its revision and the turns it holds, oldest first, each with
/// its entry's number and the languages its utterance was stamped with. Only the page's memory holds it (N3).
/// </summary>
public sealed record ConversationContext(long Revision, IReadOnlyList<RetainedConversationTurn> Items);

public sealed partial class DirectionsPart
{
    // The revision last handed to the window, or null when a page that loaded has yet to be sent the context.
    private long? conversationContextSent;

    // The main window's two acts on the recent conversation: emptying it, and forgetting one turn by its entry's number.
    private IntentAnswer? ConversationIntent(Intent intent) => intent.Name switch
    {
        Intent.EmptyConversationName => EmptyConversation(intent),
        Intent.ForgetConversationEntryName => ForgetConversationEntry(intent),
        _ => null,
    };

    // Removes only that turn, never its transcript entry, and refills nothing from turns dropped before (G18, G24). The
    // number is the entry's run-wide one, so a turn that rolls out while the press travels is never mistaken for another.
    private IntentAnswer ForgetConversationEntry(Intent intent)
    {
        if (intent.Arguments is not { Count: 1 } arguments
            || !arguments.TryGetValue(Intent.ForgetConversationEntryNumber, out var value)
            || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || number <= 0
            || number.ToString(CultureInfo.InvariantCulture) != value)
        {
            return IntentAnswer.No("Forgetting an utterance takes only its entry's number, written as a whole number above zero.");
        }

        if (!conversation.Forget(number))
        {
            return new(true, "That utterance is no longer in conversation memory.");
        }

        Publish();
        return new(true, "Utterance forgotten. Its transcript entry stays.");
    }

    // After every event, and once for a page that loaded: the window follows each change of the turns held, even one that
    // keeps their count, as a turn replaced by another or an incoming translation arriving. A view sent in the same event
    // follows it, so the window never shows a new engine or profile beside turns its selection emptied (G24).
    private void PublishConversationContext()
    {
        if (conversationContextSent == conversation.Revision)
        {
            return;
        }

        conversationContextSent = conversation.Revision;
        listener.ConversationContextChanged(new ConversationContext(conversation.Revision, [.. conversation.Retained]));
    }
}
