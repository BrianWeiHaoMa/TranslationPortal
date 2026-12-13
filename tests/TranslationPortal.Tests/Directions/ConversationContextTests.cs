using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class ConversationContextTests
{
    [Fact]
    public void Remembered_languages_survive_editing_the_profile_and_clearing_the_transcript()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var turn = Outgoing("first source", "first translation");
        Voice(rig, turn, 1);
        var original = rig.Contexts[^1];
        var expected = new RetainedConversationTurn(1, Language.Japanese, Language.English, turn);
        Assert.Equal(expected, Assert.Single(original.Items));

        var profile = rig.Settings.Current.SelectedProfile!;
        Assert.True(rig.Settings.EditProfile(profile.Id, profile.Name, Language.English, Language.MandarinChinese, profile.Context).IsSaved);
        rig.Settle();
        Assert.Equal(expected, Assert.Single(rig.Contexts[^1].Items));
        ClearTranscript(rig, 1);
        Assert.Equal(expected, Assert.Single(rig.Contexts[^1].Items));

        var next = Outgoing("new source", "new translation");
        Assert.Equal([turn], Voice(rig, next, 2).Conversation);
        Assert.Equal([expected, new RetainedConversationTurn(2, Language.English, Language.MandarinChinese, next)], rig.Contexts[^1].Items);
    }

    [Fact]
    public void A_full_conversation_publishes_a_new_context_when_the_oldest_turn_rolls_out()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        Assert.True(rig.Settings.SetRecentConversationLength(2).IsSaved);
        rig.Settle();
        var first = Outgoing("first", "first translation");
        var second = Outgoing("second", "second translation");
        var third = Outgoing("third", "third translation");
        Voice(rig, first, 1);
        Voice(rig, second, 2);
        var before = rig.Contexts[^1];
        var publications = rig.Contexts.Count;
        Assert.Equal([first, second], before.Items.Select(item => item.Turn));

        Voice(rig, third, 3);

        var after = Assert.Single(rig.Contexts.Skip(publications));
        Assert.True(after.Revision > before.Revision);
        Assert.Equal([2, 3], after.Items.Select(item => item.EntryNumber));
        Assert.Equal([second, third], after.Items.Select(item => item.Turn));
    }

    [Fact]
    public void A_late_incoming_translation_publishes_new_text_for_the_same_remembered_turn()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        RecognizeIncoming(rig, "incoming source");
        var before = rig.Contexts[^1];
        var recognized = new ConversationTurn(Direction.Incoming, "incoming source", null);
        var expected = new RetainedConversationTurn(1, Language.English, Language.Japanese, recognized);
        Assert.Equal(expected, Assert.Single(before.Items));
        var publications = rig.Contexts.Count;

        Assert.Empty(rig.EndTranslate("incoming translation").Conversation);

        var after = Assert.Single(rig.Contexts.Skip(publications));
        Assert.True(after.Revision > before.Revision);
        Assert.Equal(expected with { Turn = recognized with { TranslatedText = "incoming translation" } }, Assert.Single(after.Items));
        Assert.Equal(expected, Assert.Single(before.Items));
    }

    [Fact]
    public void A_reloaded_page_receives_the_current_context_without_another_utterance()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        rig.Directions.HandPageLoaded(1);
        rig.Settle();
        var turn = Outgoing("remembered source", "remembered translation");
        Voice(rig, turn, 1);
        var before = rig.Contexts[^1];
        Assert.Equal(turn, Assert.Single(before.Items).Turn);
        var publications = rig.Contexts.Count;

        rig.Directions.HandPageLoaded(2);
        rig.Settle();

        var replay = Assert.Single(rig.Contexts.Skip(publications));
        Assert.Equal(before.Revision, replay.Revision);
        Assert.Equal(before.Items.ToArray(), replay.Items);
    }

    [Fact]
    public void Forgetting_frees_both_texts_from_the_budget_without_refilling_or_changing_the_transcript()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        Voice(rig, Outgoing(new string('a', 600), new string('b', 600)), 1);
        var second = Outgoing(new string('c', 500), new string('d', 500));
        var forgotten = Outgoing(new string('e', 900), new string('f', 900));
        var fourth = Outgoing(new string('g', 400), new string('h', 400));
        Voice(rig, second, 2);
        Voice(rig, forgotten, 3);
        Voice(rig, fourth, 4);
        var before = rig.Contexts[^1];
        Assert.Equal([2, 3, 4], before.Items.Select(item => item.EntryNumber));
        Assert.Equal(ConversationCapEviction.OldestDropped, rig.View.RecentConversation.CapEviction);
        var transcript = rig.Entries.ToArray();
        var publications = rig.Contexts.Count;

        Assert.True(Forget(rig, "3").Accepted);

        var context = Assert.Single(rig.Contexts.Skip(publications));
        Assert.True(context.Revision > before.Revision);
        Assert.Equal([before.Items[0], before.Items[2]], context.Items);
        Assert.Equal(ConversationCapEviction.None, rig.View.RecentConversation.CapEviction);
        Assert.Equal(transcript, rig.Entries);
        Assert.Empty(rig.Withdrawn);
        Assert.Empty(rig.Cleared);

        // The remaining 1,800 UTF-16 code units plus this turn fill P7's budget exactly.
        var fifth = Outgoing(new string('i', 1100), new string('j', 1100));
        Assert.Equal([second, fourth], Voice(rig, fifth, 5).Conversation);
        rig.Hold();
        rig.EndRecognize("next source");
        Assert.Equal([second, fourth, fifth], rig.EndTranslate("next translation").Conversation);
    }

    [Fact]
    public void Forgetting_by_number_still_works_after_the_transcript_entry_is_cleared()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var repeated = Outgoing("same source", "same translation");
        Voice(rig, repeated, 1);
        Voice(rig, repeated, 2);
        ClearTranscript(rig, 1, 2);
        var transcript = rig.Entries.ToArray();
        var before = rig.Contexts[^1];
        Assert.Equal([1, 2], before.Items.Select(item => item.EntryNumber));

        Assert.True(Forget(rig, "1").Accepted);

        Assert.Equal(before.Items[1], Assert.Single(rig.Contexts[^1].Items));
        Assert.Equal(transcript, rig.Entries);
        Assert.Empty(rig.Withdrawn);
        Assert.Equal([1, 2], Assert.Single(rig.Cleared));
        rig.Hold();
        rig.EndRecognize("next source");
        Assert.Equal([repeated], rig.EndTranslate("next translation").Conversation);
    }

    [Fact]
    public void A_forgotten_incoming_turn_stays_out_when_its_translation_arrives()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        RecognizeIncoming(rig, "forgotten source");
        Assert.Equal(1, Assert.Single(rig.Contexts[^1].Items).EntryNumber);

        Assert.True(Forget(rig, "1").Accepted);

        Assert.Empty(rig.Contexts[^1].Items);
        var publications = rig.Contexts.Count;
        rig.EndTranslate("still voiced");
        Assert.Equal("still voiced", rig.EndSynthesize().Text);
        rig.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal("still voiced", rig.Entry(1).TranslatedText);
        Assert.Equal(publications, rig.Contexts.Count);

        rig.Hold();
        rig.EndRecognize("next source");
        Assert.Empty(rig.EndTranslate("next translation").Conversation);
    }

    [Fact]
    public void Emptying_and_selecting_another_profile_each_send_an_empty_context_and_later_turns_enter_again()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        Voice(rig, Outgoing("one", "one translation"), 1);
        var held = rig.Contexts[^1];
        Assert.Single(held.Items);

        Assert.True(rig.Ask(new Intent(Intent.EmptyConversationName, new Dictionary<string, string>())).Accepted);
        rig.Settle();
        var emptied = rig.Contexts[^1];
        Assert.Empty(emptied.Items);
        Assert.True(emptied.Revision > held.Revision);

        var two = Outgoing("two", "two translation");
        Voice(rig, two, 2);
        Assert.Equal(2, Assert.Single(rig.Contexts[^1].Items).EntryNumber);
        var created = rig.Settings.CreateProfile("Second", Language.English, Language.Japanese, "");
        Assert.True(created.IsSaved);
        var second = rig.Settings.Current.Profiles.Single(profile => profile.Name == "Second");
        Assert.True(rig.Settings.SelectProfile(second.Id).IsSaved);
        rig.Settle();
        Assert.Empty(rig.Contexts[^1].Items);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("1", true)]
    [InlineData("one", false)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("+1", false)]
    [InlineData("01", false)]
    [InlineData(" 1", false)]
    [InlineData("1 ", false)]
    public void Malformed_entry_numbers_are_refused_without_changing_conversation_or_transcript(string? number, bool extra)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        var remembered = Outgoing("remembered source", "remembered translation");
        Voice(rig, remembered, 1);
        var publications = rig.Contexts.Count;
        var transcript = rig.Entries.ToArray();
        Dictionary<string, string> arguments = number is null ? [] : new() { ["number"] = number };
        if (extra)
        {
            arguments.Add("extra", "value");
        }

        var answer = rig.Ask(new Intent("forget-conversation-entry", arguments));
        rig.Settle();

        Assert.False(answer.Accepted);
        Assert.False(string.IsNullOrWhiteSpace(answer.Reason));
        Assert.Equal(publications, rig.Contexts.Count);
        Assert.Equal(transcript, rig.Entries);
        Assert.Empty(rig.Withdrawn);
        Assert.Empty(rig.Cleared);
        rig.Hold();
        rig.EndRecognize("next source");
        Assert.Equal([remembered], rig.EndTranslate("next translation").Conversation);
    }

    [Fact]
    public void Forgetting_an_entry_that_rolled_out_is_acknowledged_without_changing_anything()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        Assert.True(rig.Settings.SetRecentConversationLength(1).IsSaved);
        rig.Settle();
        Voice(rig, Outgoing("earlier source", "earlier translation"), 1);
        var retained = Outgoing("retained source", "retained translation");
        Voice(rig, retained, 2);
        Assert.Equal(2, Assert.Single(rig.Contexts[^1].Items).EntryNumber);
        var publications = rig.Contexts.Count;
        var transcript = rig.Entries.ToArray();

        var answer = Forget(rig, "1");

        Assert.True(answer.Accepted, answer.Reason);
        Assert.False(string.IsNullOrWhiteSpace(answer.Reason));
        Assert.Equal(publications, rig.Contexts.Count);
        Assert.Equal(transcript, rig.Entries);
        Assert.Empty(rig.Withdrawn);
        Assert.Empty(rig.Cleared);
        rig.Hold();
        rig.EndRecognize("next source");
        Assert.Equal([retained], rig.EndTranslate("next translation").Conversation);
    }

    private static void StartTranslating(DirectionsRig rig)
    {
        rig.MakeEverythingPresent(DirectionsRig.Mono16k).Sound = _ => 0.125f;
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
    }

    private static void RecognizeIncoming(DirectionsRig rig, string source)
    {
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.EndRecognize(source);
    }

    private static TranslateGiven Voice(DirectionsRig rig, ConversationTurn turn, int number)
    {
        rig.Hold();
        rig.EndRecognize(turn.RecognizedText);
        var given = rig.EndTranslate(turn.TranslatedText!);
        rig.EndSynthesize();
        rig.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(number).Outcome);
        return given;
    }

    private static ConversationTurn Outgoing(string source, string translation) => new(Direction.Outgoing, source, translation);

    private static IntentAnswer Forget(DirectionsRig rig, string number)
    {
        var answer = rig.Ask(new Intent("forget-conversation-entry", new Dictionary<string, string> { ["number"] = number }));
        rig.Settle();
        return answer;
    }

    private static void ClearTranscript(DirectionsRig rig, params int[] numbers)
    {
        Assert.True(rig.Ask(new Intent(Intent.ClearTranscriptName, new Dictionary<string, string>())).Accepted);
        rig.Settle();
        Assert.Equal(numbers, Assert.Single(rig.Cleared));
    }
}
