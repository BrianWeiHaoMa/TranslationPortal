using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Each translated utterance is voiced on the virtual microphone whole, at the outgoing voice volume, one at a time in
/// the order spoken (G7, the "Whole, in order" entry), and only once the page has acknowledged the entry carrying the
/// very text synthesized; the entry then shows the delay from the utterance's end to the start Audio reports, and its
/// outcome (G18, the G18 and G15/G27 entries).
/// </summary>
public sealed class DirectionsVoicingTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_clip_reaches_the_virtual_microphone_whole_at_the_voice_volume_once_the_entry_carrying_its_text_is_acknowledged(bool acknowledgedBeforeSynthesisEnds)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingVoiceVolume(0.5).IsSaved);
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        var carrying = rig.Entry(1);
        Assert.Equal("Two enemies on the right", carrying.TranslatedText);

        if (acknowledgedBeforeSynthesisEnds)
        {
            rig.Acknowledge(1, carrying.Revision);
            rig.Advance(0.2 * Second);
            Assert.Empty(rig.ClipFrames());
            rig.EndSynthesize(DirectionsRig.ClipAt(0.4f, Second));
        }
        else
        {
            rig.EndSynthesize(DirectionsRig.ClipAt(0.4f, Second));
            rig.Advance(0.2 * Second);
            Assert.Empty(rig.ClipFrames());
            rig.Acknowledge(1, carrying.Revision);
        }

        rig.Advance(1.5 * Second);
        var voiced = rig.ClipFrames();
        Assert.InRange(voiced.Count, 48_000 - 100, 48_000 + 100);
        Assert.All(voiced.Skip(50).SkipLast(50), sample => Assert.Equal(0.2f, sample, 0.002f));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(Assert.Single(rig.Given<SynthesizeGiven>()).Text, rig.Entry(1).TranslatedText);
    }

    [Fact]
    public void Acknowledging_a_revision_without_the_text_one_never_published_or_another_entry_releases_nothing()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.EndRecognize("右に敵が二人いる");
        var recognized = rig.Entry(1).Revision;

        // The revision that will carry the text, acknowledged before it was published: it was not published then.
        rig.Acknowledge(1, recognized + 1);
        rig.EndTranslate("Two enemies on the right");
        var carrying = rig.Entry(1).Revision;
        Assert.Equal(recognized + 1, carrying);
        rig.EndSynthesize();

        rig.Acknowledge(1, 1);
        rig.Acknowledge(1, recognized);
        rig.Acknowledge(1, carrying + 1);
        rig.Acknowledge(2, carrying);
        rig.Advance(Second);
        Assert.Empty(rig.ClipFrames());
        Assert.Null(rig.Entry(1).Outcome);

        rig.Acknowledge(1, carrying);
        rig.Advance(Second);
        Assert.NotEmpty(rig.ClipFrames());
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
    }

    [Fact]
    public void As_soon_as_audio_reports_the_start_the_entry_shows_that_start_minus_the_release()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        var releasedAt = rig.Hold();
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.4f, 2 * Second));
        rig.Advance(0.3 * Second);
        Assert.All(rig.Entries, entry => Assert.Null(entry.Delay));
        rig.Acknowledge(1);

        rig.Advance(0.1 * Second);
        var entry = rig.Entry(1);
        Assert.Null(entry.Outcome);
        var startFrame = Signals.FirstAbove(Signals.Channel(rig.Cable!.HandedToEveryStream, 2, 0), 0.01f);
        Assert.Equal(rig.Cable.InstantOfFrame(startFrame) - releasedAt, entry.Delay);

        rig.Advance(2 * Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(entry.Delay, rig.Entry(1).Delay);
        Assert.Single(rig.Entries, revision => revision.Delay is not null && revision.Outcome is null);
    }

    [Fact]
    public void A_later_utterance_ready_and_acknowledged_first_waits_for_the_earlier_and_for_its_clip_to_end()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.Hold();
        rig.EndRecognize("一つ目");
        rig.EndTranslate("First");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.2f, Second));
        rig.EndRecognize("二つ目");
        rig.EndTranslate("Second");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.6f, 0.5 * Second));
        rig.Acknowledge(2);
        rig.Advance(Second);
        Assert.Empty(rig.ClipFrames());

        rig.Acknowledge(1);
        rig.Advance(0.5 * Second);
        Assert.DoesNotContain(rig.ClipFrames(), sample => sample > 0.3f);
        rig.Advance(2 * Second);

        var frames = Signals.Channel(rig.Cable!.HandedToEveryStream, 2, 0);
        var firstEnds = Signals.LastAbove(frames, 0.1f);
        var secondBegins = Signals.FirstAbove(frames, 0.3f);
        Assert.True(Signals.FirstAbove(frames, 0.1f) < secondBegins);
        Assert.True(frames.Skip(secondBegins).Take(firstEnds - secondBegins + 1).All(sample => sample > 0.3f), "The second clip overlapped the first.");
        Assert.True(rig.Cable.InstantOfFrame(secondBegins) > rig.Cable.InstantOfFrame(Signals.FirstAbove(frames, 0.1f)) + Second - TimeSpan.FromMilliseconds(5));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
    }

    [Fact]
    public void An_empty_clip_from_synthesize_fails_its_utterance_as_an_engine_error_and_the_next_is_voiced()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.AcknowledgeEachEntry = true;
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize(new SynthesizedClip([], 24_000));
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(FailureCause.EngineError, rig.Entry(1).Failure?.Cause);
        Assert.Empty(rig.ClipFrames());

        rig.Hold();
        rig.EndRecognize("二つ目");
        rig.EndTranslate("Second");
        rig.EndSynthesize();
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
    }

    [Fact]
    public void When_the_earlier_utterance_fails_the_later_is_voiced_without_waiting_for_it()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.AcknowledgeEachEntry = true;
        rig.Switch(OutgoingMode.Translating);
        rig.Hold();
        rig.Hold();
        rig.EndRecognize("一つ目");
        rig.FailStep<TranslateGiven>(FailureCause.ProviderUnreachable, "The provider could not be reached.");
        rig.EndRecognize("二つ目");
        rig.EndTranslate("Second");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.6f, 0.5 * Second));
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.InRange(rig.ClipFrames().Count, 24_000 - 100, 24_000 + 100);
    }
}
