using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.ConversationCallHelper;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Pre-translation incoming-context waiting and release rules (G5, G7, G12, G17, G19, G24, G25, G27, G29, R1, R7, R8):
/// cloud parallel-recognition races and typed replies wait on <see cref="IClock"/> up to the grace bound for an
/// earlier-captured same-generation incoming recognition, wake immediately on completion or invalidation, wait zero
/// milliseconds when no eligible incoming recognition is in flight or between spoken local-engine steps, honor
/// <see cref="OutgoingUtterance.LatestStart"/> lag expiry, and abort cleanly on cancel, mode exit, or test end.
/// </summary>
public sealed class ConversationTurnTimingTests
{
    private static readonly TimeSpan Grace = CallTurnCoordination.IncomingContextGrace;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cloud_spoken_outgoing_waits_for_earlier_captured_incoming_recognition_and_wakes_immediately_with_turn(bool incomingVoiced)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupCloudCall(rig, incomingVoiced);

        // Incoming completes capture first; leave its recognition open on Gemini.
        FeedIncomingUtterance(rig, app);
        var incomingRec = OpenRecognize(rig.Gemini, Language.English);

        // Spoken outgoing reply completes capture second and finishes recognizing BEFORE incoming finishes.
        rig.Hold();
        var outgoingRec = OpenRecognize(rig.Gemini, Language.Japanese);
        outgoingRec.Succeed("もう出たよ");
        rig.Settle();

        // Outgoing must wait for the earlier-captured incoming recognition instead of snapshotting immediately.
        Assert.Empty(OpenTranslates(rig.Gemini));
        rig.Clock.Advance(Ms(200));
        rig.Settle();
        Assert.Empty(OpenTranslates(rig.Gemini));

        // Incoming recognition finishes: outgoing wakes IMMEDIATELY (0 ms further advance) with that turn.
        // For voiced Incoming, outgoing wakes on RecognizedText without waiting for incoming Translate or Synthesize.
        incomingRec.Succeed("Did your brother leave the house yet?");
        rig.Settle();

        var outgoingTranslate = Assert.Single(OpenTranslates(rig.Gemini), step => ((TranslateGiven)step.Given).From == Language.Japanese);
        var given = (TranslateGiven)outgoingTranslate.Given;
        Assert.Equal("もう出たよ", given.Text);
        Assert.Equal([new ConversationTurn(Direction.Incoming, "Did your brother leave the house yet?", null)], given.Conversation);

