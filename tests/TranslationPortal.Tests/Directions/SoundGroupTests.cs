using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// G30's one volume and four silencing settings, heard at the stand-in headphones: each switch alone silences exactly
/// its group (Sound effects all of them), the volume scales every one of these sounds and is never silent, and neither
/// reaches the headphones' test sound (G33) or a voiced clip (G29). Silencing the failure sound skips only the sound (G19).
/// Outgoing and test failures share one failure sound and incoming and listening failures have another; the clear-memory
/// hotkey's eighth sound is grouped with the mode sounds.
/// </summary>
public sealed class SoundGroupTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    public enum Silencing
    {
        None,
        SoundEffects,
        ModeAndCancel,
        PushToTalkPress,
        WarningsAndFailures,
    }

    public enum Occasion
    {
        EnteredTranslating,
        EnteredPassThrough,
        WentOff,
        IncomingTurnedOn,
        IncomingTurnedOff,
        Cancel,
        PressInOff,
        PressInPassThrough,
        RefusedSwitch,
        TurnedOffForALack,
        FailedUtterance,
        FailedTestUtterance,
        FailedIncomingUtterance,
        FailedListeningUtterance,
        ClearConversationHotkey,
    }

    public static TheoryData<Silencing, Occasion> EverySettingAgainstEveryOccasion()
    {
        var data = new TheoryData<Silencing, Occasion>();
        foreach (var silencing in Enum.GetValues<Silencing>())
        {
            foreach (var occasion in Enum.GetValues<Occasion>())
            {
                data.Add(silencing, occasion);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EverySettingAgainstEveryOccasion))]
    public void Each_setting_silences_exactly_its_group(Silencing silencing, Occasion occasion)
    {
        using var rig = new DirectionsRig();
        var (headphones, microphone, app) = Ready(rig);
        Silence(rig, silencing);

        var (sound, group) = Bring(rig, occasion, microphone, app, out var start, headphones);
        rig.Advance(Second);

        var heard = headphones.Handed[start..];
        if (silencing == Silencing.SoundEffects || silencing == group)
        {
            Assert.Empty(HeardCues.TrimSilence(heard));
        }
        else
        {
            HeardCues.AssertCue(sound, heard);
        }

        Assert.Empty(rig.ClipFrames());
    }

    [Fact]
    public void Silencing_them_all_keeps_the_test_sound_and_voice_samples()
    {
        using var rig = new DirectionsRig();
        var (headphones, _, _) = Ready(rig);
        foreach (var silencing in new[] { Silencing.SoundEffects, Silencing.ModeAndCancel, Silencing.PushToTalkPress, Silencing.WarningsAndFailures })
        {
            Silence(rig, silencing);
        }

        var start = headphones.Handed.Length;
        Assert.True(rig.Ask(new Intent(Intent.PlayHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.Advance(Second);
        HeardCues.AssertCue(ProductSound.HeadphonesTest, headphones.Handed[start..]);

        Assert.NotEmpty(HeardCues.TrimSilence(HearSample(rig, headphones)));
    }

    [Fact]
    public void At_the_default_volume_every_sound_plays_as_made()
    {
        foreach (var occasion in Enum.GetValues<Occasion>())
        {
            using var rig = new DirectionsRig();
            var (headphones, microphone, app) = Ready(rig);
            Assert.Equal(SettingsRules.DefaultCueVolume, rig.Settings.Current.CueVolume);

            var (sound, _) = Bring(rig, occasion, microphone, app, out var start, headphones);
            rig.Advance(Second);

            HeardCues.AssertCue(sound, headphones.Handed[start..]);
        }
    }

    [Theory]
    [InlineData(SettingsRules.MinCueVolume)]
    [InlineData(0.75)]
    [InlineData(SettingsRules.MaxCueVolume)]
    public void The_cue_volume_scales_every_sound_and_is_never_silent(double volume)
    {
        foreach (var occasion in Enum.GetValues<Occasion>())
        {
            using var rig = new DirectionsRig();
            var (headphones, microphone, app) = Ready(rig);
            Assert.True(rig.Settings.SetCueVolume(volume).IsSaved);
            rig.Settle();

            var (sound, _) = Bring(rig, occasion, microphone, app, out var start, headphones);
            rig.Advance(Second);

            var heard = HeardCues.TrimSilence(headphones.Handed[start..]);
            var made = HeardCues.ReferenceCue(sound);
            var scale = (float)(volume / SettingsRules.DefaultCueVolume);
            Assert.Equal(made.Length, heard.Length);
            Assert.All(heard.Zip(made), pair => Assert.Equal(pair.Second * scale, pair.First, 1e-6f));
            Assert.True(heard.Max(Math.Abs) > 0.01f, $"{occasion} was all but silent at the cue volume {volume}.");
        }
    }

    [Fact]
    public void The_cue_volume_leaves_the_test_sound_and_voiced_clips_as_they_are()
    {
        float[] Heard(double volume, bool sample)
        {
            using var rig = new DirectionsRig();
            var (headphones, _, _) = Ready(rig);
            Assert.True(rig.Settings.SetCueVolume(volume).IsSaved);
            rig.Settle();
            if (sample)
            {
                return HearSample(rig, headphones);
            }

            var start = headphones.Handed.Length;
            Assert.True(rig.Ask(new Intent(Intent.PlayHeadphoneTestName, new Dictionary<string, string>())).Accepted);
            rig.Advance(Second);
            return headphones.Handed[start..];
        }

        foreach (var sample in new[] { false, true })
        {
            var quiet = Heard(SettingsRules.MinCueVolume, sample);
            Assert.NotEmpty(HeardCues.TrimSilence(quiet));
            Assert.Equal(quiet, Heard(SettingsRules.MaxCueVolume, sample));
        }
    }

    [Fact]
    public void With_warnings_and_failures_silenced_a_failure_is_still_marked_and_named_and_later_utterances_go_on()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (headphones, _, _) = Ready(rig);
        Silence(rig, Silencing.WarningsAndFailures);

        rig.Local.SetReady(false);
        rig.Settle();
        var start = headphones.Handed.Length;
        Assert.False(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.Equal(new OutgoingSetback(OutgoingMode.Translating, Refused: true, OutgoingLacks.EngineNotReady), rig.View.Setback);
        rig.Local.SetReady(true);
        rig.Settle();

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Second);
        rig.Hold();
        rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "The engine could not serve this utterance.");
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(new StepFailure(FailureCause.EngineError, "The engine could not serve this utterance."), rig.Entry(1).Failure);

        rig.Hold();
        rig.EndRecognize("recognized");
        rig.EndTranslate("translated");
        rig.EndSynthesize();
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.NotEmpty(rig.ClipFrames());

        // Only the translating sound played: neither the warning nor the failure sound.
        HeardCues.AssertCue(ProductSound.EnteredTranslating, headphones.Handed[start..]);
    }

    [Fact]
    public void Failure_sounds_within_one_second_play_once_and_play_again_once_a_second_has_passed()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (headphones, _, _) = Ready(rig);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        var start = Mark(rig, headphones);

        // First failure starts the sound and opens the one-second window.
        FailTyped(rig, "one", "First failure.");
        rig.Advance(TimeSpan.FromMilliseconds(400));
        HeardCues.AssertCue(ProductSound.Failure, headphones.Handed[start..]);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);

        // Within a second: marked failed with its cause, silent, and does not extend the window.
        var duringCooldown = headphones.Handed.Length;
        FailTyped(rig, "two", "Second failure.");
        rig.Advance(TimeSpan.FromMilliseconds(590));
        rig.Clock.Advance(TimeSpan.FromMilliseconds(9));
        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[duringCooldown..]));
        Assert.Equal(new StepFailure(FailureCause.EngineError, "Second failure."), rig.Entry(2).Failure);

        // At 999 ms after the first sound: still suppressed, checked directly before time crosses one second.
        FailTyped(rig, "three", "Third failure.");
        rig.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[duringCooldown..]));
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(3).Outcome);

        // Now past one second since the first sound (even though 400 ms after the suppressed third): sounds once.
        var atSecondSound = headphones.Handed.Length;
        FailTyped(rig, "four", "Fourth failure.");
        rig.Advance(TimeSpan.FromMilliseconds(400));
        HeardCues.AssertCue(ProductSound.Failure, headphones.Handed[atSecondSound..]);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(4).Outcome);

        // Suppressed at 400 ms into the new window, then allowed at exact 1,000 ms (does not require > 1,000 ms).
        var duringSecondWindow = headphones.Handed.Length;
        FailTyped(rig, "five", "Fifth failure.");
        rig.Advance(TimeSpan.FromMilliseconds(590));
        rig.Clock.Advance(TimeSpan.FromMilliseconds(10));
        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[duringSecondWindow..]));
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(5).Outcome);

        FailTyped(rig, "six", "Sixth failure.");
        rig.Advance(TimeSpan.FromMilliseconds(400));
        HeardCues.AssertCue(ProductSound.Failure, headphones.Handed[duringSecondWindow..]);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(6).Outcome);

        // 400 ms after the sixth failure started its sound: suppressed again, and later utterances proceed as usual.
        var afterThirdSound = headphones.Handed.Length;
        FailTyped(rig, "seven", "Seventh failure.");
        rig.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[afterThirdSound..]));
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(7).Outcome);

        Assert.True(rig.Ask(new Intent(Intent.SayTextName, new Dictionary<string, string> { [Intent.SayTextText] = "eight" })).Accepted);
        rig.EndTranslate("eight translated");
        rig.EndSynthesize();
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(8).Outcome);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_one_second_failure_sound_limit_is_shared_across_directions(bool outgoingFirst)
    {
        using var rig = new DirectionsRig();
        var (headphones, _, app) = Ready(rig);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);
        // Submit the outgoing line before call-app audio arrives so both steps stay open at once and can fail in either order.
        Assert.True(rig.Ask(new Intent(Intent.SayTextName, new Dictionary<string, string> { [Intent.SayTextText] = "out" })).Accepted);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        var start = Mark(rig, headphones);

        if (outgoingFirst)
        {
            rig.FailStep<TranslateGiven>(FailureCause.EngineError, "Outgoing failed.");
            rig.Settle();
            rig.Advance(TimeSpan.FromMilliseconds(500));
            HeardCues.AssertCue(ProductSound.Failure, headphones.Handed[start..]);

            var afterFirst = headphones.Handed.Length;
            rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "Incoming failed.");
            rig.Settle();
            rig.Advance(TimeSpan.FromMilliseconds(450));
            Assert.Empty(HeardCues.TrimSilence(headphones.Handed[afterFirst..]));
        }
        else
        {
            rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "Incoming failed.");
            rig.Settle();
            rig.Advance(TimeSpan.FromMilliseconds(500));
            HeardCues.AssertCue(ProductSound.IncomingFailure, headphones.Handed[start..]);

            var afterFirst = headphones.Handed.Length;
            rig.FailStep<TranslateGiven>(FailureCause.EngineError, "Outgoing failed.");
            rig.Settle();
            rig.Advance(TimeSpan.FromMilliseconds(450));
            Assert.Empty(HeardCues.TrimSilence(headphones.Handed[afterFirst..]));
        }

        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(2).Outcome);
    }

    [Fact]
    public void Headphone_test_and_listening_failures_share_the_same_one_second_limit()
    {
        using var rig = new DirectionsRig();
        var (headphones, _, app) = Ready(rig);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();
        // Listening activates after the run's first successful switch, then stays on while outgoing is off for a test.
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.WaitForView(view => view.HeadphoneTest.Active && view.Incoming.ListeningActive);
        Assert.True(rig.Ask(new Intent(Intent.SayTextName, new Dictionary<string, string> { [Intent.SayTextText] = "test" })).Accepted);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        var start = Mark(rig, headphones);

        rig.FailStep<TranslateGiven>(FailureCause.EngineError, "Test failed.");
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(500));
        HeardCues.AssertCue(ProductSound.Failure, headphones.Handed[start..]);

        var afterFirst = headphones.Handed.Length;
        rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "Listening failed.");
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(450));
        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[afterFirst..]));
        Assert.True(rig.Entry(1).IsTest);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(2).Outcome);
    }

    [Fact]
    public void Warning_sounds_neither_suppress_nor_are_suppressed_by_the_failure_sound_limit()
    {
        using var rig = new DirectionsRig();
        var (headphones, _, _) = Ready(rig);
        Assert.True(rig.Settings.ChooseCallApp(null).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        var start = Mark(rig, headphones);

        // Failure first, then a refused incoming switch within one second: the warning still plays.
        FailTyped(rig, "before-warning", "Failed before warning.");
        rig.Advance(TimeSpan.FromMilliseconds(450));
        HeardCues.AssertCue(ProductSound.Failure, headphones.Handed[start..]);

        var warningStart = headphones.Handed.Length;
        Assert.False(rig.SwitchIncoming(true).Accepted);
        rig.Advance(Second);
        HeardCues.AssertCue(ProductSound.Warning, headphones.Handed[warningStart..]);

        // Warning first, then a failure within one second: the failure sound still plays.
        var secondWarning = headphones.Handed.Length;
        Assert.False(rig.SwitchIncoming(true).Accepted);
        rig.Advance(TimeSpan.FromMilliseconds(450));
        HeardCues.AssertCue(ProductSound.Warning, headphones.Handed[secondWarning..]);

        var afterWarning = headphones.Handed.Length;
        FailTyped(rig, "after-warning", "Failed after warning.");
        rig.Advance(Second);
        HeardCues.AssertCue(ProductSound.Failure, headphones.Handed[afterWarning..]);
    }

    [Theory]
    [InlineData(Silencing.SoundEffects)]
    [InlineData(Silencing.WarningsAndFailures)]
    [InlineData(Silencing.None)]
    public void A_silenced_or_unheard_failure_does_not_start_the_one_second_failure_sound_window(Silencing silencing)
    {
        using var rig = new DirectionsRig();
        var (headphones, _, _) = Ready(rig);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Advance(Second);

        if (silencing != Silencing.None)
        {
            Silence(rig, silencing);
        }
        else
        {
            headphones.Remove();
            rig.Settle();
        }

        var firstStart = headphones.Handed.Length;
        FailTyped(rig, "first", "First failure.");
        rig.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Empty(HeardCues.TrimSilence(headphones.Handed[firstStart..]));

        StandInEndpoint activeHeadphones;
        if (silencing == Silencing.SoundEffects)
        {
            Assert.True(rig.Settings.SetSoundEffectsSilenced(false).IsSaved);
            rig.Settle();
            activeHeadphones = headphones;
        }
        else if (silencing == Silencing.WarningsAndFailures)
        {
            Assert.True(rig.Settings.SetWarningSoundsSilenced(false).IsSaved);
            rig.Settle();
            activeHeadphones = headphones;
        }
        else
        {
            activeHeadphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
            Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(activeHeadphones.Endpoint.Id, activeHeadphones.Endpoint.Name)).IsSaved);
            rig.Settle();
        }

        // Still inside one second of the first failure, the second failure sounds because the first never started one.
        var secondStart = activeHeadphones.Handed.Length;
        FailTyped(rig, "second", "Second failure.");
        rig.Advance(Second);
        HeardCues.AssertCue(ProductSound.Failure, activeHeadphones.Handed[secondStart..]);
    }

    private static void FailTyped(DirectionsRig rig, string text, string reason)
    {
        Assert.True(rig.Ask(new Intent(Intent.SayTextName, new Dictionary<string, string> { [Intent.SayTextText] = text })).Accepted);
        rig.FailStep<TranslateGiven>(FailureCause.EngineError, reason);
        rig.Settle();
    }

    /// <summary>Everything both directions need, the headphones chosen and returned with the microphone.</summary>
    private static (StandInEndpoint Headphones, StandInEndpoint Microphone, StandInProcess CallApp) Ready(DirectionsRig rig)
    {
        var microphone = rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        var app = rig.AddCallApp();
        rig.ChooseCallApp();
        rig.Settle();
        return (headphones, microphone, app);
    }

    private static void Silence(DirectionsRig rig, Silencing silencing)
    {
        var saved = silencing switch
        {
            Silencing.None => null,
            Silencing.SoundEffects => rig.Settings.SetSoundEffectsSilenced(true),
            Silencing.ModeAndCancel => rig.Settings.SetModeSoundsSilenced(true),
            Silencing.PushToTalkPress => rig.Settings.SetPressSoundSilenced(true),
            Silencing.WarningsAndFailures => rig.Settings.SetWarningSoundsSilenced(true),
            _ => throw new ArgumentOutOfRangeException(nameof(silencing)),
        };
        Assert.True(saved?.IsSaved ?? true);
        rig.Settle();
    }

    /// <summary>
    /// Sets up the occasion, marks where the headphones stand, and brings it about; returns the sound G30 or G19 names for
    /// it and the setting that silences it alone.
    /// </summary>
    private static (ProductSound Sound, Silencing Group) Bring(
        DirectionsRig rig, Occasion occasion, StandInEndpoint microphone, StandInProcess app, out int start, StandInEndpoint headphones)
    {
        switch (occasion)
        {
            case Occasion.EnteredTranslating:
                start = Mark(rig, headphones);
                Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
                return (ProductSound.EnteredTranslating, Silencing.ModeAndCancel);
            case Occasion.EnteredPassThrough:
                start = Mark(rig, headphones);
                Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
                return (ProductSound.EnteredPassThrough, Silencing.ModeAndCancel);
            case Occasion.WentOff:
                Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
                start = Mark(rig, headphones);
                Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
                return (ProductSound.WentOff, Silencing.ModeAndCancel);
            case Occasion.IncomingTurnedOn:
                start = Mark(rig, headphones);
                Assert.True(rig.SwitchIncoming(true).Accepted);
                return (ProductSound.IncomingTurnedOn, Silencing.ModeAndCancel);
            case Occasion.IncomingTurnedOff:
                Assert.True(rig.SwitchIncoming(true).Accepted);
                start = Mark(rig, headphones);
                Assert.True(rig.SwitchIncoming(false).Accepted);
                return (ProductSound.IncomingTurnedOff, Silencing.ModeAndCancel);
            case Occasion.Cancel:
                Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
                rig.Advance(Second);
                rig.Hold();
                start = Mark(rig, headphones);
                rig.Cancel();
                return (ProductSound.Cancelled, Silencing.ModeAndCancel);
            case Occasion.PressInOff:
            case Occasion.PressInPassThrough:
                var passThrough = occasion == Occasion.PressInPassThrough;
                if (passThrough)
                {
                    Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
                }

                start = Mark(rig, headphones);
                rig.Press(HotkeyAction.PushToTalk);
                rig.Advance(Second);
                rig.Release(HotkeyAction.PushToTalk);
                return (passThrough ? ProductSound.EnteredPassThrough : ProductSound.WentOff, Silencing.PushToTalkPress);
            case Occasion.RefusedSwitch:
                rig.Local.SetReady(false);
                rig.Settle();
                start = Mark(rig, headphones);
                Assert.False(rig.Switch(OutgoingMode.Translating).Accepted);
                Assert.NotNull(rig.View.Setback);
                return (ProductSound.Warning, Silencing.WarningsAndFailures);
            case Occasion.TurnedOffForALack:
                Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
                start = Mark(rig, headphones);
                microphone.Remove();
                rig.Settle();
                rig.Advance(Second);
                Assert.Equal(OutgoingMode.Off, rig.View.Mode);
                Assert.Equal(OutgoingLacks.Microphone, rig.View.Setback!.Lacked);
                return (ProductSound.Warning, Silencing.WarningsAndFailures);
            case Occasion.FailedUtterance:
                Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
                rig.Advance(Second);
                rig.Hold();
                start = Mark(rig, headphones);
                rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "The engine could not serve this utterance.");
                rig.Settle();
                Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
                return (ProductSound.Failure, Silencing.WarningsAndFailures);
            case Occasion.FailedTestUtterance:
            case Occasion.FailedIncomingUtterance:
            case Occasion.FailedListeningUtterance:
                return BringDirectionalFailure(rig, occasion, app, out start, headphones);
            case Occasion.ClearConversationHotkey:
                start = Mark(rig, headphones);
                rig.Press(HotkeyAction.ClearConversation);
                rig.Advance(TimeSpan.FromMilliseconds(300));
                rig.Release(HotkeyAction.ClearConversation);
                return (ProductSound.ConversationEmptied, Silencing.ModeAndCancel);
            default:
                throw new ArgumentOutOfRangeException(nameof(occasion));
        }
    }

    // A failed test, incoming or listening utterance: a test's failure sounds as an outgoing one, the others as incoming ones (G19, G29, G30).
    private static (ProductSound Sound, Silencing Group) BringDirectionalFailure(
        DirectionsRig rig, Occasion occasion, StandInProcess app, out int start, StandInEndpoint headphones)
    {
        if (occasion == Occasion.FailedTestUtterance)
        {
            Assert.True(rig.Ask(new Intent("start-headphone-test", new Dictionary<string, string>())).Accepted);
            rig.WaitForView(view => view.HeadphoneTest.Active);
            rig.Advance(Second);
            rig.Hold();
            start = Mark(rig, headphones);
            rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "The engine could not serve this utterance.");
            rig.Settle();
            Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
            Assert.True(rig.Entry(1).IsTest);
            return (ProductSound.Failure, Silencing.WarningsAndFailures);
        }

        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        if (occasion == Occasion.FailedIncomingUtterance)
        {
            Assert.True(rig.SwitchIncoming(true).Accepted);
        }
        else
        {
            Assert.True(rig.Settings.SetListening(true).IsSaved);
            rig.Settle();
            Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
            rig.WaitForView(view => view.Incoming.ListeningActive);
        }

        start = Mark(rig, headphones);
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "The engine could not serve this utterance.");
        rig.Settle();
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(Direction.Incoming, rig.Entry(1).Direction);
        return (ProductSound.IncomingFailure, Silencing.WarningsAndFailures);
    }

    // Lets whatever the setup played finish first, so only the occasion's own sound follows the mark.
    private static int Mark(DirectionsRig rig, StandInEndpoint headphones)
    {
        rig.Advance(Second);
        return headphones.Handed.Length;
    }

    private static float[] HearSample(DirectionsRig rig, StandInEndpoint headphones)
    {
        var start = headphones.Handed.Length;
        var answer = rig.Ask(new Intent(Intent.SampleVoiceName, new Dictionary<string, string>
        {
            ["engine"] = "local",
            ["language"] = "en",
            ["voice"] = "en-voice-2",
        }));
        Assert.True(answer.Accepted, answer.Reason);
        rig.EndSynthesize(DirectionsRig.ClipAt(0.25f, TimeSpan.FromMilliseconds(300)));
        rig.Advance(Second);
        return headphones.Handed[start..];
    }
}
