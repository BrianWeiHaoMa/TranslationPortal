using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// An utterance a cancel discards before any words were recognized for it leaves no entry (G12, G18), and the cancel
/// sound still answers the cancel (G30). Leaving translating, a test's end, and the incoming direction going off are no
/// cancel: what they discard keeps its "Not voiced" mark (G12, G13, G29).
/// </summary>
public sealed class NoWordsCancelTests
{
    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    public enum CancelBy
    {
        Hotkey,
        Intent,
    }

    [Theory]
    [InlineData(CancelBy.Hotkey, false)]
    [InlineData(CancelBy.Intent, false)]
    [InlineData(CancelBy.Hotkey, true)]
    [InlineData(CancelBy.Intent, true)]
    public void A_cancel_before_any_words_leaves_no_entry_and_plays_the_cancel_sound(CancelBy by, bool released)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = TranslatingWithSounds(rig);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));
        if (released)
        {
            rig.Release(HotkeyAction.PushToTalk);
            rig.Settle();
            Assert.Single(rig.Given<RecognizeGiven>());
        }

        var soundStart = headphones.Handed.Length;
        Cancel(rig, by);
        rig.Advance(Ms(1000));

        Assert.Equal([1], rig.Withdrawn);
        Assert.DoesNotContain(rig.Entries, entry => entry.Outcome is not null);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        Assert.False(rig.View.NoSpeechHeard);
        HeardCues.AssertCue(ProductSound.Cancelled, Signals.Channel(headphones.Handed[soundStart..], 2, 0), tolerance: 1e-4f);
    }

    [Fact]
    public void A_cancel_during_a_test_hold_leaves_no_entry_and_the_test_on()
    {
        using var rig = new DirectionsRig(withCable: false) { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.Advance(Ms(1000));
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));

        var soundStart = headphones.Handed.Length;
        rig.Cancel();
        rig.Advance(Ms(1000));

        Assert.Equal([1], rig.Withdrawn);
        Assert.True(rig.View.HeadphoneTest.Active);
        HeardCues.AssertCue(ProductSound.Cancelled, Signals.Channel(headphones.Handed[soundStart..], 2, 0), tolerance: 1e-4f);
    }

    [Theory]
    [InlineData(OutgoingMode.Off)]
    [InlineData(OutgoingMode.PassThrough)]
    public void Leaving_translating_marks_a_hold_without_words_not_voiced(OutgoingMode leaveTo)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        TranslatingWithSounds(rig);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));

        Assert.True(rig.Switch(leaveTo).Accepted);
        rig.Settle();

        Assert.Empty(rig.Withdrawn);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
    }

    [Fact]
    public void Turning_the_test_off_marks_a_test_hold_without_words_not_voiced()
    {
        using var rig = new DirectionsRig(withCable: false) { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        ChooseHeadphones(rig);
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.Advance(Ms(500));
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));

        Assert.True(rig.Ask(new Intent(Intent.StopHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.Settle();

        Assert.Empty(rig.Withdrawn);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
    }

    [Fact]
    public void Turning_incoming_off_marks_an_utterance_without_words_not_voiced()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        Assert.Single(rig.Given<RecognizeGiven>());

        Assert.True(rig.SwitchIncoming(false).Accepted);
        rig.Settle();

        Assert.Empty(rig.Withdrawn);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
    }

    [Fact]
    public void A_cancel_keeps_entries_with_words_marked_cut_short_and_not_voiced_and_withdraws_only_the_one_without()
    {
        using var rig = new DirectionsRig();
        var headphones = TranslatingWithSounds(rig);
        rig.Hold();
        rig.EndRecognize("one");
        rig.EndTranslate("ONE");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, TimeSpan.FromSeconds(3)));
        rig.Acknowledge(1);
        rig.Hold();
        rig.EndRecognize("two");
        rig.Advance(Ms(100));
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));
        Assert.NotNull(rig.Entry(1).Delay);

        rig.Cancel();
        rig.Advance(Ms(1000));

        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(2).Outcome);
        Assert.Equal("two", rig.Entry(2).RecognizedText);
        Assert.Equal([3], rig.Withdrawn);
    }

    private static void Cancel(DirectionsRig rig, CancelBy by)
    {
        if (by == CancelBy.Hotkey)
        {
            rig.Cancel();
        }
        else
        {
            Assert.True(rig.Ask(Intent.Cancel()).Accepted);
        }
    }

    // No sound silenced: the mode sound has played out before the check listens.
    private static StandInEndpoint TranslatingWithSounds(DirectionsRig rig)
    {
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Ms(1500));
        return headphones;
    }

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }
}
