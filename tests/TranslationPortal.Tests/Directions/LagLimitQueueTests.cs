using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// An outgoing utterance that cannot start within its lag limit is skipped wherever it waits, keeps what the engine
/// produced, and lets later utterances go on in order (G7, G18, G19, G27).
/// </summary>
public sealed class LagLimitQueueTests
{
    private const int Limit = 2000;
    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    [Fact]
    public void A_clip_waiting_for_the_page_is_skipped_by_the_clock_alone_and_never_released_afterwards()
    {
        using var rig = new DirectionsRig();
        var headphones = Start(rig, Limit, monitor: 1);
        var released = rig.Hold();
        Synthesize(rig, "右を見て。", "Look right.");
        var revisions = rig.Entries.Count;

        rig.Clock.Advance(released + Ms(Limit + 1) - rig.Clock.Now);
        rig.Settle();

        var skipped = Assert.Single(rig.Entries.Skip(revisions));
        Assert.Equal(UtteranceOutcome.NotVoiced, skipped.Outcome);
        Assert.Equal(("右を見て。", "Look right."), (skipped.RecognizedText, skipped.TranslatedText));
        Assert.Null(skipped.Delay);
        Assert.Null(skipped.Failure);

        rig.Acknowledge(1, skipped.Revision - 1);
        rig.Acknowledge(1);
        rig.Directions.HandPageLoaded(1);
        rig.Settle();
        rig.Acknowledge(1);
        rig.Advance(OneSecond);

        Assert.All(rig.Entries.Skip(revisions), entry => Assert.Equal(skipped, entry));
        Assert.Empty(rig.ClipFrames());
        Assert.DoesNotContain(headphones.HandedToEveryStream, sample => sample != 0);

        rig.Hold();
        rig.EndRecognize("左を見て。");
        Assert.Empty(rig.EndTranslate("Look left.").Conversation);
    }

    [Fact]
    public void An_on_time_clip_still_waits_for_the_page_and_then_plays_whole()
    {
        using var rig = new DirectionsRig();
        Start(rig, Limit);
        rig.Hold();
        Synthesize(rig, "右を見て。", "Look right.");

        rig.Advance(Ms(1000));
        Assert.Empty(rig.ClipFrames());
        Assert.Null(rig.Entry(1).Outcome);

        rig.Acknowledge(1);
        rig.Advance(OneSecond);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(9600, rig.ClipFrames().Count);
    }

    [Fact]
    public void With_none_an_equally_late_clip_waits_for_the_page_and_plays_whole()
    {
        using var rig = new DirectionsRig();
        Start(rig, limit: null);
        var released = rig.Hold();
        Synthesize(rig, "右を見て。", "Look right.");

        rig.Clock.Advance(released + Ms(Limit + 1) - rig.Clock.Now);
        rig.Advance(Ms(500));
        Assert.Null(rig.Entry(1).Outcome);
        Assert.Empty(rig.ClipFrames());

        rig.Acknowledge(1);
        rig.Advance(OneSecond);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(9600, rig.ClipFrames().Count);
    }

    [Fact]
    public void A_clip_that_misses_its_start_behind_a_playing_one_is_skipped_and_a_later_one_plays_in_order()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        Start(rig, Limit);
        rig.Hold();
        Synthesize(rig, "一つ目。", "First.", Clip(0.25f, 3000));
        rig.Advance(Ms(100));
        Assert.NotNull(rig.Entry(1).Delay);

        var secondReleased = rig.Hold();
        Synthesize(rig, "二つ目。", "Second.", Clip(0.5f, 200));
        rig.Advance(secondReleased + Ms(Limit + 10) - rig.Clock.Now);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Null(rig.Entry(1).Outcome);

