using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.ConversationCallHelper;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// <see cref="IncomingUtterance.ListeningOnly"/> scheduling and deadlock-free coordination with outgoing steps (G5, G7,
/// G9, G10, G12, G13, G15, G24, G25, G27): newer background Listening chunks defer recognition while an earlier
/// outgoing utterance is in steps, keep call-app speech boundaries running normally, dispatch immediately once outgoing
/// synthesis completes (without waiting for page acknowledgment or playback) or leaves steps via failure, withdrawal,
/// skip, or cancel, never defer voiced or same-language Incoming, and never deadlock with pre-translation waits.
/// </summary>
public sealed class ListeningSchedulingTests
{
    [Fact]
    public void ListeningOnly_chunks_completing_capture_during_outgoing_steps_defer_until_synthesize_finishes_even_before_ack_or_playback()
    {
        // AcknowledgeEachEntry = false so outgoing #1 waits for page acknowledgment after Synthesize finishes.
        using var rig = new DirectionsRig { AcknowledgeEachEntry = false };
        var (app, _) = SetupListeningCall(rig, EngineName.Local);

        // Outgoing #1 completes capture first and enters InSteps (Recognize).
        rig.Hold();
        var outgoingRec = OpenRecognize(rig.Local, Language.Japanese);

        // Feed two back-to-back ListeningOnly chunks while outgoing #1 progresses through Recognize, Translate, Synthesize.
        FeedIncomingUtterance(rig, app);
        // Call-app SpeechBoundaries still cut normally (entry #2 completed capture), while Recognize stays deferred.
        Assert.False(rig.Entry(2).Capturing);
        Assert.Empty(OpenRecognizes(rig.Local, Language.English));

        outgoingRec.Succeed("行くよ");
        rig.Settle();
        Assert.Empty(OpenRecognizes(rig.Local, Language.English));

        FeedIncomingUtterance(rig, app);
        // Second chunk also cut cleanly by SpeechBoundaries while still deferred.
        Assert.False(rig.Entry(3).Capturing);
        Assert.Empty(OpenRecognizes(rig.Local, Language.English));

        rig.EndTranslate("Let's go.");
        Assert.Empty(OpenRecognizes(rig.Local, Language.English));

        // Finish outgoing #1 Synthesize WITHOUT acknowledging entry #1 (so clip playback has not started).
        rig.EndSynthesize();
        Assert.Null(rig.Entry(1).Outcome);
        Assert.Empty(rig.ClipFrames());

        // Deferred ListeningOnly #1 dispatches Recognize immediately!
        var listening1 = OpenRecognize(rig.Local, Language.English);
        listening1.Succeed("First background chunk");
        rig.Settle();
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(2).Outcome);

