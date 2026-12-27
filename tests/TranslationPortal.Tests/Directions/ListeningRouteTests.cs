using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeardCues;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Listening while incoming is off (G25, G18, G19, G21, G24, G5, T2): first-switch gate per run, headphone-free
/// prerequisites, engine preparation and EngineUse retention, Heard transcript and recent conversation, recognition
/// failures, and clean capture handoff between Listening and Incoming.
/// </summary>
public sealed class ListeningRouteTests
{
    private static readonly AudioFormat Mono16k = new(CapturedBlock.SampleRate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Fact]
    public void A_queued_list_cannot_overtake_the_verification_answer_for_a_new_choice()
    {
        using var rig = new DirectionsRig();
        var app = rig.AddCallApp(Discord);
        rig.AfterView = _ =>
        {
            rig.AfterView = null;
            Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
            // Queue a listing after the save, then restore verification before Directions handles the save.
            app.Info = app.Info with { AncestryKnown = false };
            rig.Edge.RaiseProcessesChanged();
            app.Info = app.Info with { AncestryKnown = true };
        };
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.WaitForView(view => view.Incoming.CallApp.State == CallAppState.Present);
        rig.Settle();
        Assert.Contains(Discord, rig.View.Incoming.CallApp.Options);
        Assert.Empty(rig.View.Incoming.CallApp.Unverified);
    }

