using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

public sealed class MonitorCompositionTests
{
    private const int Rate = 48_000;
    private const float VoiceSample = 0.5f;
    private static readonly TimeSpan WholeClip = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan WhileVoicing = TimeSpan.FromMilliseconds(150);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Only_acknowledged_synthesized_speech_is_monitored_at_its_own_volume(bool monitoring)
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        microphone.Sound = _ => 0.125f;
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(1).IsSaved);
        Assert.True(rig.Settings.SetOutgoingVoiceVolume(0.2).IsSaved);
        if (monitoring)
        {
            Assert.True(rig.Settings.SetMonitorVolume(1).IsSaved);
        }

        StartTranslating(rig);
        CompleteUtterance(rig);
        rig.Advance(TimeSpan.FromSeconds(1));

        Assert.NotEmpty(rig.ClipFrames());
        Assert.All(rig.ClipFrames(), sample => Assert.Equal(0.125f, sample));
        Assert.Empty(Signals.NonSilent(headphones.Handed));
        Assert.Null(rig.Entry(1)["delayMilliseconds"]);
        var cableBeforeAcknowledgment = rig.ClipFrames().Count;

        rig.Acknowledge(1);
        rig.Advance(TimeSpan.FromSeconds(1));

        var voice = rig.ClipFrames().Skip(cableBeforeAcknowledgment).ToArray();
        Assert.Equal(Rate * 6 / 10, voice.Length);
        Assert.All(voice, sample => Assert.Equal(VoiceSample * 0.2f, sample));
        var copy = Signals.NonSilent(headphones.Handed);
        Assert.Equal(monitoring ? voice.Length : 0, copy.Length);
        Assert.All(copy, sample => Assert.Equal(VoiceSample, sample));
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);
        Assert.Equal("The call hears this.", (string?)rig.Entry(1)["translated"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cancel_or_leaving_translating_cuts_off_both_outputs(bool cancel)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.SetMonitorVolume(1).IsSaved);
        Assert.True(rig.Settings.AssignHotkey(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        StartTranslating(rig);
        CompleteUtterance(rig);
        rig.Acknowledge(1);
        rig.Advance(WhileVoicing);
        var headphoneCount = Signals.NonSilent(headphones.Handed).Length;
        var cableCount = rig.ClipFrames().Count;
        Assert.True(headphoneCount > 0);
        Assert.True(cableCount > 0);

        if (cancel)
        {
            rig.Tap(KeyboardKey.F7);
        }
        else
        {
            rig.PageAsks("off");
        }

        rig.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(headphoneCount, Signals.NonSilent(headphones.Handed).Length);
        Assert.Equal(cableCount, rig.ClipFrames().Count);
        Assert.Equal("cut-short", (string?)rig.Entry(1)["outcome"]);
        Assert.Equal(cancel ? "translating" : "off", rig.Mode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cancel_or_leaving_translating_also_discards_a_monitor_copy_pending_after_the_cable_ends(bool cancel)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        // Reopening the cable lets the headphone callback go first in each period.
        rig.Cable!.Remove();
        rig.Cable.Return();
        Assert.True(rig.Settings.SetMonitorVolume(1).IsSaved);
        StartTranslating(rig);
        CompleteUtterance(rig, StandInAudioEdge.Period);
        rig.Acknowledge(1);
        rig.Advance(StandInAudioEdge.RenderAhead + StandInAudioEdge.Period);
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);
        Assert.Empty(Signals.NonSilent(headphones.Handed));

        if (cancel)
        {
            rig.PageSays("""{"type":"intent","id":1,"name":"cancel","arguments":{}}""");
        }
        else
        {
            rig.PageAsks("off");
        }

        rig.Advance(TimeSpan.FromSeconds(1));

        Assert.Empty(Signals.NonSilent(headphones.Handed));
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_absent_or_unplugged_monitor_does_not_change_whole_cable_playback_or_its_transcript(bool unplugMidClip)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = unplugMidClip ? rig.MakeHeadphonesPresent() : null;
        Assert.True(rig.Settings.SetMonitorVolume(1).IsSaved);
        StartTranslating(rig);
        var utteranceEnd = rig.Clock.Now + TimeSpan.FromMilliseconds(300);
        CompleteUtterance(rig);
        rig.Acknowledge(1);
        rig.Advance(WhileVoicing);
        if (headphones is not null)
        {
            Assert.NotEmpty(Signals.NonSilent(headphones.Handed));
            headphones.Remove();
            rig.Settle();
        }

        rig.Advance(TimeSpan.FromSeconds(1));

        var cable = rig.Cable!;
        var firstVoiceFrame = Signals.FirstAbove(cable.Handed, 0f) / cable.Format.Channels;
        var start = cable.Stream!.StartedAt.PlusFrames(firstVoiceFrame, Rate);
        Assert.Equal(Rate * 6 / 10, rig.ClipFrames().Count);
        Assert.Equal("voiced", (string?)rig.Entry(1)["outcome"]);
        Assert.Equal((long)Math.Round((start - utteranceEnd).TotalMilliseconds), (long?)rig.Entry(1)["delayMilliseconds"]);
    }

    [Fact]
    public void Only_a_successfully_saved_volume_changes_an_active_monitor_clip()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        StartTranslating(rig);
        CompleteUtterance(rig);
        rig.Acknowledge(1);
        rig.Advance(WhileVoicing);

        using (rig.DenyCreatingSettingsFiles())
        {
            Assert.Equal(SettingsOutcome.NotSaved, rig.Settings.SetMonitorVolume(1).Outcome);
        }

        rig.Advance(WhileVoicing);
        Assert.Empty(Signals.NonSilent(headphones.Handed));
        Assert.NotEmpty(rig.ClipFrames());

        Assert.True(rig.Settings.SetMonitorVolume(0.5).IsSaved);
        rig.Settle();
        rig.Advance(WhileVoicing);
        var heardAtHalf = Signals.NonSilent(headphones.Handed);
        Assert.NotEmpty(heardAtHalf);
        Assert.All(heardAtHalf, sample => Assert.Equal(VoiceSample * 0.5f, sample));

        Assert.True(rig.Settings.SetMonitorVolume(0).IsSaved);
        rig.Settle();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(heardAtHalf, Signals.NonSilent(headphones.Handed));
        Assert.Equal(Rate * 6 / 10, rig.ClipFrames().Count);
    }

    private static void StartTranslating(AppRig rig)
    {
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
    }

    private static void CompleteUtterance(AppRig rig, TimeSpan? duration = null)
    {
        rig.Hold();
        rig.Steps.EndRecognize("Recognized speech.");
        rig.Steps.EndTranslate("The call hears this.");
        rig.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(VoiceSample, duration ?? WholeClip, Rate), Rate));
    }

}
