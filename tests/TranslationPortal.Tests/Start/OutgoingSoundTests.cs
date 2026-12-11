using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeardCues;

namespace TranslationPortal.Tests.Start;

/// <summary>Outgoing sounds at the playback endpoints through the app's composition (G6, G11, G12, G19, G21, G30, R8).</summary>
public sealed class OutgoingSoundTests
{
    private static readonly TimeSpan Observation = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData("translating", ProductSound.EnteredTranslating, true)]
    [InlineData("pass-through", ProductSound.EnteredPassThrough, true)]
    [InlineData("off", ProductSound.WentOff, true)]
    [InlineData("translating", ProductSound.EnteredTranslating, false)]
    [InlineData("pass-through", ProductSound.EnteredPassThrough, false)]
    [InlineData("off", ProductSound.WentOff, false)]
    public void Entering_each_outgoing_mode_plays_its_own_cue_for_a_key_or_page_intent(
        string mode, ProductSound sound, bool fromKey)
    {
        using var rig = new AppRig(beforeStart: setup =>
            Assert.True(setup.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved));
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.Equal("off", rig.Mode);
        if (mode != "translating")
        {
            Switch(rig, "translating", fromKey, id: 1);
            Assert.Equal("translating", rig.Mode);
            rig.Advance(Observation);
        }

        var start = headphones.Handed.Length;
        Switch(rig, mode, fromKey, id: 2);
        Assert.Equal(mode, rig.Mode);
        rig.Advance(Observation);

        AssertCableSilent(rig);
        AssertCue(sound, headphones.Handed[start..]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_refusal_plays_the_warning_for_a_key_or_page_intent(bool fromKey)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        rig.Local.SetReady(false);
        rig.Settle();

        Switch(rig, "translating", fromKey, id: 1);
        Assert.Equal("off", rig.Mode);
        AssertSetback(rig, refused: true, "engine-not-ready");
        rig.Advance(Observation);

        AssertCableSilent(rig);
        AssertCue(ProductSound.Warning, headphones.Handed);
    }

    [Theory]
    [InlineData("translating")]
    [InlineData("pass-through")]
    public void Losing_the_microphone_plays_only_the_warning_when_the_mode_goes_off(string mode)
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Switch(rig, mode, fromKey: false, id: 1);
        Assert.Equal(mode, rig.Mode);
        rig.Advance(Observation);

        var start = headphones.Handed.Length;
        microphone.Remove();
        rig.Settle();
        Assert.Equal("off", rig.Mode);
        AssertSetback(rig, refused: false, "microphone");
        rig.Advance(Observation);

        AssertCableSilent(rig);
        AssertCue(ProductSound.Warning, headphones.Handed[start..]);
    }

    [Fact]
    public void An_outgoing_failure_plays_the_failure_sound_shows_its_cause_and_only_the_next_utterance_is_voiced()
    {
        using var rig = new AppRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Switch(rig, "translating", fromKey: true, id: 1);
        Assert.Equal("translating", rig.Mode);
        rig.Advance(Observation);

        microphone.Sound = _ => 0.125f;
        for (var number = 1; number <= 2; number++)
        {
            var start = headphones.Handed.Length;
            FailTranslation(rig, number);
            rig.Advance(Observation);
            AssertCue(ProductSound.Failure, headphones.Handed[start..]);
        }

        AssertCableSilent(rig);
        Assert.Equal(2, rig.Steps.Given<RecognizeGiven>().Count);
        Assert.Equal(2, rig.Steps.Given<TranslateGiven>().Count);
        Assert.Empty(rig.Steps.Given<SynthesizeGiven>());

        rig.Hold();
        rig.Steps.EndRecognize("second utterance");
        rig.Steps.EndTranslate("The second utterance");
        var clip = Signals.Constant(0.25f, TimeSpan.FromMilliseconds(200), 48_000);
        rig.Steps.EndSynthesize(new SynthesizedClip(clip, 48_000));
        rig.Advance(Observation);

        Assert.Equal("voiced", (string?)rig.Entry(3)["outcome"]);
        Assert.Equal("failed", (string?)rig.Entry(1)["outcome"]);
        Assert.Equal("failed", (string?)rig.Entry(2)["outcome"]);
        Assert.Equal(3, rig.Steps.Given<RecognizeGiven>().Count);
        Assert.Equal(3, rig.Steps.Given<TranslateGiven>().Count);
        Assert.Single(rig.Steps.Given<SynthesizeGiven>());
        Assert.Equal(Signals.Stereo(clip), TrimSilence(rig.Cable!.HandedToEveryStream));
    }

    [Fact]
    public void The_off_cue_is_audible_while_the_translating_cue_is_still_playing()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Switch(rig, "translating", fromKey: false, id: 1);
        Assert.Equal("translating", rig.Mode);
        rig.Advance(TimeSpan.FromMilliseconds(60));
        var handedBeforeOff = headphones.Handed;
        var firstCueStart = Signals.FirstAbove(handedBeforeOff, 0f);
        var playedBeforeOff = headphones.PlayedFrames;

        Switch(rig, "off", fromKey: false, id: 2);
        Assert.Equal("off", rig.Mode);
        rig.Advance(Observation);
        AssertCableSilent(rig);

        var translating = ReferenceCue(ProductSound.EnteredTranslating);
        Assert.True(firstCueStart >= 0 && firstCueStart < playedBeforeOff, "No translating cue had begun to play before the off intent.");

        // Subtract the isolated first cue to recover the second without fixing its start to a particular render period.
        var remaining = headphones.Handed[firstCueStart..];
        Assert.True(remaining.Length >= translating.Length);
        for (var frame = 0; frame < translating.Length; frame++)
        {
            remaining[frame] -= translating[frame];
        }

        const float rounding = 0.000001f;
        AssertCue(ProductSound.WentOff, remaining, rounding);
        Assert.InRange(Signals.FirstAbove(remaining, rounding), handedBeforeOff.Length - firstCueStart, translating.Length - 1);
    }

    [Fact]
    public void Leaving_translating_during_the_monitor_copy_still_plays_the_entered_modes_cue()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetMonitorVolume(1).IsSaved);
        rig.Settle();
        rig.Tap(KeyboardKey.F9);
        rig.Advance(Observation);
        var beforeVoice = headphones.FramesHanded;

        rig.Hold();
        rig.Steps.EndRecognize("Recognized speech.");
        rig.Steps.EndTranslate("The call hears this.");
        rig.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(0.5f, Observation, 48_000), 48_000));
        rig.Acknowledge(1);
        rig.Advance(TimeSpan.FromMilliseconds(150));
        var atSwitch = headphones.FramesHanded;
        var cableAtSwitch = rig.ClipFrames().Count;
        Assert.Contains(0.5f, headphones.Handed[beforeVoice..atSwitch]);

        rig.PageAsks("off");
        rig.Advance(Observation);

        AssertCue(ProductSound.WentOff, headphones.Handed[atSwitch..]);
        Assert.Equal(cableAtSwitch, rig.ClipFrames().Count);
        Assert.Equal("cut-short", (string?)rig.Entry(1)["outcome"]);
    }

    [Fact]
    public void With_the_headphones_missing_no_outgoing_sound_reaches_the_call_or_plays_after_they_return()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        headphones.Remove();
        rig.Settle();
        Assert.True(headphones.Stream!.IsDisposed);
        var start = headphones.HandedToEveryStream.Length;

        Switch(rig, "translating", fromKey: true, id: 1);
        Assert.Equal("translating", rig.Mode);
        microphone.Sound = _ => 0.125f;
        FailTranslation(rig);
        microphone.Sound = null;
        Switch(rig, "pass-through", fromKey: true, id: 2);
        Assert.Equal("pass-through", rig.Mode);
        rig.Hold();
        Switch(rig, "off", fromKey: false, id: 3);
        Assert.Equal("off", rig.Mode);
        // The push-to-talk press cue (G30) plays only while the headphones are present, never later.
        rig.Hold();
        Switch(rig, "translating", fromKey: true, id: 4);
        Assert.Equal("translating", rig.Mode);
        microphone.Remove();
        rig.Settle();
        Assert.Equal("off", rig.Mode);
        AssertSetback(rig, refused: false, "microphone");
        Switch(rig, "translating", fromKey: true, id: 5);
        Assert.Equal("off", rig.Mode);
        AssertSetback(rig, refused: true, "microphone");
        rig.Advance(Observation);
        Assert.Equal(start, headphones.HandedToEveryStream.Length);

        headphones.Return();
        rig.Settle();
        Assert.True(headphones.Stream!.IsRunning);
        rig.Advance(Observation);

        Assert.Empty(TrimSilence(headphones.HandedToEveryStream[start..]));
        AssertCableSilent(rig);
    }

    [Fact]
    public void A_push_to_talk_key_held_into_auto_repeat_in_off_plays_the_off_sound_once()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        rig.Advance(Observation);
        var start = headphones.Handed.Length;

        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        for (var repeat = 0; repeat < 5; repeat++)
        {
            rig.Advance(TimeSpan.FromMilliseconds(100));
            rig.Keyboard.Down(KeyboardKey.F8);
            rig.Settle();
        }

        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(Observation);

        Assert.Equal("off", rig.Mode);
        AssertCue(ProductSound.WentOff, headphones.Handed[start..]);
        AssertCableSilent(rig);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Startup_and_unchanged_modes_are_silent_and_a_late_failure_after_discard_never_plays(bool cancel)
    {
        StandInEndpoint? savedHeadphones = null;
        using var rig = new AppRig(beforeStart: setup =>
        {
            savedHeadphones = setup.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
            var endpoint = savedHeadphones.Endpoint;
            Assert.True(setup.Settings.ChooseHeadphones(new DeviceChoice(endpoint.Id, endpoint.Name)).IsSaved);
        });
        var headphones = Assert.IsType<StandInEndpoint>(savedHeadphones);
        Assert.True(headphones.Stream!.IsRunning);
        var microphone = rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Advance(Observation);
        Assert.Equal("off", rig.Mode);
        rig.PageAsks("off", id: 1);
        rig.Advance(Observation);
        Assert.Empty(TrimSilence(headphones.Handed));

        if (!cancel)
        {
            Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
            rig.Settle();
        }

        Switch(rig, "translating", fromKey: true, id: 2);
        Assert.Equal("translating", rig.Mode);
        rig.Advance(Observation);
        microphone.Sound = _ => 0.125f;
        rig.Hold();
        var abandoned = rig.Steps.OpenStep<RecognizeGiven>();
        var start = headphones.Handed.Length;
        if (cancel)
        {
            rig.PageSays("""{"type":"intent","id":3,"name":"cancel","arguments":{}}""");
        }
        else
        {
            rig.PageAsks("off", id: 3);
        }

        Assert.True(abandoned.IsAbandoned);
        abandoned.Fail(FailureCause.ProviderUnreachable, "The provider could not be reached.");
        rig.Settle();
        rig.Advance(Observation);

        Assert.Equal(cancel ? "translating" : "off", rig.Mode);
        if (cancel)
        {
            // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
            Assert.Equal([1], rig.WithdrawnSent);
        }
        else
        {
            Assert.Equal("not-voiced", (string?)rig.Entry(1)["outcome"]);
        }
        // The cancel discarded the held utterance, so its own sound plays (G30); the late failure adds nothing.
        if (cancel)
        {
            AssertCue(ProductSound.Cancelled, headphones.Handed[start..]);
        }
        else
        {
            Assert.Empty(TrimSilence(headphones.Handed[start..]));
        }
        AssertCableSilent(rig);
    }

    [Fact]
    public void The_saved_silencing_applies_to_every_mode_cue_but_never_to_warning_or_failure()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        rig.Advance(Observation);
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("pass-through", rig.Mode);
        rig.Advance(Observation);
        rig.PageAsks("off", id: 1);
        Assert.Equal("off", rig.Mode);
        rig.Advance(Observation);
        Assert.Equal(-1, Signals.FirstAbove(headphones.Handed, 0));

        rig.Tap(KeyboardKey.F9);
        microphone.Sound = _ => 0.125f;
        var start = headphones.FramesHanded;
        FailTranslation(rig);
        rig.Advance(Observation);
        AssertCue(ProductSound.Failure, headphones.Handed[start..]);

        start = headphones.FramesHanded;
        microphone.Remove();
        rig.Settle();
        Assert.Equal("off", rig.Mode);
        rig.Advance(Observation);
        AssertCue(ProductSound.Warning, headphones.Handed[start..]);

        start = headphones.FramesHanded;
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("off", rig.Mode);
        AssertSetback(rig, refused: true, "microphone");
        rig.Advance(Observation);
        AssertCue(ProductSound.Warning, headphones.Handed[start..]);
        AssertCableSilent(rig);
    }

    private static StandInEndpoint ChooseHeadphones(AppRig rig)
    {
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        return headphones;
    }

    private static void Switch(AppRig rig, string mode, bool fromKey, int id)
    {
        if (fromKey)
        {
            rig.Tap(mode == "off" ? KeyboardKey.F7 : KeyboardKey.F9);
        }
        else
        {
            rig.PageAsks(mode, id);
            rig.Settle();
        }
    }

    private static void AssertSetback(AppRig rig, bool refused, string lack)
    {
        var setback = rig.View["outgoing"]!["setback"]!;
        Assert.Equal(refused, (bool)setback["refused"]!);
        Assert.Contains(lack, setback["lacked"]!.AsArray().Select(item => (string)item!));
    }

    private static void FailTranslation(AppRig rig, int number = 1)
    {
        const string sentence = "The provider could not be reached.";
        rig.Hold();
        rig.Steps.EndRecognize("first utterance");
        rig.Steps.FailStep<TranslateGiven>(FailureCause.ProviderUnreachable, sentence);
        var entry = rig.Entry(number);
        Assert.Equal("failed", (string?)entry["outcome"]);
        Assert.Equal("provider unreachable", (string?)entry["failure"]?["cause"]);
        Assert.Equal(sentence, (string?)entry["failure"]?["sentence"]);
    }

    private static void AssertCableSilent(AppRig rig)
    {
        var samples = rig.Cable!.HandedToEveryStream;
        Assert.NotEmpty(samples);
        Assert.Equal(-1, Signals.FirstAbove(samples, 0f));
    }
}
