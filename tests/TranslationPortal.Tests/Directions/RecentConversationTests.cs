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
}
