using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The transcript as Directions publishes it (G18, Composition Window): each utterance one entry, numbered for the run,
/// each revision the whole entry, a text out as soon as its step ends.
/// </summary>
public sealed class DirectionsTranscriptTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void Each_revision_is_the_whole_entry_and_each_text_is_out_when_its_step_ends()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        rig.Switch(OutgoingMode.Translating);

        rig.Press(HotkeyAction.PushToTalk);
        // The whole entry carries the languages its stamp's profile (Japanese to English) recognizes and translates in (G16),
        // the engine it was stamped with, and that its sound is still being captured.
        Assert.Equal(new TranscriptEntry(1, 1, Direction.Outgoing, null, null, null, null, RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local, Capturing: true), rig.Entry(1));
        rig.Advance(0.3 * Second);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.05 * Second);

        rig.EndRecognize("右に敵が二人いる");
        Assert.Equal("右に敵が二人いる", rig.Entry(1).RecognizedText);
        Assert.Null(rig.Entry(1).TranslatedText);

        rig.EndTranslate("Two enemies on the right");
        Assert.True(rig.OpenStep<SynthesizeGiven>().IsOpen);
        Assert.Equal(
            new TranscriptEntry(1, rig.Entry(1).Revision, Direction.Outgoing, "右に敵が二人いる", "Two enemies on the right", null, null,
                RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local),
            rig.Entry(1));

        rig.EndSynthesize();
        Assert.Null(rig.Entry(1).Outcome);

        var revisions = rig.Entries.Where(entry => entry.Number == 1).Select(entry => entry.Revision).ToList();
        Assert.Equal(Enumerable.Range(1, revisions.Count), revisions);
        Assert.True(revisions.Count >= 3);
    }

    [Fact]
    public void Each_utterance_keeps_its_own_number_through_its_revisions()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        rig.Switch(OutgoingMode.Translating);

        for (var hold = 0; hold < 3; hold++)
        {
            rig.Press(HotkeyAction.PushToTalk);
            rig.Advance(0.2 * Second);
            rig.Release(HotkeyAction.PushToTalk);
            rig.Advance(0.05 * Second);
        }

        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No words were heard.");
        rig.EndRecognize("two");
        rig.EndTranslate("TWO");
        rig.EndSynthesize();
        rig.EndRecognize("three");

        Assert.Equal([1, 2, 3], rig.Entries.Select(entry => entry.Number).Distinct());
        // "An utterance in which the engine recognizes no words is not such a failure: nothing is voiced, no sound plays for it, it leaves no entry in the transcript" (G19).
        Assert.Equal([1], rig.Withdrawn);
        Assert.Equal("TWO", rig.Entry(2).TranslatedText);
        Assert.Equal("three", rig.Entry(3).RecognizedText);
        foreach (var number in new[] { 1, 2, 3 })
        {
            var revisions = rig.Entries.Where(entry => entry.Number == number).Select(entry => entry.Revision).ToList();
            Assert.Equal(Enumerable.Range(1, revisions.Count), revisions);
        }
    }
}
