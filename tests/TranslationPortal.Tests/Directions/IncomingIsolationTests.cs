using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Incoming hotkey toggles on press only (G11), outgoing cancel and mode changes never touch incoming (G12),
/// shared clip-ID allocation prevents collisions, and turning incoming off never touches outgoing (G13).
/// </summary>
public sealed class IncomingIsolationTests
{
    private const int Rate = CapturedBlock.SampleRate;

    [Fact]
    public void Incoming_hotkey_toggles_once_per_press_and_ignores_release()
    {
        using var rig = new DirectionsRig();
        rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.False(rig.View.Incoming.On);

        rig.Press(HotkeyAction.Incoming);
        Assert.True(rig.View.Incoming.On);

        // Release must not toggle incoming back off.
        rig.Release(HotkeyAction.Incoming);
        Assert.True(rig.View.Incoming.On);

        rig.Press(HotkeyAction.Incoming);
        Assert.False(rig.View.Incoming.On);

        rig.Release(HotkeyAction.Incoming);
        Assert.False(rig.View.Incoming.On);
    }

    [Fact]
    public void Outgoing_cancel_and_mode_changes_leave_playing_and_waiting_incoming_utterances_untouched()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetIncomingMaximumMilliseconds(1000).IsSaved);
        rig.Settle();

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);

        // Start an outgoing utterance and two incoming utterances side by side.
        rig.Hold();
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(2 * Rate), .. new float[Rate]]);
        rig.Advance(Ms(2500));

        // Finish outgoing #1 and start voicing it on virtual mic.
        var outgoingRecognize = Assert.IsType<ScriptedStep<string>>(rig.Local.Steps.First(s => s.Given is RecognizeGiven && s.IsOpen));
        outgoingRecognize.Succeed("outgoing one");
        rig.Settle();
        rig.EndTranslate("outgoing english");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.3f, Ms(600)));

        // Finish incoming #2 and start voicing it on headphones; incoming #3 waits in recognize.
        var incomingRecognize = Assert.IsType<ScriptedStep<string>>(rig.Local.Steps.First(s => s.Given is RecognizeGiven && s.IsOpen));
        incomingRecognize.Succeed("incoming one");
        rig.Settle();
        rig.EndTranslate("受信1");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, Ms(600)));
        rig.Advance(Ms(100));

        Assert.NotNull(rig.Entry(1).Delay);
        Assert.NotNull(rig.Entry(2).Delay);

        // Cancel outgoing and leave outgoing translating: outgoing #1 is cut short, but incoming #2 and #3 continue!
        rig.Cancel();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        Assert.True(rig.View.Incoming.On);

        rig.EndRecognize("incoming two");
        rig.EndTranslate("受信2");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, Ms(200)));
        rig.Advance(Ms(1000));

        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(3).Outcome);
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
    }

    [Fact]
    public async Task Outgoing_mode_change_during_held_incoming_preparation_does_not_abandon_incoming()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);

        using var held = rig.Local.HoldPreparation();
        rig.Press(HotkeyAction.Incoming);
        await held.Entered.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(rig.View.Incoming.On);
        Assert.True(rig.View.Incoming.Pending);

        // Switching outgoing to Off must not cancel the accepted incoming request.
        rig.Press(HotkeyAction.Off);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.True(rig.View.Incoming.Pending);

        held.Finish();
        rig.WaitForView(view => view.Incoming.On);
        Assert.True(rig.View.Incoming.On);
    }

    [Fact]
    public void Turning_incoming_off_leaves_outgoing_translating_and_voicing_untouched()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);

        rig.Hold();
        rig.EndRecognize("outgoing stays");
        rig.EndTranslate("outgoing translation");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, Ms(400)));
        rig.Advance(Ms(60));

        Assert.True(rig.SwitchIncoming(false).Accepted);
        Assert.False(rig.View.Incoming.On);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);

        rig.Advance(Ms(500));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