        // Deferred ListeningOnly #2 then dispatches and finishes cleanly too.
        var listening2 = OpenRecognize(rig.Local, Language.English);
        listening2.Succeed("Second background chunk");
        rig.Settle();
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(3).Outcome);

        // Outgoing #1 still waits for its acknowledgment and voices whole once acknowledged.
        Assert.Null(rig.Entry(1).Outcome);
        rig.Acknowledge(1);
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
    }

    [Theory]
    [InlineData("fail")]
    [InlineData("withdraw")]
    [InlineData("skip")]
    [InlineData("cancel")]
    public void Deferred_ListeningOnly_dispatches_immediately_when_active_outgoing_fails_withdraws_skips_or_cancels(string exit)
    {
        var lagLimit = exit == "skip" ? SettingsRules.MinOutgoingLagLimitMilliseconds : (int?)null;
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupListeningCall(rig, EngineName.Local, lagLimitMilliseconds: lagLimit);

        var releasedAt = rig.Hold();
        var outgoingRec = OpenRecognize(rig.Local, Language.Japanese);

        FeedIncomingUtterance(rig, app);
        Assert.Empty(OpenRecognizes(rig.Local, Language.English));

        switch (exit)
        {
            case "fail":
                outgoingRec.Fail(FailureCause.EngineError, "Recognition failed.");
                rig.Settle();
                break;
            case "withdraw":
                outgoingRec.Fail(FailureCause.NoSpeech, "No words were recognized.");
                rig.Settle();
                break;
            case "skip":
                rig.Clock.Advance(releasedAt + Ms(lagLimit!.Value + 10) - rig.Clock.Now);
                rig.Settle();
                outgoingRec.Succeed("遅れた");
                rig.Settle();
                Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
                Assert.Equal(NotVoicedReason.PastLagLimit, rig.Entry(1).WhyNotVoiced);
                break;
            case "cancel":
                rig.Cancel();
                break;
        }

        // Deferred ListeningOnly dispatches Recognize immediately after outgoing leaves steps.
        var listeningRec = OpenRecognize(rig.Local, Language.English);
        listeningRec.Succeed("Dispatched after outgoing exit");
        rig.Settle();
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(2).Outcome);
    }

    [Theory]
    [InlineData(Language.Japanese, Language.English)]
    [InlineData(Language.Japanese, Language.Japanese)]
    public void Voiced_incoming_and_same_language_incoming_are_never_deferred_behind_active_outgoing(Language user, Language call)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.AddMicrophone();
        rig.ChooseMicrophone();
        rig.SelectNewProfile(user, call);
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);

        // Outgoing #1 enters InSteps first.
        rig.Hold();
        var outgoingStepsBefore = rig.Local.Steps.Count(step => step.IsOpen && step.Given is RecognizeGiven);
        Assert.Equal(1, outgoingStepsBefore);

        // Incoming completes capture while outgoing #1 is still in InSteps: MUST dispatch Recognize immediately (not deferred).
        FeedIncomingUtterance(rig, app);
        var openRecognizes = rig.Local.Steps.Where(step => step.IsOpen && step.Given is RecognizeGiven).Cast<ScriptedStep<string>>().ToList();
        Assert.Equal(2, openRecognizes.Count);

        openRecognizes[1].Succeed("Incoming not deferred");
        rig.Settle();
        Assert.Equal("Incoming not deferred", rig.Entry(2).RecognizedText);
        if (user == call)
        {
            Assert.Equal(UtteranceOutcome.Heard, rig.Entry(2).Outcome);
        }
    }

    [Fact]
    public void Combined_back_to_back_waiting_and_deferral_timeline_never_deadlocks_and_delivers_each_turn_in_order()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupListeningCall(rig, EngineName.Gemini);

        // 1. I1 (order 1) completes capture first -> dispatches Recognize immediately.
        FeedIncomingUtterance(rig, app);
        var incoming1 = OpenRecognize(rig.Gemini, Language.English);

        // 2. O1 (order 2, cloud spoken) completes capture and finishes Recognize -> waits for I1 (1 <= 2).
        rig.Hold();
        OpenRecognize(rig.Gemini, Language.Japanese).Succeed("最初の発話");
        rig.Settle();
        Assert.Empty(OpenTranslates(rig.Gemini));

        // 3. While O1 waits on I1 (inside the 1000 ms grace), I2 (order 3, ListeningOnly) completes capture ->
        //    queued behind I1, and must defer behind O1 (2 < 3).
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(6_400), .. new float[4_800]]);
        rig.Advance(Ms(750));
        Assert.False(rig.Entry(3).Capturing);
        Assert.Empty(OpenTranslates(rig.Gemini));

        // 4. I1 finishes Recognize -> I2 stays deferred behind O1 (2 < 3), while O1 wakes IMMEDIATELY (3 > 2, not eligible) with I1!
        incoming1.Succeed("Caller turn one");
        rig.Settle();

        Assert.Empty(OpenRecognizes(rig.Gemini, Language.English));
        var outgoing1Translate = Assert.Single(OpenTranslates(rig.Gemini));
        Assert.Equal(
            [new ConversationTurn(Direction.Incoming, "Caller turn one", null)],
            ((TranslateGiven)outgoing1Translate.Given).Conversation);

        // 5. While O1 is translating, user submits typed O2 (order 4) -> queued in Captured behind O1.
        Assert.True(rig.Ask(new Intent(Intent.SayTextName, new Dictionary<string, string> { [Intent.SayTextText] = "二つ目の発話" })).Accepted);
        Assert.Empty(OpenRecognizes(rig.Gemini, Language.English));

        // 6. O1 finishes Translate & Synthesize -> I2 (order 3 < O2 order 4) dispatches IMMEDIATELY, and O2 waits for I2!
        outgoing1Translate.Succeed("First reply");
        rig.Settle();
        rig.EndSynthesize();

        var incoming2 = OpenRecognize(rig.Gemini, Language.English);
        Assert.Empty(OpenTranslates(rig.Gemini));

        // 7. I2 finishes Recognize -> O2 wakes IMMEDIATELY with Caller turn one and Caller turn two (no deadlock)!
        incoming2.Succeed("Caller turn two");
        rig.Settle();

        var outgoing2Translate = Assert.Single(OpenTranslates(rig.Gemini));
        var outgoing2Given = (TranslateGiven)outgoing2Translate.Given;
        Assert.Equal("二つ目の発話", outgoing2Given.Text);
        Assert.Contains(new ConversationTurn(Direction.Incoming, "Caller turn one", null), outgoing2Given.Conversation);
        Assert.Contains(new ConversationTurn(Direction.Incoming, "Caller turn two", null), outgoing2Given.Conversation);
    }

    [Fact]
    public void Earlier_queued_ListeningOnly_chunk_dispatches_while_later_outgoing_is_already_in_steps_and_waiting_for_it()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupListeningCall(rig, EngineName.Gemini);

        // Two back-to-back ListeningOnly chunks complete capture BEFORE the user replies: I1 runs, I2 queues behind I1.
        FeedIncomingUtterance(rig, app);
        var incoming1 = OpenRecognize(rig.Gemini, Language.English);
        FeedIncomingUtterance(rig, app);
        Assert.False(rig.Entry(2).Capturing);

        // Typed outgoing reply completes capture AFTER both I1 and I2, enters InSteps, and waits for both.
        Assert.True(Say(rig, "了解だよ").Accepted);
        Assert.Empty(OpenTranslates(rig.Gemini));

        // When I1 finishes Recognize, outgoing is ALREADY in InSteps, yet I2 (captured earlier than outgoing) MUST
        // dispatch immediately rather than deferring behind outgoing and deadlocking until grace expiry.
        incoming1.Succeed("First caller chunk");
        rig.Settle();

        var incoming2 = OpenRecognize(rig.Gemini, Language.English);
        Assert.Empty(OpenTranslates(rig.Gemini));

        incoming2.Succeed("Second caller chunk");
        rig.Settle();

        var outgoingTranslate = (TranslateGiven)Assert.Single(OpenTranslates(rig.Gemini)).Given;
        Assert.Equal(
            [
                new ConversationTurn(Direction.Incoming, "First caller chunk", null),
                new ConversationTurn(Direction.Incoming, "Second caller chunk", null),
            ],
            outgoingTranslate.Conversation);
    }

    [Fact]
    public void ListeningOnly_on_new_engine_is_not_deferred_behind_in_flight_outgoing_on_previous_engine()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupListeningCall(rig, EngineName.Gemini);
        rig.Local.SetReady(true);

        // Outgoing #1 starts on Gemini and stays in InSteps.
        rig.Hold();
        var geminiOutgoing = OpenRecognize(rig.Gemini, Language.Japanese);

        // Switch to Local while Gemini outgoing #1 is still in flight; new ListeningOnly chunk is stamped with Local
        // and must dispatch on Local immediately rather than waiting behind the independent Gemini step.
        Assert.True(rig.Settings.ChooseEngine(EngineName.Local).IsSaved);
        rig.WaitForView(view => view.Engine == EngineName.Local);
        rig.Settle();

        FeedIncomingUtterance(rig, app);
        var localListening = OpenRecognize(rig.Local, Language.English);
        Assert.True(geminiOutgoing.IsOpen);

        localListening.Succeed("Heard on local immediately");
        rig.Settle();
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(2).Outcome);
    }

    private static (StandInProcess App, StandInEndpoint Headphones) SetupListeningCall(
        DirectionsRig rig, EngineName engineName, int? lagLimitMilliseconds = null) =>
        SetupCall(rig, engineName, incomingVoiced: false, lagLimitMilliseconds: lagLimitMilliseconds);

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
