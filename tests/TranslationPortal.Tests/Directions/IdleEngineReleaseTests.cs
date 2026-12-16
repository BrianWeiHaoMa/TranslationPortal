using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// The local models leave memory while the app rests (T2): ten minutes after the last route, preparation, utterance,
/// stamp or sample that needed the selected local engine ends, in off or pass-through, Directions releases it once; a
/// deselected one is still released at once; and the next route or voice sample uses it again.
/// </summary>
public sealed class IdleEngineReleaseTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    [Theory]
    [InlineData(OutgoingMode.Off)]
    [InlineData(OutgoingMode.PassThrough)]
    public void A_resting_local_engine_is_released_once_ten_minutes_after_translating_ends(OutgoingMode rest)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        Assert.True(rig.Switch(rest).Accepted);
        Rest(rig, 10 * Minute - Second);
        Assert.Empty(rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local], rig.Released);

        Rest(rig, 60 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void A_run_that_never_used_the_local_engine_releases_it_ten_minutes_after_starting()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();

        Rest(rig, 10 * Minute - Second);
        Assert.Empty(rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void Incoming_keeps_the_local_engine_until_it_is_turned_off()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.MakeIncomingReady();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.True(rig.View.Incoming.On);
        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        Assert.True(rig.SwitchIncoming(false).Accepted);
        Rest(rig, 10 * Minute - Second);
        Assert.Empty(rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void The_headphone_test_keeps_the_local_engine_until_it_ends()
    {
        using var rig = new DirectionsRig(withCable: false);
        rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        Assert.True(rig.Ask(new Intent(Intent.StopHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        Rest(rig, 10 * Minute + 2 * Second);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void A_route_being_prepared_keeps_the_local_engine_and_the_rest_starts_when_it_is_abandoned()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        preparation.Dispose();
        Rest(rig, 10 * Minute - Second);
        Assert.Empty(rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void Deselecting_the_local_engine_still_releases_it_at_once()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.Gemini.SetReady(true);

        rig.ChooseEngine(EngineName.Gemini);
        rig.Settle();

        Assert.Equal([EngineName.Local], rig.Released);
        Rest(rig, 30 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void After_an_idle_release_the_next_route_prepares_the_local_engine_again_and_keeps_it()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Rest(rig, 10 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
        var preparations = rig.Local.PreparationCount;

        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.Equal(preparations + 1, rig.Local.PreparationCount);
        rig.Hold();
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize();
        rig.Advance(Second);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Rest(rig, 30 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void After_an_idle_release_a_voice_sample_uses_the_local_engine_and_the_rest_starts_again_when_it_ends()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        Rest(rig, 10 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);

        var answer = rig.Ask(new Intent(Intent.SampleVoiceName, new Dictionary<string, string>
        {
            ["engine"] = "local",
            ["language"] = "en",
            ["voice"] = "en-voice-2",
        }));
        Assert.True(answer.Accepted, answer.Reason);
        Rest(rig, 30 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
        Assert.IsType<SynthesizeGiven>(rig.OpenStep<SynthesizeGiven>().Given);

        rig.EndSynthesize();
        Rest(rig, 10 * Minute - Second);
        Assert.Equal([EngineName.Local], rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local, EngineName.Local], rig.Released);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_choice_for_the_next_load_made_while_resting_releases_the_local_engine_at_once_and_only_once(bool set)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        Rest(rig, Minute);
        Assert.Empty(rig.Released);

        rig.Local.PendReload(set);
        rig.Settle();

        Assert.Equal([EngineName.Local], rig.Released);
        Assert.Equal(0, rig.Local.ReloadCount);
        Rest(rig, 60 * Minute);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void A_model_set_chosen_during_a_held_utterance_reloads_once_it_is_voiced_keeping_translating_and_the_conversation()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Hold();
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize();
        rig.Advance(Second);
        Assert.Equal(1, rig.View.RecentConversation.Count);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(300));
        rig.Local.PendReload(set: true);
        rig.Settle();
        Assert.Equal(0, rig.Local.ReloadCount);
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        rig.EndRecognize("左の建物に入った");
        Assert.Equal(0, rig.Local.ReloadCount);
        rig.EndTranslate("She went into the building on the left");
        Assert.Equal(0, rig.Local.ReloadCount);
        rig.EndSynthesize();
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal(1, rig.Local.ReloadCount);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        Assert.Equal(2, rig.View.RecentConversation.Count);
        Assert.Empty(rig.Released);

        // The next utterance goes to the reloaded engine with the conversation it is owed.
        rig.Hold();
        rig.EndRecognize("まだ探している");
        Assert.Equal(2, ((TranslateGiven)rig.OpenStep<TranslateGiven>().Given).Conversation.Count);
        Assert.Equal(1, rig.Local.ReloadCount);
    }

    [Fact]
    public void A_processing_choice_made_while_translating_waits_for_translating_to_end_then_releases_at_once()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Local.PendReload(set: false);
        rig.Hold();
        rig.EndRecognize("右に敵が二人いる");
        rig.EndTranslate("Two enemies on the right");
        rig.EndSynthesize();
        rig.Advance(Second);
        Rest(rig, 30 * Minute);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Empty(rig.Released);
        Assert.Equal(0, rig.Local.ReloadCount);

        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        rig.Settle();
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void A_processing_choice_waits_for_the_incoming_direction_and_the_headphone_test_to_end()
    {
        using var rig = new DirectionsRig(withCable: false);
        rig.MakeEverythingPresent();
        rig.MakeIncomingReady();
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.Local.PendReload(set: false);
        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        Assert.True(rig.SwitchIncoming(false).Accepted);
        Rest(rig, Second);
        Assert.Empty(rig.Released);
        Assert.True(rig.Ask(new Intent(Intent.StopHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        rig.Settle();
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void A_model_set_chosen_while_incoming_speech_is_in_its_steps_reloads_once_it_is_voiced()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (callApp, _) = rig.MakeIncomingReady();
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);

        callApp.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.Local.PendReload(set: true);
        rig.Settle();
        rig.EndRecognize("Where did Wraith go?");
        Assert.Equal(0, rig.Local.ReloadCount);
        rig.EndTranslate("レイスはどこへ行った？");
        Assert.Equal(0, rig.Local.ReloadCount);
        rig.EndSynthesize();
        rig.Advance(Second);

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(1, rig.Local.ReloadCount);
        Assert.True(rig.View.Incoming.On);
        Assert.Empty(rig.Released);
    }

    [Fact]
    public void A_processing_choice_waits_for_listening_to_stop()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        rig.MakeIncomingReady();
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        rig.Local.PendReload(set: false);
        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        Assert.True(rig.Settings.SetListening(false).IsSaved);
        rig.Settle();
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public void A_processing_choice_waits_for_a_voice_sample_being_synthesized()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        var answer = rig.Ask(new Intent(Intent.SampleVoiceName, new Dictionary<string, string>
        {
            ["engine"] = "local",
            ["language"] = "en",
            ["voice"] = "en-voice-2",
        }));
        Assert.True(answer.Accepted, answer.Reason);
        rig.Local.PendReload(set: false);
        Rest(rig, Minute);
        Assert.Empty(rig.Released);

        rig.EndSynthesize();
        rig.Settle();
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public async Task Startup_warmup_keeps_the_local_engine_while_loading_and_releases_ten_minutes_after_warmup_ends()
    {
        var local = new ScriptedEngine(EngineName.Local);
        local.SetReady(true);
        using var warmup = local.HoldPreparation();
        using var rig = new DirectionsRig(localEngine: local);
        await warmup.Entered.WaitAsync(TimeSpan.FromSeconds(5));

        Rest(rig, 30 * Minute);
        Assert.Empty(rig.Released);

        warmup.Finish();
        rig.WaitForView(view => !view.LocalModelsPreparing);
        Rest(rig, 10 * Minute - Second);
        Assert.Empty(rig.Released);
        Rest(rig, Second);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    [Fact]
    public async Task Deselecting_local_or_changing_its_next_load_releases_startup_warmup_once_idle()
    {
        var local = new ScriptedEngine(EngineName.Local);
        local.SetReady(true);
        using var warmup = local.HoldPreparation();
        using var rig = new DirectionsRig(localEngine: local);
        var cancelled = await warmup.Entered.WaitAsync(TimeSpan.FromSeconds(5));

        rig.Gemini.SetReady(true);
        rig.ChooseEngine(EngineName.Gemini);
        rig.Settle();

        Assert.True(cancelled.IsCancellationRequested);
        Assert.Equal([EngineName.Local], rig.Released);

        var reloaded = new ScriptedEngine(EngineName.Local);
        reloaded.SetReady(true);
        using var secondWarmup = reloaded.HoldPreparation();
        using var secondRig = new DirectionsRig(localEngine: reloaded);
        var secondCancelled = await secondWarmup.Entered.WaitAsync(TimeSpan.FromSeconds(5));

        reloaded.PendReload(set: false);
        secondRig.WaitForView(view => !view.LocalModelsPreparing);
        secondRig.Settle();

        Assert.True(secondCancelled.IsCancellationRequested);
        Assert.Equal([EngineName.Local], secondRig.Released);
    }

    // Moves the clock without capture or render, firing what Directions asked to be woken for. An intent is answered
    // before Directions' after-event judgement runs, so it settles first, before time moves.
    private static void Rest(DirectionsRig rig, TimeSpan span)
    {
        rig.Settle();
        rig.Clock.Advance(span);
        rig.Settle();
    }
}
