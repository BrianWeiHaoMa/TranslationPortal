using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The lag limit as Audio enforces it at the cable (Composition Audio, a clip; G27): a clip handed in time can still
/// expire there, one that starts in time plays whole, and a headphone test is never limited (G29).
/// </summary>
public sealed class LagLimitAudioTests
{
    private const int Limit = 2000;
    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);
    private static readonly ConversationTurn Turn = new(Direction.Outgoing, "右を見て。", "Look right.");

    [Fact]
    public void A_clip_handed_in_time_that_audio_expires_is_not_voiced_once_and_stays_out_of_the_conversation()
    {
        using var rig = new DirectionsRig();
        var headphones = Start(rig, monitor: 1);
        var released = rig.Hold();
        Synthesize(rig, Clip(0.25f, 200));

        // The cable's next frame plays 20 ms after the hand-over: 10 ms past the deadline.
        rig.Advance(released + Ms(Limit - 10) - rig.Clock.Now);
        var revisions = rig.Entries.Count;
        rig.Acknowledge(1);
        Assert.Null(rig.Entry(1).Outcome);
        rig.Advance(Ms(500));
        rig.Acknowledge(1);
        rig.Directions.HandPageLoaded(1);
        rig.Settle();
        rig.Acknowledge(1);
        rig.Advance(Ms(500));

        var notVoiced = rig.Entries.Skip(revisions).Where(entry => entry.Outcome is not null).ToList();
        Assert.All(notVoiced, entry => Assert.Equal(notVoiced[0], entry));
        Assert.Equal(UtteranceOutcome.NotVoiced, notVoiced[0].Outcome);
        Assert.Null(notVoiced[0].Delay);
        Assert.Null(notVoiced[0].Failure);
        Assert.Empty(rig.ClipFrames());
        Assert.DoesNotContain(headphones.HandedToEveryStream, sample => sample != 0);

        rig.Hold();
        rig.EndRecognize("左を見て。");
        Assert.Empty(rig.EndTranslate("Look left.").Conversation);
    }

    [Fact]
    public void A_clip_that_starts_in_time_plays_whole_past_the_limit_and_enters_the_conversation()
    {
        using var rig = new DirectionsRig();
        var headphones = Start(rig, monitor: 1);
        var released = rig.Hold();
        Synthesize(rig, Clip(0.25f, 3000));

        rig.Advance(released + Ms(Limit - 500) - rig.Clock.Now);
        rig.Acknowledge(1);
        rig.Advance(TimeSpan.FromSeconds(4));

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(144_000, rig.ClipFrames().Count);
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);

        rig.Hold();
        rig.EndRecognize("左を見て。");
        Assert.Equal(new[] { Turn }, rig.EndTranslate("Look left.").Conversation);
    }

    [Fact]
    public void A_headphone_test_as_late_plays_on_the_headphones_alone()
    {
        using var rig = new DirectionsRig();
        var headphones = Start(rig, monitor: 0, translating: false);
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        var released = rig.Hold();
        Synthesize(rig, Clip(0.25f, 200));

        rig.Clock.Advance(released + Ms(Limit + 1000) - rig.Clock.Now);
        rig.Settle();
        Assert.Null(rig.Entry(1).Outcome);
        rig.Acknowledge(1);
        rig.Advance(OneSecond);

        Assert.True(rig.Entry(1).IsTest);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        Assert.Empty(rig.ClipFrames());
    }

    private static StandInEndpoint Start(DirectionsRig rig, double monitor, bool translating = true)
    {
        var headphones = rig.MakeEverythingPresentUnderLagLimit(Limit, monitor);
        if (translating)
        {
            Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        }

        return headphones;
    }

    private static void Synthesize(DirectionsRig rig, SynthesizedClip clip)
    {
        rig.EndRecognize(Turn.RecognizedText);
        rig.EndTranslate(Turn.TranslatedText!);
        rig.EndSynthesize(clip);
    }

    private static SynthesizedClip Clip(float level, int milliseconds) => new(Signals.Constant(level, Ms(milliseconds), 48_000), 48_000);

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
