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
        conversation.Add(gen, new ConversationTurn(Direction.Incoming, "newer incoming", null), entryNumber: 2);
        conversation.Add(gen, new ConversationTurn(Direction.Outgoing, "older outgoing", "older en"), entryNumber: 1);

        Assert.Equal([new ConversationTurn(Direction.Incoming, "newer incoming", null)], conversation.Snapshot(gen));

        // P7 4000-char cap trims oldest turns when UpdateTranslatedText pushes total text over 4000 UTF-16 code units.
        conversation.Empty();
        conversation.SetLength(8);
        var filler = new string('a', 2000);
        conversation.Add(gen, new ConversationTurn(Direction.Outgoing, filler, null), entryNumber: 3);
        conversation.Add(gen, new ConversationTurn(Direction.Incoming, new string('b', 1950), null), entryNumber: 4);
        Assert.Equal(2, conversation.Snapshot(gen).Count);

        conversation.UpdateTranslatedText(gen, 4, new string('c', 100));
        var afterTrim = conversation.Snapshot(gen);
        Assert.Single(afterTrim);
        Assert.Equal(Direction.Incoming, afterTrim[0].Direction);
        Assert.Equal(100, afterTrim[0].TranslatedText!.Length);
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