        rig.Hold();
        Synthesize(rig, "三つ目。", "Third.", Clip(0.125f, 200));
        rig.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
        Assert.Equal(
            [.. Enumerable.Repeat(0.25f, 144_000), .. Enumerable.Repeat(0.125f, 9600)],
            rig.ClipFrames());
    }

    [Theory]
    [InlineData("recognize")]
    [InlineData("translate")]
    [InlineData("synthesize")]
    public void A_step_failing_after_the_deadline_is_failed_with_its_cause_and_sound(string step)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = Start(rig, Limit);
        var released = rig.Hold();
        if (step != "recognize")
        {
            rig.EndRecognize("右を見て。");
        }

        if (step == "synthesize")
        {
            rig.EndTranslate("Look right.");
        }

        rig.Clock.Advance(released + Ms(Limit + 500) - rig.Clock.Now);
        rig.Settle();
        Assert.Null(rig.Entry(1).Outcome);

        const string Sentence = "The provider could not be reached.";
        switch (step)
        {
            case "recognize":
                rig.FailStep<RecognizeGiven>(FailureCause.ProviderUnreachable, Sentence);
                break;
            case "translate":
                rig.FailStep<TranslateGiven>(FailureCause.ProviderUnreachable, Sentence);
                break;
            default:
                rig.FailStep<SynthesizeGiven>(FailureCause.ProviderUnreachable, Sentence);
                break;
        }

        rig.Advance(OneSecond);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(new StepFailure(FailureCause.ProviderUnreachable, Sentence), rig.Entry(1).Failure);
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        Assert.Empty(rig.ClipFrames());
    }

    [Theory]
    [InlineData("recognize")]
    [InlineData("translate")]
    [InlineData("synthesize")]
    public void A_step_succeeding_after_the_deadline_keeps_its_text_voices_nothing_and_the_next_utterance_plays(string step)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = Start(rig, Limit);
        var released = rig.Hold();
        if (step != "recognize")
        {
            rig.EndRecognize("右を見て。");
        }

        if (step == "synthesize")
        {
            rig.EndTranslate("Look right.");
        }

        rig.Clock.Advance(released + Ms(Limit + 500) - rig.Clock.Now);
        rig.Settle();
        Assert.Null(rig.Entry(1).Outcome);

        switch (step)
        {
            case "recognize":
                rig.EndRecognize("右を見て。");
                break;
            case "translate":
                rig.EndTranslate("Look right.");
                break;
            default:
                rig.EndSynthesize();
                break;
        }

        rig.Advance(OneSecond);
        var skipped = rig.Entry(1);
        Assert.Equal(UtteranceOutcome.NotVoiced, skipped.Outcome);
        Assert.Equal("右を見て。", skipped.RecognizedText);
        Assert.Equal(step == "recognize" ? null : "Look right.", skipped.TranslatedText);
        Assert.Null(skipped.Failure);
        Assert.Null(skipped.Delay);
        Assert.Equal(step == "recognize" ? 0 : 1, rig.Given<TranslateGiven>().Count);
        Assert.Equal(step == "synthesize" ? 1 : 0, rig.Given<SynthesizeGiven>().Count);
        Assert.Empty(rig.ClipFrames());
        Assert.DoesNotContain(headphones.HandedToEveryStream, sample => sample != 0);

        rig.Hold();
        Synthesize(rig, "左を見て。", "Look left.");
        rig.Advance(OneSecond);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal(9600, rig.ClipFrames().Count);
    }

    [Fact]
    public async Task Utterances_carrying_a_failed_preparation_past_their_deadlines_fail_once_with_its_cause_then_go_unvoiced()
    {
        var unreachable = new StepFailure(FailureCause.ProviderUnreachable, "Preparation could not reach the provider.");
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = Start(rig, Limit, translating: false);
        using (var failed = rig.Local.HoldPreparation())
        {
            Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
            await failed.Entered.WaitAsync(TimeSpan.FromSeconds(5));
            failed.Finish(unreachable);
        }

        rig.WaitForView(view => view.Mode == OutgoingMode.Translating);
        rig.Advance(OneSecond);
        Assert.DoesNotContain(headphones.HandedToEveryStream, sample => sample != 0);

        // Each release is handled before the block covering it, which has not arrived by either deadline.
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));
        rig.Clock.Advance(Ms(10));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Clock.Advance(Ms(10));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Clock.Advance(Ms(Limit + 1));
        rig.Settle();

        // The first answers the preparation's failure; the second would have tried again, and is past its limit.
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(unreachable, rig.Entry(1).Failure);
        Assert.Single(rig.Entries, entry => entry.Number == 1 && entry.Outcome is not null);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Null(rig.Entry(2).Failure);
        Assert.Single(rig.Entries, entry => entry.Number == 2 && entry.Outcome is not null);
        rig.Advance(OneSecond);
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        Assert.Empty(rig.Given<RecognizeGiven>());
    }

    private static StandInEndpoint Start(DirectionsRig rig, int? limit, double monitor = 0, bool translating = true)
    {
        var headphones = rig.MakeEverythingPresentUnderLagLimit(limit, monitor);
        if (translating)
        {
            Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        }

        return headphones;
    }

    private static void Synthesize(DirectionsRig rig, string recognized, string translated, SynthesizedClip? clip = null)
    {
        rig.EndRecognize(recognized);
        rig.EndTranslate(translated);
        rig.EndSynthesize(clip ?? Clip(0.25f, 200));
    }

    /// <summary>A clip at the cable's own rate, so each of its frames reaches the cable at exactly its level.</summary>
    private static SynthesizedClip Clip(float level, int milliseconds) => new(Signals.Constant(level, Ms(milliseconds), 48_000), 48_000);

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