        if (incomingVoiced)
        {
            Assert.Contains(OpenTranslates(rig.Gemini), step => ((TranslateGiven)step.Given).From == Language.English);
        }
    }

    [Theory]
    [InlineData(EngineName.Local)]
    [InlineData(EngineName.Gemini)]
    public void Typed_outgoing_waits_for_earlier_captured_incoming_recognition_on_local_and_cloud_engines(EngineName engineName)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupCall(rig, engineName, incomingVoiced: false);
        var engine = engineName == EngineName.Local ? rig.Local : rig.Gemini;

        FeedIncomingUtterance(rig, app);
        var incomingRec = OpenRecognize(engine, Language.English);

        Assert.True(Say(rig, "左の建物に入った").Accepted);
        Assert.Empty(OpenTranslates(engine));

        incomingRec.Succeed("Where did Wraith go?");
        rig.Settle();

        var outgoingTranslate = Assert.Single(OpenTranslates(engine));
        var given = (TranslateGiven)outgoingTranslate.Given;
        Assert.Equal("左の建物に入った", given.Text);
        Assert.Equal([new ConversationTurn(Direction.Incoming, "Where did Wraith go?", null)], given.Conversation);
    }

    [Fact]
    public void Spoken_local_outgoing_inserts_zero_wait_between_recognize_and_translate_even_while_incoming_recognizes()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupCall(rig, EngineName.Local, incomingVoiced: false);

        FeedIncomingUtterance(rig, app);
        var incomingRec = OpenRecognize(rig.Local, Language.English);

        rig.Hold();
        var outgoingRec = OpenRecognize(rig.Local, Language.Japanese);
        var atBefore = rig.Clock.Now;
        outgoingRec.Succeed("もう出たよ");
        rig.Settle();

        // G5: under the local engine each step starts when the one before it ends (0 ms wait).
        Assert.Equal(atBefore, rig.Clock.Now);
        Assert.True(incomingRec.IsOpen);
        var translate = Assert.Single(OpenTranslates(rig.Local));
        Assert.Equal("もう出たよ", ((TranslateGiven)translate.Given).Text);
        Assert.Empty(((TranslateGiven)translate.Given).Conversation);
    }

    [Fact]
    public void Zero_wait_when_no_incoming_open_capture_memory_zero_or_same_language()
    {
        // 1. No eligible incoming recognition in flight -> 0 ms wait (cloud spoken & typed).
        using (var rig = new DirectionsRig { AcknowledgeEachEntry = true })
        {
            SetupCloudCall(rig, incomingVoiced: false);
            rig.Hold();
            OpenRecognize(rig.Gemini, Language.Japanese).Succeed("こんにちは");
            rig.Settle();
            Assert.Single(OpenTranslates(rig.Gemini));
            rig.EndTranslate("Hello");
            rig.EndSynthesize();

            var beforeTyped = rig.Clock.Now;
            Assert.True(Say(rig, "ありがとう").Accepted);
            Assert.Equal(beforeTyped, rig.Clock.Now);
            Assert.Single(OpenTranslates(rig.Gemini));
        }

        // 2. Incoming speech still in open capture / pause detection -> 0 ms wait (cloud spoken & typed).
        using (var rig = new DirectionsRig { AcknowledgeEachEntry = true })
        {
            var (app, _) = SetupCloudCall(rig, incomingVoiced: false);
            Assert.True(rig.Settings.SetIncomingPauseMilliseconds(2000).IsSaved);
            rig.Settle();

            // Feed speech WITHOUT reaching the 2000 ms pause cut so incoming stays in open capture.
            app.LoopbackEndpoint!.Feed(SpeechSamples.Vowels(8_000));
            rig.Advance(Ms(500));
            Assert.Empty(rig.Gemini.Steps);
            Assert.True(rig.Entry(1).Capturing);

            var beforeTyped = rig.Clock.Now;
            Assert.True(Say(rig, "今行くよ").Accepted);
            Assert.Equal(beforeTyped, rig.Clock.Now);
            Assert.Single(OpenTranslates(rig.Gemini));
            rig.EndTranslate("Coming now");
            rig.EndSynthesize();
            rig.Advance(Ms(100));

            // Still in open pause detection (total silence < 2000 ms): spoken cloud also starts Translate at 0 ms wait.
            rig.Hold();
            Assert.True(rig.Entry(1).Capturing);
            var beforeSpoken = rig.Clock.Now;
            OpenRecognize(rig.Gemini, Language.Japanese).Succeed("了解");
            rig.Settle();
            Assert.Equal(beforeSpoken, rig.Clock.Now);
            Assert.Single(OpenTranslates(rig.Gemini));
        }

        // 3. RecentConversationLength == 0 -> 0 ms wait even with earlier incoming recognition in flight.
        using (var rig = new DirectionsRig { AcknowledgeEachEntry = true })
        {
            var (app, _) = SetupCloudCall(rig, incomingVoiced: false);
            Assert.True(rig.Settings.SetRecentConversationLength(0).IsSaved);
            rig.Settle();
            FeedIncomingUtterance(rig, app);
            _ = OpenRecognize(rig.Gemini, Language.English);

            var beforeTyped = rig.Clock.Now;
            Assert.True(Say(rig, "分かった").Accepted);
            Assert.Equal(beforeTyped, rig.Clock.Now);
            Assert.Empty(((TranslateGiven)Assert.Single(OpenTranslates(rig.Gemini)).Given).Conversation);
        }

        // 4. Same-language profile (G17) -> no translate, voices at 0 ms wait even with earlier incoming recognition in flight.
        using (var rig = new DirectionsRig { AcknowledgeEachEntry = true })
        {
            var (app, _) = SetupCloudCall(rig, incomingVoiced: false, user: Language.Japanese, call: Language.Japanese);
            FeedIncomingUtterance(rig, app);
            _ = OpenRecognize(rig.Gemini, Language.Japanese);

            var beforeTyped = rig.Clock.Now;
            Assert.True(Say(rig, "そのまま話す").Accepted);
            Assert.Equal(beforeTyped, rig.Clock.Now);
            Assert.Empty(OpenTranslates(rig.Gemini));
            var synth = Assert.Single(rig.Gemini.Steps, step => step.Given is SynthesizeGiven && step.IsOpen);
            Assert.Equal("そのまま話す", ((SynthesizeGiven)synth.Given).Text);
        }
    }

    [Fact]
    public void Grace_timeout_releases_waiting_outgoing_on_clock_and_late_incoming_does_not_alter_issued_translate()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupCloudCall(rig, incomingVoiced: false);

        FeedIncomingUtterance(rig, app);
        var incomingRec = OpenRecognize(rig.Gemini, Language.English);

        rig.Hold();
        OpenRecognize(rig.Gemini, Language.Japanese).Succeed("まだだよ");
        rig.Settle();
        Assert.Empty(OpenTranslates(rig.Gemini));

        // 1 ms before grace expires: still waiting.
        rig.Clock.Advance(Grace - Ms(1));
        rig.Settle();
        Assert.Empty(OpenTranslates(rig.Gemini));

        // Exact grace expiry releases Translate immediately with empty conversation.
        rig.Clock.Advance(Ms(1));
        rig.Settle();
        var issued = (TranslateGiven)Assert.Single(OpenTranslates(rig.Gemini)).Given;
        Assert.Empty(issued.Conversation);

        // Incoming finishing later does not mutate the already-issued Translate request, and enters memory for the next turn.
        incomingRec.Succeed("Ready yet?");
        rig.Settle();
        Assert.Empty(issued.Conversation);

        rig.EndTranslate("Not yet.");
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        Assert.True(Say(rig, "今できた").Accepted);
        var next = (TranslateGiven)Assert.Single(OpenTranslates(rig.Gemini)).Given;
        Assert.Contains(new ConversationTurn(Direction.Incoming, "Ready yet?", null), next.Conversation);
    }

    [Theory]
    [InlineData("no-speech")]
    [InlineData("failure")]
    [InlineData("listening-off")]
    [InlineData("incoming-off")]
    [InlineData("call-app-lost")]
    public void Waiting_outgoing_releases_immediately_when_eligible_incoming_ends_or_stops(string trigger)
    {
        var incomingVoiced = trigger == "incoming-off";
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupCloudCall(rig, incomingVoiced);

        FeedIncomingUtterance(rig, app);
        var incomingRec = OpenRecognize(rig.Gemini, Language.English);

        Assert.True(Say(rig, "すぐ行く").Accepted);
        Assert.Empty(OpenTranslates(rig.Gemini));
        var beforeTrigger = rig.Clock.Now;

        switch (trigger)
        {
            case "no-speech":
                incomingRec.Fail(FailureCause.NoSpeech, "No words were recognized.");
                break;
            case "failure":
                incomingRec.Fail(FailureCause.EngineError, "Provider error.");
                break;
            case "listening-off":
                Assert.True(rig.Settings.SetListening(false).IsSaved);
                break;
            case "incoming-off":
                Assert.True(rig.SwitchIncoming(false).Accepted);
                break;
            case "call-app-lost":
                rig.Edge.RemoveProcess(app);
                break;
        }

        rig.Settle();
        Assert.Equal(beforeTrigger, rig.Clock.Now);
        var translate = Assert.Single(OpenTranslates(rig.Gemini));
        Assert.Equal("すぐ行く", ((TranslateGiven)translate.Given).Text);
        Assert.Empty(((TranslateGiven)translate.Given).Conversation);
    }

    [Theory]
    [InlineData("cancel-spoken")]
    [InlineData("leave-translating")]
    [InlineData("stop-test")]
    [InlineData("cancel-test")]
    public void Cancel_leaving_translating_and_ending_headphone_test_abort_waiting_outgoing_without_touching_incoming(string action)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupCloudCall(rig, incomingVoiced: false);
        var inTest = action is "stop-test" or "cancel-test";
        if (inTest)
        {
            Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
            Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        }

        FeedIncomingUtterance(rig, app);
        var incomingRec = OpenRecognize(rig.Gemini, Language.English);

        if (action == "cancel-spoken")
        {
            rig.Hold();
            OpenRecognize(rig.Gemini, Language.Japanese).Succeed("キャンセルするよ");
            rig.Settle();
        }
        else
        {
            Assert.True(Say(rig, "待機中", test: inTest).Accepted);
        }

        Assert.Empty(OpenTranslates(rig.Gemini));
        var expectedWhy = action is "cancel-spoken" or "cancel-test" ? NotVoicedReason.Cancelled : NotVoicedReason.Ended;
        switch (action)
        {
            case "cancel-spoken":
            case "cancel-test":
                rig.Cancel();
                break;
            case "leave-translating":
                Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
                break;
            case "stop-test":
                Assert.True(rig.Ask(new Intent(Intent.StopHeadphoneTestName, new Dictionary<string, string>())).Accepted);
                break;
        }

        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Equal(expectedWhy, rig.Entry(2).WhyNotVoiced);
        Assert.True(incomingRec.IsOpen);

        // Advancing past grace or finishing incoming must never start Translate for the aborted utterance.
        rig.Clock.Advance(Grace + Ms(500));
        rig.Settle();
        incomingRec.Succeed("Still listening");
        rig.Settle();
        Assert.Empty(OpenTranslates(rig.Gemini));
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(1).Outcome);
    }

    [Theory]
    [InlineData("empty-intent")]
    [InlineData("clear-hotkey")]
    [InlineData("profile-change")]
    [InlineData("engine-switch")]
    [InlineData("length-zero")]
    public void Generation_advance_and_length_zero_release_waiting_outgoing_immediately_without_mixing_generations(string trigger)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupCloudCall(rig, incomingVoiced: false);
        rig.Local.SetReady(true);

        FeedIncomingUtterance(rig, app);
        var incomingRec = OpenRecognize(rig.Gemini, Language.English);

        Assert.True(Say(rig, "世代テスト").Accepted);
        Assert.Empty(OpenTranslates(rig.Gemini));
        var beforeTrigger = rig.Clock.Now;

        switch (trigger)
        {
            case "empty-intent":
                Assert.True(rig.Ask(new Intent(Intent.EmptyConversationName, new Dictionary<string, string>())).Accepted);
                break;
            case "clear-hotkey":
                rig.Press(HotkeyAction.ClearConversation);
                break;
            case "profile-change":
                rig.SelectNewProfile(Language.MandarinChinese, Language.English);
                break;
            case "engine-switch":
                Assert.True(rig.Settings.ChooseEngine(EngineName.Local).IsSaved);
                rig.WaitForView(view => view.Engine == EngineName.Local);
                break;
            case "length-zero":
                Assert.True(rig.Settings.SetRecentConversationLength(0).IsSaved);
                break;
        }

        rig.Settle();
        Assert.Equal(beforeTrigger, rig.Clock.Now);
        var translate = Assert.Single(OpenTranslates(rig.Gemini));
        Assert.Empty(((TranslateGiven)translate.Given).Conversation);

        // Old-generation incoming recognition finishing afterwards must never enter the new generation (G24).
        incomingRec.Succeed("Old generation turn");
        rig.Settle();
        Assert.Equal(0, rig.View.RecentConversation.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Waiting_outgoing_expires_strictly_at_LatestStart_on_clock_and_lets_later_utterances_proceed(bool jumpPastGrace)
    {
        const int lagLimitMs = SettingsRules.MinOutgoingLagLimitMilliseconds;
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupCloudCall(rig, incomingVoiced: false, lagLimitMilliseconds: lagLimitMs);

        FeedIncomingUtterance(rig, app);
        var incomingRec = OpenRecognize(rig.Gemini, Language.English);

        var releasedAt = rig.Hold();
        var outgoingRec = OpenRecognize(rig.Gemini, Language.Japanese);

        // Recognize finishes at releasedAt + 1500 ms so LatestStart (releasedAt + 2000 ms) falls inside the 1000 ms grace.
        rig.Clock.Advance(releasedAt + Ms(1500) - rig.Clock.Now);
        rig.Settle();
        outgoingRec.Succeed("遅れる発話");
        rig.Settle();
        Assert.Empty(OpenTranslates(rig.Gemini));

        if (jumpPastGrace)
        {
            // One large clock jump past both LatestStart and the grace bound still marks PastLagLimit without starting Translate.
            rig.Clock.Advance(Ms(2000));
            rig.Settle();
        }
        else
        {
            // Exact equality at LatestStart is not yet late; 1 tick past LatestStart expires immediately.
            rig.Clock.Advance(releasedAt + Ms(lagLimitMs) - rig.Clock.Now);
            rig.Settle();
            Assert.Null(rig.Entry(2).Outcome);
            Assert.Empty(OpenTranslates(rig.Gemini));

            rig.Clock.Advance(TimeSpan.FromTicks(1));
            rig.Settle();
        }

        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Equal(NotVoicedReason.PastLagLimit, rig.Entry(2).WhyNotVoiced);
        Assert.Equal("遅れる発話", rig.Entry(2).RecognizedText);
        Assert.Empty(OpenTranslates(rig.Gemini));

        // Finish incoming and send a fresh reply: the queue proceeds normally in order with that turn.
        incomingRec.Succeed("Next context");
        rig.Settle();
        Assert.True(Say(rig, "次の発話").Accepted);
        var nextTranslate = (TranslateGiven)Assert.Single(OpenTranslates(rig.Gemini)).Given;
        Assert.Equal("次の発話", nextTranslate.Text);
        Assert.Equal([new ConversationTurn(Direction.Incoming, "Next context", null)], nextTranslate.Conversation);
    }

    [Theory]
    [InlineData("delete-profile")]
    [InlineData("shutdown")]
    public async Task Deleting_governing_profile_or_shutting_down_while_waiting_never_starts_translate(string trigger)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = SetupCloudCall(rig, incomingVoiced: false);

        FeedIncomingUtterance(rig, app);
        _ = OpenRecognize(rig.Gemini, Language.English);

        rig.Hold();
        OpenRecognize(rig.Gemini, Language.Japanese).Succeed("途中で終了");
        rig.Settle();
        Assert.Empty(OpenTranslates(rig.Gemini));

        if (trigger == "delete-profile")
        {
            Assert.True(rig.Settings.DeleteProfile(rig.Settings.Current.SelectedProfileId!).IsSaved);
            rig.Settle();
            Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        }
        else
        {
            await rig.Directions.ShutDown();
            rig.Settle();
        }

        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.DoesNotContain(rig.Gemini.Steps, step => step.Given is TranslateGiven);
    }

    private static (StandInProcess App, StandInEndpoint Headphones) SetupCloudCall(
        DirectionsRig rig, bool incomingVoiced, Language user = Language.Japanese, Language call = Language.English,
        int? lagLimitMilliseconds = null) =>
        SetupCall(rig, EngineName.Gemini, incomingVoiced, user, call, lagLimitMilliseconds);

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
