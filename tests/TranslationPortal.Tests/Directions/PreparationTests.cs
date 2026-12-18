using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

public sealed class PreparationTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly StepFailure Unreachable = new(FailureCause.ProviderUnreachable, "Preparation could not reach the provider.");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_page_or_key_switch_keeps_the_old_mode_gain_and_cues_until_prepared(bool fromPassThrough)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        var priorMode = fromPassThrough ? OutgoingMode.PassThrough : OutgoingMode.Off;
        if (fromPassThrough)
        {
            Assert.True(rig.Switch(priorMode).Accepted);
        }

        microphone.Sound = _ => 0.125f;
        rig.Advance(Second);
        var cueStart = headphones.Handed.Length;
        var cableStart = rig.ClipFrames().Count;
        using var preparation = rig.Local.HoldPreparation();
        if (fromPassThrough)
        {
            rig.Press(HotkeyAction.PassThrough);
        }
        else
        {
            Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        }

        Assert.Equal(priorMode, rig.View.Mode);
        await Entered(preparation);
        var beforeActivation = rig.Clock.Now;
        rig.Hold();
        rig.Advance(Second);
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Local.Steps);
        Assert.Empty(rig.Gemini.Steps);
        Assert.Equal(fromPassThrough, rig.ClipFrames().Count > cableStart);
        // Until prepared, the press is answered by the old mode's own sound and nothing else (G30).
        HeardCues.AssertCue(fromPassThrough ? ProductSound.EnteredPassThrough : ProductSound.WentOff, headphones.Handed[cueStart..]);
        cueStart = headphones.Handed.Length;

        preparation.Finish();
        rig.WaitForView(view => view.Mode == OutgoingMode.Translating);
        rig.Directions.HandKey(HotkeyAction.PushToTalk, KeyMotion.Press, beforeActivation);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Second);
        Assert.Empty(rig.Entries);
        cableStart = rig.ClipFrames().Count;
        Assert.Contains(headphones.Handed[cueStart..], sample => sample != 0);
        rig.Hold();
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Local.Steps).Given);
        Assert.Equal(cableStart, rig.ClipFrames().Count);
    }

    [Fact]
    public async Task Holds_begun_during_selection_keep_the_local_engine_and_their_original_profile()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent(DirectionsRig.Mono16k).Sound = _ => 0.125f;
        var profile = rig.Settings.Current.SelectedProfileId!;
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Gemini.SetReady(true);
        using var preparation = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.Settle();
        Assert.Equal(EngineName.Local, rig.View.Engine);
        await Entered(preparation);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.True(rig.Settings.EditProfile(profile, "Changed", Language.MandarinChinese, Language.Japanese, "New context").IsSaved);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.WaitForView(view => view.TranslatingCarriesOwnVoice);
        Assert.True(rig.View.EngineIsLocal);
        preparation.Finish();
        rig.WaitForView(view => view.Engine == EngineName.Gemini);
        Assert.False(rig.View.EngineIsLocal);
        Assert.True(rig.View.TranslatingCarriesOwnVoice);

        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Equal(Language.Japanese, rig.EndRecognize("Original speech").Language);
        var original = rig.EndTranslate("English.");
        Assert.Equal("We are playing Apex Legends.", original.Context);
        Assert.Equal(Language.English, original.To);
        Assert.Equal("en-voice-1", rig.EndSynthesize().Voice);
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Empty(rig.Gemini.Steps);

        rig.Hold();
        var recognition = Assert.IsType<RecognizeGiven>(Assert.Single(rig.Gemini.Steps).Given);
        Assert.Equal(Language.MandarinChinese, recognition.Language);
        rig.EndRecognize("New speech");
        var changed = rig.EndTranslate("Japanese.");
        Assert.Equal("New context", changed.Context);
        Assert.Equal(Language.Japanese, changed.To);
    }

    [Fact]
    public async Task A_press_stamped_before_gemini_took_effect_keeps_its_local_choices_even_if_reported_late()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Gemini.SetReady(true);
        using var selection = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        await Entered(selection);
        var pressedAt = rig.Clock.Now;
        rig.Advance(TimeSpan.FromMilliseconds(40));
        Assert.True(rig.Settings.EditProfile(rig.Settings.Current.SelectedProfileId!, "New choices", Language.MandarinChinese, Language.English, "New context.").IsSaved);
        selection.Finish();
        rig.WaitForView(view => view.Engine == EngineName.Gemini);

        rig.Directions.HandKey(HotkeyAction.PushToTalk, KeyMotion.Press, pressedAt);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(100));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));

        Assert.Empty(rig.Gemini.Steps);
        Assert.Equal(Language.Japanese, rig.EndRecognize("Speech before selection").Language);
        Assert.Equal("We are playing Apex Legends.", rig.EndTranslate("English").Context);
    }

    [Fact]
    public async Task A_press_after_local_takes_effect_uses_local_even_before_the_new_view_is_sent()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Gemini.SetReady(true);
        rig.ChooseEngine(EngineName.Gemini);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        using var selection = rig.Local.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Local).IsSaved);
        await Entered(selection);
        // The event that started the preparation may still be publishing, which reads the languages too.
        rig.Settle();
        var pressed = new TaskCompletionSource<Instant>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Local.ReadingLanguages = () =>
        {
            rig.Local.ReadingLanguages = null;
            rig.Clock.Advance(TimeSpan.FromMilliseconds(20));
            pressed.SetResult(rig.Clock.Now);
            rig.Clock.Advance(TimeSpan.FromMilliseconds(20));
        };
        selection.Finish();
        rig.WaitForView(view => view.Engine == EngineName.Local);

        rig.Directions.HandKey(HotkeyAction.PushToTalk, KeyMotion.Press, await pressed.Task.WaitAsync(5 * Second));
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(100));
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));

        Assert.Empty(rig.Gemini.Steps);
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Local.Steps).Given);
    }

    [Fact]
    public async Task Transient_readiness_while_local_is_becoming_effective_cannot_leave_the_cloud_stamp_current()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Gemini.SetReady(true);
        rig.ChooseEngine(EngineName.Gemini);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        using var selection = rig.Local.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Local).IsSaved);
        await Entered(selection);
        // The event that started the preparation may still be publishing, which samples the readiness too.
        rig.Settle();
        rig.Local.ReadinessSampled = () =>
        {
            rig.Local.ReadinessSampled = null;
            rig.Local.SetReady(false);
            rig.Local.ReadingLanguages = () =>
            {
                rig.Local.ReadingLanguages = null;
                rig.Local.SetReady(true);
            };
        };
        selection.Finish();
        rig.WaitForView(view => view.Engine == EngineName.Local);

        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        rig.Hold();
        Assert.Empty(rig.Gemini.Steps);
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Local.Steps).Given);
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("mode")]
    [InlineData("test")]
    public async Task A_failed_preparation_fails_one_utterance_and_the_next_gets_a_new_attempt(string route)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        rig.Settle();
        var selected = route == "selection";
        var isTest = route == "test";
        var engine = selected ? rig.Gemini : rig.Local;
        if (selected)
        {
            Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
            engine.SetReady(true);
        }

        using var failed = engine.HoldPreparation();
        if (selected)
        {
            Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        }
        else
        {
            Assert.True((isTest ? StartTest(rig) : rig.Switch(OutgoingMode.Translating)).Accepted);
        }

        await Entered(failed);
        failed.Finish(Unreachable);
        rig.WaitForView(view => selected ? view.Engine == EngineName.Gemini
            : isTest ? view.HeadphoneTest.AwaitingHold : view.Mode == OutgoingMode.Translating);
        Assert.Equal(OutgoingLacks.None, rig.View.TranslatingLacks);
        rig.Advance(Second);
        Assert.All(headphones.Handed, sample => Assert.Equal(0, sample));
        rig.Hold();
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(Unreachable, rig.Entry(1).Failure);
        Assert.Equal(isTest, rig.Entry(1).IsTest);
        Assert.Single(rig.Entries, entry => entry.Outcome == UtteranceOutcome.Failed);
        Assert.Contains(headphones.Handed, sample => sample != 0);
        Assert.Empty(rig.ClipFrames());
        Assert.Empty(engine.Steps);
        Assert.Equal(1, engine.PreparationCount);

        // A test stays on after its failed utterance (G29), so every route's next hold makes the new attempt.
        using var retry = engine.HoldPreparation();
        rig.Hold();
        await Entered(retry);
        retry.Finish();
        engine.WaitForStep<RecognizeGiven>();
        rig.Settle();

        rig.EndRecognize("Second utterance");
        rig.EndTranslate("Second.");
        rig.EndSynthesize(new SynthesizedClip(Signals.Constant(0.25f, TimeSpan.FromMilliseconds(200), 48_000), 48_000));
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal(2, engine.PreparationCount);
        if (isTest)
        {
            Assert.Contains(0.25f, headphones.Handed);
            Assert.Empty(rig.ClipFrames());
        }
        else
        {
            Assert.Contains(0.25f, rig.ClipFrames());
        }
    }

    [Fact]
    public async Task A_pending_test_turned_off_is_not_turned_on_and_leaves_no_utterance()
    {
        using var rig = new DirectionsRig(withCable: false);
        rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        using var test = rig.Local.HoldPreparation();
        Assert.True(StartTest(rig).Accepted);
        Assert.False(rig.View.HeadphoneTest.AwaitingHold);
        var cancelled = await Entered(test);
        rig.Hold();
        rig.Cancel();
        Assert.False(cancelled.IsCancellationRequested);
        Assert.True(rig.Ask(new Intent("stop-headphone-test", new Dictionary<string, string>())).Accepted);
        Assert.True(cancelled.IsCancellationRequested);
        Assert.False(rig.View.HeadphoneTest.Active);
        test.Finish(Unreachable);
        rig.Hold();
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Local.Steps);

        Assert.True(StartTest(rig).Accepted);
        rig.WaitForView(view => view.HeadphoneTest.AwaitingHold);
        rig.Hold();
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Local.Steps).Given);
    }

    [Fact]
    public async Task Refusing_pass_through_without_the_cable_preserves_a_pending_headphone_test()
    {
        using var rig = new DirectionsRig(withCable: false);
        rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        using var test = rig.Local.HoldPreparation();
        Assert.True(StartTest(rig).Accepted);
        var pending = await Entered(test);

        Assert.False(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.False(pending.IsCancellationRequested);
        test.Finish();
        rig.WaitForView(view => view.HeadphoneTest.AwaitingHold);
        rig.Hold();

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.True(rig.Entry(1).IsTest);
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Local.Steps).Given);
    }

    [Fact]
    public void A_delayed_press_from_an_armed_test_cannot_become_an_outgoing_hold_after_leaving_off()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        Assert.True(StartTest(rig).Accepted);
        var pressedInTest = rig.Clock.Now;
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        rig.Directions.HandKey(HotkeyAction.PushToTalk, KeyMotion.Press, pressedInTest);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));

        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Local.Steps);
        Assert.Empty(rig.ClipFrames());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_pending_translating_switch_cannot_restore_a_mode_after_off_or_device_loss(bool loseDevice)
    {
        using var rig = new DirectionsRig();
        var microphone = rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        using var translating = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        var pending = await Entered(translating);
        if (loseDevice)
        {
            microphone.Remove();
            rig.WaitForView(view => view.Setback is { Refused: true, Lacked: OutgoingLacks.Microphone });
        }
        else
        {
            Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        }

        Assert.True(pending.IsCancellationRequested);
        rig.Advance(Second);
        Assert.Equal(loseDevice, headphones.Handed.Any(sample => sample != 0));
        var afterWarning = headphones.Handed.Length;
        if (loseDevice)
        {
            microphone.Return();
            rig.WaitForView(view => view.TranslatingLacks == OutgoingLacks.None);
        }

        translating.Finish(Unreachable);
        rig.Hold();
        rig.Advance(Second);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.ClipFrames());
        // Only the press in off is answered, by off's own sound (G30): no translating cue is restored.
        HeardCues.AssertCue(ProductSound.WentOff, headphones.Handed[afterWarning..]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_successful_new_preparation_or_cancel_replaces_an_unused_failure(bool cancel)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        using var failed = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        await Entered(failed);
        failed.Finish(Unreachable);
        rig.WaitForView(view => view.Mode == OutgoingMode.Translating);

        if (cancel)
        {
            rig.Cancel();
        }
        else
        {
            Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
            Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        }

        rig.Hold();
        rig.Local.WaitForStep<RecognizeGiven>();
        Assert.Null(rig.Entry(1).Failure);
        Assert.Equal(2, rig.Local.PreparationCount);
    }

    [Fact]
    public void Reopening_a_saved_missing_engine_shows_its_name_without_preparing_it()
    {
        using var folder = new ScratchFolder();
        Assert.True(SettingsStore.Open(folder.Path).ChooseEngine(EngineName.Gemini).IsSaved);

        using var rig = new DirectionsRig(folder.Path, engines: [EngineName.Local]);

        Assert.Equal(EngineName.Gemini, rig.View.Engine);
        Assert.False(rig.View.EngineIsLocal);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.True(rig.View.TranslatingLacks.HasFlag(OutgoingLacks.EngineNotReady));
        Assert.Equal(0, rig.Local.PreparationCount);
        Assert.Equal(0, rig.Gemini.PreparationCount);
    }

    private static IntentAnswer StartTest(DirectionsRig rig) => rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>()));

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        var endpoint = headphones.Endpoint;
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(endpoint.Id, endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }

    private static Task<CancellationToken> Entered(ScriptedPreparation preparation) => preparation.Entered.WaitAsync(Second * 5);
}
