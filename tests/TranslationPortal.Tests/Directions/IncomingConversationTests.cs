using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Incoming recent-conversation admission on RecognizedText, in-place TranslatedText update by entry number without
/// duplication, self-exclusion, no resurrection after Empty / P7 eviction / generation advance, and start-order
/// retention across both directions (G24, P7).
/// </summary>
public sealed class IncomingConversationTests
{
    [Fact]
    public void Incoming_enters_conversation_on_recognized_text_updates_in_place_and_never_sees_itself()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);

        // Incoming #1 finishes recognize; hold its translate step.
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize("Where did Wraith go?");

        // Incoming #1's own translate request must NOT contain itself.
        var incomingTranslateStep = Assert.IsType<ScriptedStep<string>>(Assert.Single(rig.Local.Steps, s => s.Given is TranslateGiven && s.IsOpen));
        var incomingTranslate = Assert.IsType<TranslateGiven>(incomingTranslateStep.Given);
        Assert.Empty(incomingTranslate.Conversation);

        // Outgoing #2 begun while incoming #1's translate is still held ALREADY receives incoming #1's recognized text!
        rig.Hold();
        rig.EndRecognize("左の建物に入った");
        var outgoingTranslateStep = Assert.IsType<ScriptedStep<string>>(rig.Local.Steps.Last(s => s.Given is TranslateGiven && s.IsOpen));
        var outgoingTranslate = Assert.IsType<TranslateGiven>(outgoingTranslateStep.Given);
        Assert.Equal([new ConversationTurn(Direction.Incoming, "Where did Wraith go?", null)], outgoingTranslate.Conversation);

        // Now incoming #1's translate finishes: the retained turn updates in place without duplication!
        incomingTranslateStep.Succeed("レイスはどこに行った？");
        rig.Settle();
        rig.EndSynthesize();

        outgoingTranslateStep.Succeed("She went into the building on the left.");
        rig.Settle();
        rig.EndSynthesize();
        rig.Advance(Ms(600));

        // Next utterance sees incoming #1 once (updated with translated text) followed by outgoing #2.
        rig.Hold();
        rig.EndRecognize("確認");
        var thirdTranslate = rig.EndTranslate("Confirmed.");
        Assert.Equal(
            [
                new ConversationTurn(Direction.Incoming, "Where did Wraith go?", "レイスはどこに行った？"),
                new ConversationTurn(Direction.Outgoing, "左の建物に入った", "She went into the building on the left."),
            ],
            thirdTranslate.Conversation);
    }

    [Fact]
    public void Translated_text_never_resurrects_an_emptied_evicted_or_old_generation_incoming_turn()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);

        // 1. Empty before TranslatedText arrives -> never resurrects.
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize("emptied incoming");
        Assert.True(rig.Ask(new Intent(Intent.EmptyConversationName, new Dictionary<string, string>())).Accepted);
        rig.EndTranslate("空にした後");
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        rig.Hold();
        rig.EndRecognize("check after empty");
        Assert.Empty(rig.EndTranslate("check").Conversation);
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        // 2. Evicted by RecentConversationLength = 1 before TranslatedText arrives -> never resurrects.
        Assert.True(rig.Settings.SetRecentConversationLength(1).IsSaved);
        rig.Settle();
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize("soon evicted");
        var evictedTranslate = Assert.IsType<ScriptedStep<string>>(Assert.Single(rig.Local.Steps, s => s.Given is TranslateGiven && s.IsOpen));

        // Voice a newer outgoing utterance to evict it.
        rig.Hold();
        rig.EndRecognize("newer outgoing");
        var newerTranslate = Assert.IsType<ScriptedStep<string>>(rig.Local.Steps.Last(s => s.Given is TranslateGiven && s.IsOpen));
        newerTranslate.Succeed("newer english");
        rig.Settle();
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        // Now finish the evicted incoming utterance's translate: must NOT resurrect or replace the newer outgoing turn!
        evictedTranslate.Succeed("追い出された");
        rig.Settle();
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        rig.Hold();
        rig.EndRecognize("after eviction");
        Assert.Equal(
            [new ConversationTurn(Direction.Outgoing, "newer outgoing", "newer english")],
            rig.EndTranslate("after eviction en").Conversation);
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        // 3. Generation advance (separate incoming profile selected) before TranslatedText -> never resurrects.
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize("old generation");
        var created = rig.Settings.CreateProfile("Second", Language.MandarinChinese, Language.English, "ctx");
        Assert.True(created.IsSaved);
        Assert.True(rig.Settings.SelectIncomingProfile(created.ProfileId!).IsSaved);
        rig.Settle();
        rig.EndTranslate("旧世代");
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        rig.Hold();
        rig.EndRecognize("new generation check");
        Assert.Empty(rig.EndTranslate("new gen en").Conversation);
    }

    [Fact]
    public void Older_delayed_outgoing_turn_does_not_evict_newer_incoming_turn_and_P7_trims_on_update()
    {
        var conversation = new RecentConversation();
        var gen = conversation.Generation;
        conversation.SetLength(1);

        // Entry #2 (incoming) enters first, then entry #1 (older outgoing) finishes voicing later.
        conversation.Add(gen, 2, Language.Japanese, Language.English, new ConversationTurn(Direction.Incoming, "newer incoming", null));
        conversation.Add(gen, 1, Language.Japanese, Language.English, new ConversationTurn(Direction.Outgoing, "older outgoing", "older en"));

        Assert.Equal([new ConversationTurn(Direction.Incoming, "newer incoming", null)], conversation.Snapshot(gen));

        // P7 4000-char cap trims oldest turns when UpdateTranslatedText pushes total text over 4000 UTF-16 code units.
        conversation.StartGeneration();
        gen = conversation.Generation;
        conversation.SetLength(8);
        var filler = new string('a', 2000);
        conversation.Add(gen, 3, Language.Japanese, Language.English, new ConversationTurn(Direction.Outgoing, filler, null));
        conversation.Add(gen, 4, Language.Japanese, Language.English, new ConversationTurn(Direction.Incoming, new string('b', 1950), null));
        Assert.Equal(2, conversation.Snapshot(gen).Count);

        conversation.UpdateTranslatedText(gen, 4, new string('c', 100));
        var afterTrim = conversation.Snapshot(gen);
        Assert.Single(afterTrim);
        Assert.Equal(Direction.Incoming, afterTrim[0].Direction);
        Assert.Equal(100, afterTrim[0].TranslatedText!.Length);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Clearing_keeps_call_speech_already_begun_out_and_admits_the_next_on_the_running_route(bool listening, bool withTranscript)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(listening).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        if (listening)
        {
            rig.WaitForView(view => view.Incoming.ListeningActive);
        }
        else
        {
            Assert.True(rig.SwitchIncoming(true).Accepted);
        }

        rig.Settle();
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        Assert.Equal((0, true), (rig.View.RecentConversation.Count, rig.View.RecentConversation.CanEmpty));
        Assert.True(OutgoingConversationTests.EmptyFromWindow(rig, withTranscript).Accepted);
        FinishIncoming(rig, listening, "begun before", "前");
        Assert.Equal(0, rig.View.RecentConversation.Count);

        // The route kept running through the clear: what it hears next is of the new generation (G24).
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        FinishIncoming(rig, listening, "begun after", "後");
        Assert.Equal(1, rig.View.RecentConversation.Count);
        rig.Hold();
        rig.EndRecognize("outgoing reply");
        Assert.Equal(
            [new ConversationTurn(Direction.Incoming, "begun after", listening ? null : "後")],
            rig.EndTranslate("reply").Conversation);
    }

    [Fact]
    public void A_heard_turn_over_the_budget_is_published_though_nothing_else_changes()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        rig.Settle();

        // Heard turns enter on recognition alone: the count stays 0 -> 0, then 1 -> 1, and only the budget's reason changes (P7).
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize(new string('a', RecentConversation.MaxTextLength + 1));
        rig.Advance(Ms(400));
        Assert.Equal((0, ConversationCapEviction.LatestTooLong), (rig.View.RecentConversation.Count, rig.View.RecentConversation.CapEviction));

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize(new string('b', 3000));
        rig.Advance(Ms(400));
        Assert.Equal((1, ConversationCapEviction.LatestTooLong), (rig.View.RecentConversation.Count, rig.View.RecentConversation.CapEviction));

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize(new string('c', 1500));
        rig.Advance(Ms(400));
        Assert.Equal((1, ConversationCapEviction.OldestDropped), (rig.View.RecentConversation.Count, rig.View.RecentConversation.CapEviction));
    }

    private static void FinishIncoming(DirectionsRig rig, bool listening, string recognized, string translated)
    {
        rig.EndRecognize(recognized);
        if (!listening)
        {
            rig.EndTranslate(translated);
            rig.EndSynthesize();
        }

        rig.Advance(Ms(400));
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
