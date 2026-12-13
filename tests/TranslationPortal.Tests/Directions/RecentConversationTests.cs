using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Directions;

public sealed class RecentConversationTests
{
    [Fact]
    public void A_stale_generation_cannot_read_turns_from_the_new_one()
    {
        // The outgoing queue is serial today. The shared memory must also isolate readers when both directions can produce turns.
        var conversation = new RecentConversation();
        var stale = conversation.Generation;
        conversation.StartGeneration();

        var turn = new ConversationTurn(Direction.Outgoing, "new source", "new translation");
        conversation.Add(conversation.Generation, turn);

        Assert.Equal([turn], conversation.Snapshot(conversation.Generation));
        Assert.Empty(conversation.Snapshot(stale));
    }

    [Fact]
    public void Requested_lengths_admit_zero_and_twenty_and_refuse_values_outside_that_range()
    {
        var conversation = new RecentConversation();
        var generation = conversation.Generation;
        conversation.SetLength(20);
        var turns = Enumerable.Range(1, 21)
            .Select(number => new ConversationTurn(Direction.Outgoing, $"Source {number}", $"Translation {number}"))
            .ToArray();
        foreach (var turn in turns)
        {
            conversation.Add(generation, turn);
        }

        var issued = conversation.Snapshot(generation);
        Assert.Equal(turns[1..], issued);
        Assert.Throws<ArgumentOutOfRangeException>(() => conversation.SetLength(21));
        Assert.Throws<ArgumentOutOfRangeException>(() => conversation.SetLength(-1));
        Assert.Equal(turns[1..], conversation.Snapshot(generation));

        conversation.SetLength(0);
        Assert.Empty(conversation.Snapshot(generation));
        conversation.Add(generation, turns[0]);
        Assert.Empty(conversation.Snapshot(generation));
        Assert.Equal(turns[1..], issued);
    }

    [Fact]
    public void A_turn_alone_over_the_budget_is_told_though_the_count_stays_zero()
    {
        var conversation = new RecentConversation();
        var generation = conversation.Generation;

        conversation.Add(generation, Turn(new string('a', 4000), "b"));

        Assert.Equal(0, conversation.Count);
        Assert.Equal(ConversationCapEviction.LatestTooLong, conversation.CapEviction);
    }

    [Fact]
    public void The_budget_dropping_older_turns_at_the_same_count_is_told()
    {
        var conversation = new RecentConversation();
        var generation = conversation.Generation;
        conversation.Add(generation, Turn(new string('a', 3000), null));

        conversation.Add(generation, Turn(new string('b', 1500), null));

        Assert.Equal(1, conversation.Count);
        Assert.Equal(ConversationCapEviction.OldestDropped, conversation.CapEviction);
    }

    [Fact]
    public void A_translated_text_pushing_past_the_budget_is_told()
    {
        var conversation = new RecentConversation();
        var generation = conversation.Generation;
        conversation.Add(generation, Turn(new string('a', 2000), null), entryNumber: 1);
        conversation.Add(generation, Turn(new string('b', 1950), null), entryNumber: 2);
        Assert.Equal(ConversationCapEviction.None, conversation.CapEviction);

        conversation.UpdateTranslatedText(generation, 2, new string('c', 100));

        Assert.Equal(1, conversation.Count);
        Assert.Equal(ConversationCapEviction.OldestDropped, conversation.CapEviction);
    }

    [Fact]
    public void The_length_alone_dropping_the_oldest_turn_is_no_budget_eviction()
    {
        var conversation = new RecentConversation();
        var generation = conversation.Generation;
        conversation.SetLength(1);
        conversation.Add(generation, Turn(new string('a', 3000), null));

        // The length drops the 3,000-unit turn first, so the budget never needs to.
        conversation.Add(generation, Turn(new string('b', 1500), null));

        Assert.Equal(1, conversation.Count);
        Assert.Equal(ConversationCapEviction.None, conversation.CapEviction);
    }

    [Fact]
    public void A_told_eviction_clears_on_emptying_on_a_new_length_and_once_the_length_alone_trims()
    {
        var conversation = new RecentConversation();
        conversation.Add(conversation.Generation, Turn(new string('a', 4001), null));
        Assert.Equal(ConversationCapEviction.LatestTooLong, conversation.CapEviction);
        conversation.StartGeneration();
        Assert.Equal(ConversationCapEviction.None, conversation.CapEviction);

        conversation.Add(conversation.Generation, Turn(new string('a', 4001), null));
        conversation.SetLength(4);
        Assert.Equal(ConversationCapEviction.None, conversation.CapEviction);

        var generation = conversation.Generation;
        conversation.SetLength(2);
        conversation.Add(generation, Turn(new string('a', 3000), null));
        conversation.Add(generation, Turn(new string('b', 1500), null));
        Assert.Equal(ConversationCapEviction.OldestDropped, conversation.CapEviction);
        conversation.Add(generation, Turn("short", null));
        Assert.Equal(ConversationCapEviction.OldestDropped, conversation.CapEviction);
        conversation.Add(generation, Turn("shorter", null));
        Assert.Equal(2, conversation.Count);
        Assert.Equal(ConversationCapEviction.None, conversation.CapEviction);
    }

    private static ConversationTurn Turn(string recognized, string? translated) => new(Direction.Outgoing, recognized, translated);
}