    [Fact]
    public void Listening_does_not_hand_an_unverified_capture_to_Incoming_before_the_next_poll()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady();
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        var stream = app.LatestStream!;
        app.Info = app.Info with { AncestryKnown = false };
        var before = rig.Views.Count;
        rig.SwitchIncoming(true);
        rig.Settle();
        Assert.DoesNotContain(rig.Views.Skip(before), view => view.Incoming.On);
        Assert.True(stream.IsDisposed);
        Assert.False(rig.View.Incoming.ListeningActive);
        Assert.Equal(IncomingLacks.CallAppUnverified, rig.View.Incoming.Setback?.Lacked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_unverifiable_matching_process_stops_all_call_app_capture_until_verification(bool incoming)
    {
        using var rig = new DirectionsRig();
        var (app, _) = rig.MakeIncomingReady();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        if (!incoming)
        {
            Assert.True(rig.Settings.SetListening(true).IsSaved);
            rig.Settle();
            Assert.True(rig.SwitchIncoming(false).Accepted);
            rig.WaitForView(view => view.Incoming.ListeningActive);
        }

        var stream = app.LatestStream!;
        var parent = rig.Edge.AddProcess(40, 0, null, null, ancestryKnown: false);
        var before = rig.Views.Count;
        rig.AddCallApp(pid: 41, parentPid: 40);
        Assert.True(stream.IsDisposed);
        Assert.False(rig.View.Incoming.On);
        Assert.False(rig.View.Incoming.ListeningActive);
        Assert.Equal(IncomingLacks.CallAppUnverified, rig.View.Incoming.Lacks);
        Assert.DoesNotContain(rig.Views.Skip(before), view =>
            view.Incoming.CallApp.Unverified.Any() && view.Incoming.CallApp.State == CallAppState.Present);
        Assert.Equal(rig.View.Incoming.Lacks, incoming
            ? rig.View.Incoming.Setback?.Lacked : rig.View.Incoming.ListeningLacks);
        Assert.False(rig.SwitchIncoming(true).Accepted);
        Assert.Equal(rig.View.Incoming.Lacks, rig.View.Incoming.Setback?.Lacked);
        rig.Edge.RemoveProcess(parent);
        rig.Settle();
        Assert.Equal(IncomingLacks.None, rig.View.Incoming.Lacks);
        Assert.False(rig.View.Incoming.On);
        if (!incoming)
        {
            rig.WaitForView(view => view.Incoming.ListeningActive);
        }
        Assert.Equal(!incoming, rig.View.Incoming.ListeningActive);
    }

    [Fact]
    public void Restart_with_listening_saved_on_opens_no_capture_across_refused_switches_and_headphone_tests_until_first_committed_switch()
    {
        using var folder = new ScratchFolder();
        {
            using var first = new DirectionsRig(folder.Path) { AcknowledgeEachEntry = true };
            first.MakeEverythingPresent();
            first.MakeIncomingReady(silenceModeSounds: true);
            Assert.True(first.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
            Assert.True(first.Settings.SetListening(true).IsSaved);
            first.Settle();
        }

        // Fresh run with Listening already saved on: must open no capture until a committed user switch succeeds (G25).
        using var restarted = new DirectionsRig(folder.Path, withCable: false) { AcknowledgeEachEntry = true };
        restarted.Local.SetReady(true);
        var headphones = restarted.Edge.AddHeadphones();
        var discord = restarted.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        restarted.Settle();

        Assert.True(restarted.View.Incoming.Settings.Listening);
        Assert.False(restarted.View.Incoming.ListeningActive);
        Assert.Null(discord.LoopbackEndpoint);

        // Refused outgoing switch (microphone and virtual microphone missing) must NOT unlock listening.
        Assert.False(restarted.Switch(OutgoingMode.Translating).Accepted);
        Assert.False(restarted.View.Incoming.ListeningActive);
        Assert.Null(discord.LoopbackEndpoint);

        // Headphone test (outgoing stays Off) must NOT unlock listening.
        restarted.AddMicrophone();
        restarted.Settle();
        Assert.True(restarted.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        restarted.Hold();
        restarted.EndRecognize("テスト");
        restarted.EndTranslate("Test");
        restarted.EndSynthesize();
        restarted.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal(OutgoingMode.Off, restarted.View.Mode);
        Assert.False(restarted.View.Incoming.ListeningActive);
        Assert.Null(discord.LoopbackEndpoint);

        // Now make virtual microphone present and commit a user switch to Pass-through: unlocks listening!
        restarted.Edge.AddVirtualCable(StandInAudioEdge.Stereo48k);
        restarted.Settle();
        Assert.True(restarted.Switch(OutgoingMode.PassThrough).Accepted);
        restarted.WaitForView(view => view.Incoming.ListeningActive);
        restarted.Settle();
        Assert.True(restarted.View.Incoming.ListeningActive);
        Assert.NotNull(discord.LoopbackEndpoint);

        var headphonesBefore = headphones.HandedToEveryStream.Length;
        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        restarted.Advance(TimeSpan.FromMilliseconds(1500));
        var recognized = restarted.EndRecognize("Has your sister found her keys?");
        Assert.Equal(Language.English, recognized.Language);

        // Listening marks the entry Heard with recognized text only, no translation, no delay, and voices nothing.
        var entry = restarted.Entry(2);
        Assert.Equal(Direction.Incoming, entry.Direction);
        Assert.Equal("Has your sister found her keys?", entry.RecognizedText);
        Assert.Null(entry.TranslatedText);
        Assert.Null(entry.Delay);
        Assert.Equal(UtteranceOutcome.Heard, entry.Outcome);
        Assert.DoesNotContain(restarted.Local.Steps, step => step.Given is TranslateGiven g && g.Text == "Has your sister found her keys?");
        Assert.DoesNotContain(restarted.Local.Steps, step => step.Given is SynthesizeGiven g && g.Text == "Has your sister found her keys?");
        Assert.All(headphones.HandedToEveryStream[headphonesBefore..], sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void Listening_runs_without_headphones_or_virtual_microphone_prepares_engine_and_retains_it_in_EngineUse()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (discord, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();

        // Hold preparation so we can observe prepare() gating listening activation (G5).
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.True(rig.View.Incoming.ListeningPending);
        Assert.False(rig.View.Incoming.ListeningActive);
        Assert.Null(discord.LoopbackEndpoint);

        preparation.Finish();
        rig.WaitForView(view => view.Incoming.ListeningActive);
        rig.Settle();
        Assert.False(rig.View.Incoming.ListeningPending);
        Assert.True(rig.View.Incoming.ListeningActive);
        Assert.NotNull(discord.LoopbackEndpoint);

        // Return outgoing to Off and remove both headphones and VB-CABLE: listening keeps running (G25).
        Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        headphones.Remove();
        rig.Cable!.Remove();
        rig.Settle();

        Assert.Equal(IncomingLacks.None, rig.View.Incoming.ListeningLacks);
        Assert.True(rig.View.Incoming.ListeningActive);

        // Start a listening utterance, then switch to Gemini while it is in-flight: Local stays retained in EngineUse until it ends (T2).
        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        var openRecognize = Assert.IsType<ScriptedStep<string>>(Assert.Single(rig.Local.Steps, s => s.Given is RecognizeGiven && s.IsOpen));

        rig.Gemini.SetReady(true);
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.WaitForView(view => view.Engine == EngineName.Gemini);
        rig.Settle();
        Assert.DoesNotContain(EngineName.Local, rig.Released);

        openRecognize.Succeed("Still on local");
        rig.Settle();
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(1).Outcome);
        // Once the in-flight utterance finishes and stamps move past it, Local is released.
        rig.Advance(TimeSpan.FromSeconds(2));
        Assert.Contains(EngineName.Local, rig.Released);
    }

    [Fact]
    public void Listening_names_missing_prerequisites_and_marks_recognition_failures_with_failure_sound()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (discord, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();

        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        rig.Settle();
        Assert.True(rig.View.Incoming.ListeningActive);

        // Recognition failure marks Failed with cause, plays failure sound, and does not block subsequent listening (G19).
        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        var failStep = Assert.IsType<ScriptedStep<string>>(Assert.Single(rig.Local.Steps, s => s.Given is RecognizeGiven && s.IsOpen));
        var beforeFail = headphones.Handed.Length;
        failStep.Fail(FailureCause.EngineError, "The engine stopped with an error.");
        rig.Settle();
        rig.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(FailureCause.EngineError, rig.Entry(1).Failure?.Cause);
        AssertCue(ProductSound.IncomingFailure, Signals.Channel(headphones.Handed[beforeFail..], 2, 0), tolerance: 1e-4f);

        // Next utterance still succeeds as Heard.
        discord.LoopbackEndpoint.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.EndRecognize("Back online");
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(2).Outcome);

        // Call app exits -> Listening stops and reports CallAppNotRunning.
        rig.Edge.RemoveProcess(discord);
        rig.Settle();
        Assert.False(rig.View.Incoming.ListeningActive);
        Assert.Equal(IncomingLacks.CallAppNotRunning, rig.View.Incoming.ListeningLacks);

        // Engine offering only the profile's CallLanguage (en), not UserLanguage (ja), is sufficient for listening (G25).
        rig.Edge.AddProcess(101, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        rig.Local.SetLanguages(Language.English);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        rig.Settle();
        Assert.Equal(IncomingLacks.None, rig.View.Incoming.ListeningLacks);
        Assert.True(rig.View.Incoming.ListeningActive);

        // Engine lacking CallLanguage (en) blocks listening with EngineLanguage.
        rig.Local.SetLanguages(Language.Japanese);
        rig.Settle();
        Assert.False(rig.View.Incoming.ListeningActive);
        Assert.Equal(IncomingLacks.EngineLanguage, rig.View.Incoming.ListeningLacks);
    }

    [Fact]
    public void Listening_and_incoming_handoff_abandons_in_flight_listening_as_NotVoiced_and_resumes_listening_when_incoming_turns_off()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (discord, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();

        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        rig.Settle();
        Assert.True(rig.View.Incoming.ListeningActive);

        // Start a listening utterance and leave it in-flight in Recognizing.
        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        var inFlight = Assert.IsType<ScriptedStep<string>>(Assert.Single(rig.Local.Steps, s => s.Given is RecognizeGiven && s.IsOpen));

        // Turn Incoming On: the in-flight listening utterance is abandoned as NotVoiced without recognized text (G18, G25).
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.True(rig.View.Incoming.On);
        Assert.False(rig.View.Incoming.ListeningActive);
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        Assert.Null(rig.Entry(1).RecognizedText);

        // Late completion of the abandoned step does nothing.
        inFlight.Succeed("stale listening text");
        rig.Settle();
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        Assert.Null(rig.Entry(1).RecognizedText);

        // Incoming starts fresh capture and voices a new utterance normally.
        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.EndRecognize("Incoming hello");
        rig.EndTranslate("こんにちは");
        rig.EndSynthesize();
        rig.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);

        // Turn Incoming Off with Listening still on: Listening resumes cleanly and marks the next utterance Heard!
        Assert.True(rig.SwitchIncoming(false).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        rig.Settle();
        Assert.False(rig.View.Incoming.On);
        Assert.True(rig.View.Incoming.ListeningActive);

        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.EndRecognize("Resumed listening");
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(3).Outcome);
        Assert.Equal("Resumed listening", rig.Entry(3).RecognizedText);
        Assert.Null(rig.Entry(3).TranslatedText);
    }

    [Fact]
    public void Pending_listening_transferred_to_engine_selection_delivers_failed_preparation_once_and_retries_next_utterance()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (discord, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        rig.Gemini.SetReady(true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();

        // Hold Local's listening preparation, then switch engine to Gemini and fail Gemini's selection preparation (G5, G19).
        using var localPrep = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.True(rig.View.Incoming.ListeningPending);

        using var geminiPrep = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        rig.Settle();

        var prepError = new StepFailure(FailureCause.EngineError, "Gemini failed to prepare.");
        geminiPrep.Finish(prepError);
        rig.WaitForView(view => view.Engine == EngineName.Gemini && view.Incoming.ListeningActive);
        rig.Settle();

        // First listening utterance must fail with the selection's preparation failure without starting a second prepare.
        var beforeFail = headphones.Handed.Length;
        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.Settle();
        rig.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(prepError, rig.Entry(1).Failure);
        AssertCue(ProductSound.IncomingFailure, Signals.Channel(headphones.Handed[beforeFail..], 2, 0), tolerance: 1e-4f);

        // Second listening utterance retries prepare() off-thread and succeeds as Heard.
        discord.LoopbackEndpoint.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(TimeSpan.FromMilliseconds(1500));
        rig.Gemini.WaitForStep<RecognizeGiven>();
        rig.EndRecognize("Recovered after retry");
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(2).Outcome);
        Assert.Equal("Recovered after retry", rig.Entry(2).RecognizedText);
    }

    [Fact]
    public void Listening_to_incoming_handoff_reuses_healthy_capture_even_if_new_opens_would_fail()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (discord, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();

        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);
        rig.Settle();

        // Even if a fresh OpenCallAppCapture would be refused, handing off the already-open healthy stream succeeds cleanly.
        discord.RefusesToOpen = true;
        Assert.True(rig.SwitchIncoming(true).Accepted);
        Assert.True(rig.View.Incoming.On);
        Assert.False(rig.View.Incoming.ListeningActive);
    }
}
