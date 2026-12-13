using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Directions;

public sealed class TranscriptClearTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void Clearing_removes_finished_entries_and_an_utterance_in_progress_still_finishes_on_screen()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        VoiceHold(rig, "一つ目", "First", 1);
        rig.Hold();
        rig.EndRecognize("二つ目");
        rig.FailStep<TranslateGiven>(FailureCause.EngineError, "The engine could not translate this.");
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(2).Outcome);
        rig.Hold();
        rig.EndRecognize("三つ目");
        Assert.Null(rig.Entry(3).Outcome);

        Assert.True(Clear(rig).Accepted);

        Assert.Equal([[1, 2]], rig.Cleared);
        rig.EndTranslate("Third");
        rig.EndSynthesize();
        rig.Advance(Second);
        var third = rig.Entry(3);
        Assert.Equal((UtteranceOutcome.Voiced, "Third"), (third.Outcome, third.TranslatedText));
        Assert.NotEmpty(rig.ClipFrames());

        VoiceHold(rig, "四つ目", "Fourth", 4);
        var beforeReload = rig.Entries.Count;
        rig.Directions.HandPageLoaded(1);
        rig.Settle();
        Assert.Equal([3, 4], rig.Entries.Skip(beforeReload).Select(entry => entry.Number));
    }

    [Fact]
    public void Cut_short_and_not_voiced_entries_leave_and_later_numbers_go_on_past_them()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Hold();
        rig.Hold();
        rig.EndRecognize("一つ目");
        rig.EndTranslate("First");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.2f, 2 * Second));
        rig.EndRecognize("二つ目");
        rig.EndTranslate("Second");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.6f, 0.5 * Second));
        rig.Acknowledge(1);
        rig.Advance(0.3 * Second);
        rig.Cancel();
        rig.Advance(2 * Second);
        Assert.Equal((UtteranceOutcome.CutShort, UtteranceOutcome.NotVoiced), (rig.Entry(1).Outcome, rig.Entry(2).Outcome));

        Assert.True(Clear(rig).Accepted);

        Assert.Equal([[1, 2]], rig.Cleared);
        rig.Hold();
        Assert.Equal(3, rig.Entries[^1].Number);
        var beforeReload = rig.Entries.Count;
        rig.Directions.HandPageLoaded(1);
        rig.Settle();
        Assert.Equal([3], rig.Entries.Skip(beforeReload).Select(entry => entry.Number));
    }

    [Fact]
    public void A_heard_entry_leaves_and_a_clear_with_nothing_finished_sends_nothing()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.EndRecognize("Still looking");
        rig.Settle();
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(1).Outcome);

        Assert.True(Clear(rig).Accepted);
        Assert.True(Clear(rig).Accepted);

        Assert.Equal([[1]], rig.Cleared);
    }

    [Fact]
    public void The_recent_conversation_keeps_cleared_turns_unless_the_same_clear_empties_it()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        VoiceHold(rig, "一つ目", "First", 1);

        Assert.True(Clear(rig).Accepted);

        Assert.Equal(1, rig.View.RecentConversation.Count);
        rig.Hold();
        rig.EndRecognize("二つ目");
        Assert.Equal([new ConversationTurn(Direction.Outgoing, "一つ目", "First")], rig.EndTranslate("Second").Conversation);
        rig.EndSynthesize();
        rig.Advance(Second);
        Assert.Equal(2, rig.View.RecentConversation.Count);

        var answer = Clear(rig, new() { ["emptyConversation"] = "true" });

        Assert.Equal((true, "Transcript and conversation memory cleared."), (answer.Accepted, answer.Reason));
        Assert.Equal([[1], [2]], rig.Cleared);
        Assert.Equal(0, rig.View.RecentConversation.Count);
        rig.Hold();
        rig.EndRecognize("三つ目");
        Assert.Empty(rig.EndTranslate("Third").Conversation);
    }

    [Theory]
    [InlineData("other", "true")]
    [InlineData("emptyConversation", "false")]
    [InlineData("emptyConversation", "")]
    public void A_clear_with_any_other_argument_is_refused_and_removes_nothing(string name, string value)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        StartTranslating(rig);
        VoiceHold(rig, "一つ目", "First", 1);

        Assert.False(Clear(rig, new() { [name] = value }).Accepted);
        Assert.False(Clear(rig, new() { ["emptyConversation"] = "true", [name + "-extra"] = value }).Accepted);

        Assert.Empty(rig.Cleared);
        Assert.Equal(1, rig.View.RecentConversation.Count);
        var beforeReload = rig.Entries.Count;
        rig.Directions.HandPageLoaded(1);
        rig.Settle();
        Assert.Equal([1], rig.Entries.Skip(beforeReload).Select(entry => entry.Number));
    }

    [Fact]
    public void The_page_is_told_the_numbers_only()
    {
        var message = JsonNode.Parse(TranscriptClearMessages.Cleared([1, 3]))!.AsObject();

        Assert.Equal(["removed", "type"], message.Select(pair => pair.Key).Order());
        Assert.Equal("transcript-cleared", (string)message["type"]!);
        Assert.Equal([1, 3], message["removed"]!.AsArray().Select(number => (int)number!));
    }

    private static IntentAnswer Clear(DirectionsRig rig, Dictionary<string, string>? arguments = null) =>
        rig.Ask(new Intent(Intent.ClearTranscriptName, arguments ?? []));

    private static void StartTranslating(DirectionsRig rig)
    {
        rig.MakeEverythingPresent(DirectionsRig.Mono16k).Sound = _ => 0.125f;
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
    }

    private static void VoiceHold(DirectionsRig rig, string recognized, string translated, int number)
    {
        rig.Hold();
        rig.EndRecognize(recognized);
        rig.EndTranslate(translated);
        rig.EndSynthesize();
        rig.Advance(TimeSpan.FromMilliseconds(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(number).Outcome);
    }
}
