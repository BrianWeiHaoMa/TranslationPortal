using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class OutgoingConversationPlaybackTests
{
    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);
    private static readonly ConversationTurn FirstTurn = new(Direction.Outgoing, "右を見て。", "Look right.");
    private static readonly ConversationTurn SecondTurn = new(Direction.Outgoing, "左に移動！", "Move left!");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_outgoing_turn_is_absent_when_later_recognition_finishes_before_it_is_voiced(bool acknowledgeFirst)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        CaptureAndSynthesize(rig, FirstTurn, DirectionsRig.ClipAt(0.25f, OneSecond));

        if (acknowledgeFirst)
        {
            rig.Acknowledge(1);
            // Clear the render-ahead and begin playback, leaving time for the next 350 ms hold.
            rig.Advance(TimeSpan.FromMilliseconds(100));
        }

        rig.Hold();
        rig.EndRecognize(SecondTurn.RecognizedText);
        var entry = rig.Entry(1);
        Assert.Equal(FirstTurn.TranslatedText, entry.TranslatedText);
        Assert.Null(entry.Outcome);
        if (acknowledgeFirst)
        {
            Assert.NotNull(entry.Delay);
            Assert.NotEmpty(rig.ClipFrames());
        }
        else
        {
            Assert.Null(entry.Delay);
            Assert.Empty(rig.ClipFrames());
        }

        var request = rig.EndTranslate(SecondTurn.TranslatedText!);
        Assert.Equal(SecondTurn.RecognizedText, request.Text);
        Assert.Empty(request.Conversation);
    }

    [Fact]
    public void Later_requests_receive_whole_voiced_turns_in_order_with_both_exact_texts()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        CaptureAndSynthesize(rig, FirstTurn);
        CaptureAndSynthesize(rig, SecondTurn);

        rig.Acknowledge(1);
        rig.Advance(OneSecond);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Null(rig.Entry(2).Outcome);
        Assert.Null(rig.Entry(2).Delay);

        rig.Hold();
        rig.EndRecognize("そこで待って。");
        var whenOnlyFirstVoiced = rig.EndTranslate("Wait there.");
        rig.EndSynthesize();

        rig.Acknowledge(2);
        rig.Advance(OneSecond);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Null(rig.Entry(3).Outcome);

        rig.Hold();
        rig.EndRecognize("もう着いた？");
        var whenBothVoiced = rig.EndTranslate("Are you there yet?");
        Assert.Equal("We are playing Apex Legends.", whenBothVoiced.Context);
        Assert.Equal(new[] { FirstTurn, SecondTurn }, whenBothVoiced.Conversation);
        Assert.Equal(new[] { FirstTurn }, whenOnlyFirstVoiced.Conversation);
    }

    [Fact]
    public void A_translation_sees_turns_that_finished_during_its_recognition_and_monitor_and_page_replay_add_no_copy()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetMonitorVolume(1).IsSaved);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        CaptureAndSynthesize(rig, FirstTurn);
        rig.Hold();
        Assert.IsType<RecognizeGiven>(rig.OpenStep<RecognizeGiven>().Given);
        Assert.Null(rig.Entry(1).Delay);
        Assert.Null(rig.Entry(1).Outcome);

        rig.Acknowledge(1);
        rig.Advance(OneSecond);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        var beforeReplay = rig.Entries.Count;
        rig.Directions.HandPageLoaded(1);
        rig.Settle();
        Assert.Equal(rig.Entry(1), rig.Entries[beforeReplay]);

        rig.EndRecognize(SecondTurn.RecognizedText);
        Assert.Equal(new[] { FirstTurn }, rig.EndTranslate(SecondTurn.TranslatedText!).Conversation);
    }

    [Fact]
    public void A_cut_short_turn_and_a_cancelled_waiting_turn_stay_out_of_later_requests()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        CaptureAndSynthesize(rig, FirstTurn, DirectionsRig.ClipAt(0.25f, OneSecond));
        CaptureAndSynthesize(rig, SecondTurn);
        rig.Acknowledge(1);
        rig.Advance(TimeSpan.FromMilliseconds(300));
        Assert.NotNull(rig.Entry(1).Delay);
        Assert.Null(rig.Entry(1).Outcome);

        rig.Cancel();
        rig.Advance(OneSecond);
        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);

        rig.Hold();
        rig.EndRecognize("やり直そう。");
        Assert.Empty(rig.EndTranslate("Let's try again.").Conversation);
    }

    [Fact]
    public void A_synthesis_failure_with_recognized_and_translated_text_stays_out_of_later_requests()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Hold();
        rig.EndRecognize(FirstTurn.RecognizedText);
        rig.EndTranslate(FirstTurn.TranslatedText!);
        rig.FailStep<SynthesizeGiven>(FailureCause.EngineError, "The engine could not voice the translation.");
        rig.Advance(OneSecond);

        var failed = rig.Entry(1);
        Assert.Equal(UtteranceOutcome.Failed, failed.Outcome);
        Assert.Equal(FailureCause.EngineError, failed.Failure?.Cause);
        Assert.Equal((FirstTurn.RecognizedText, FirstTurn.TranslatedText), (failed.RecognizedText, failed.TranslatedText));
        Assert.Empty(rig.ClipFrames());

        rig.Hold();
        rig.EndRecognize(SecondTurn.RecognizedText);
        Assert.Empty(rig.EndTranslate(SecondTurn.TranslatedText!).Conversation);
    }

    [Fact]
    public void A_headphone_test_uses_eligible_history_and_never_adds_to_it()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        CaptureAndSynthesize(rig, FirstTurn);
        rig.Advance(OneSecond);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        var cableFrames = rig.ClipFrames().Count;
        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);

        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.Hold();
        rig.EndRecognize(SecondTurn.RecognizedText);
        var testTranslation = rig.EndTranslate(SecondTurn.TranslatedText!);
        Assert.Equal("We are playing Apex Legends.", testTranslation.Context);
        Assert.Equal(new[] { FirstTurn }, testTranslation.Conversation);
        rig.EndSynthesize();
        rig.Advance(OneSecond);
        Assert.True(rig.Entry(2).IsTest);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        Assert.Equal(cableFrames, rig.ClipFrames().Count);

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Hold();
        rig.EndRecognize("次の発言。");
        Assert.Equal(new[] { FirstTurn }, rig.EndTranslate("The next turn.").Conversation);
    }

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }

    private static void CaptureAndSynthesize(DirectionsRig rig, ConversationTurn turn, SynthesizedClip? clip = null)
    {
        rig.Hold();
        rig.EndRecognize(turn.RecognizedText);
        rig.EndTranslate(turn.TranslatedText!);
        rig.EndSynthesize(clip);
    }
}
