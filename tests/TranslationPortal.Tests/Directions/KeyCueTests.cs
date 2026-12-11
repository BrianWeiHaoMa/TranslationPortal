using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// G30's key cues: the seventh sound for a cancel that stopped voicing or discarded an utterance, silenced with the
/// mode sounds, and a push-to-talk press in off or pass-through with no test on answered by that mode's own sound
/// whatever the silencing, once for the hold. Every one only on the headphones.
/// </summary>
public sealed class KeyCueTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_cancel_that_discards_plays_the_cancel_sound_unless_silenced(bool test, bool silenced)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetModeSoundsSilenced(silenced).IsSaved);
        rig.Settle();
        Assert.True((test ? StartTest(rig) : rig.Switch(OutgoingMode.Translating)).Accepted);
        rig.Advance(Second);
        rig.Hold();
        Assert.Single(rig.Given<RecognizeGiven>());
        var start = headphones.Handed.Length;

        rig.Cancel();
        rig.Advance(Second);

        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Contains(1, rig.Withdrawn);
        if (silenced)
        {
            Assert.Empty(HeardCues.TrimSilence(headphones.Handed[start..]));
        }
        else
        {
            HeardCues.AssertCue(ProductSound.Cancelled, headphones.Handed[start..]);
        }

        Assert.Empty(rig.ClipFrames());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cancel_after_the_clip_has_played_with_nothing_waiting_plays_nothing(bool test)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True((test ? StartTest(rig) : rig.Switch(OutgoingMode.Translating)).Accepted);
        rig.Advance(Second);
        rig.Hold();
        rig.EndRecognize("recognized");
        rig.EndTranslate("translated");
        rig.EndSynthesize();
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        var start = headphones.Handed.Length;

        rig.Cancel();
        rig.Advance(Second);

        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[start..]));
        Assert.Equal(test, rig.View.HeadphoneTest.Active);
    }

    [Theory]
    [InlineData(OutgoingMode.Off, false)]
    [InlineData(OutgoingMode.Off, true)]
    [InlineData(OutgoingMode.PassThrough, false)]
    [InlineData(OutgoingMode.PassThrough, true)]
    public void A_push_to_talk_press_outside_translating_plays_that_modes_sound_once_per_hold(OutgoingMode mode, bool silenced)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        if (mode == OutgoingMode.PassThrough)
        {
            Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        }

        Assert.True(rig.Settings.SetModeSoundsSilenced(silenced).IsSaved);
        rig.Settle();
        rig.Advance(Second);
        var sound = mode == OutgoingMode.Off ? ProductSound.WentOff : ProductSound.EnteredPassThrough;

        for (var hold = 0; hold < 2; hold++)
        {
            var start = headphones.Handed.Length;
            rig.Press(HotkeyAction.PushToTalk);
            rig.Advance(TimeSpan.FromSeconds(2));
            rig.Release(HotkeyAction.PushToTalk);
            rig.Advance(Second);
            HeardCues.AssertCue(sound, headphones.Handed[start..]);
        }

        Assert.Empty(rig.Entries);
        Assert.Empty(rig.ClipFrames());
    }

    [Fact]
    public void With_the_test_on_a_press_plays_no_mode_sound()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(StartTest(rig).Accepted);
        rig.Advance(Second);
        var start = headphones.Handed.Length;

        rig.Hold();
        rig.Advance(Second);

        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[start..]));
        Assert.True(rig.Entry(1).IsTest);
    }

    private static IntentAnswer StartTest(DirectionsRig rig) => rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>()));

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }
}
