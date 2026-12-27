using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// A headphone test requested while <c>Start translating</c> prepares supersedes the call switch without disturbing
/// Incoming or Listening on the shared preparation, a refused test leaves <c>Start translating</c> pending, and a
/// push-to-talk key held across test preparation requires release before capturing (G6, G8, G13, G21, G25, G26, G29, G30).
/// </summary>
public sealed class PendingHeadphoneTestTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_chooser_refresh_that_discovers_loss_also_cancels_a_pending_request(bool test)
    {
        using var rig = new DirectionsRig();
        var mic = rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        rig.Edge.SetDefault(EndpointFlow.Capture, mic);
        Assert.True(rig.Settings.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
        rig.Settle();
        using var preparation = rig.Local.HoldPreparation();
        Assert.True((test ? StartTest(rig) : rig.Switch(OutgoingMode.Translating)).Accepted);
        rig.Settle();
        Assert.True(test ? rig.View.HeadphoneTest.Active : rig.View.TranslatingPending);

        rig.Edge.SetDefault(EndpointFlow.Capture, null, notify: false);
        rig.ShowMicrophoneChooser();
        rig.Settle();
        Assert.False(rig.View.Microphone.Present);
        Assert.False(rig.View.HeadphoneTest.Active);
        Assert.False(rig.View.TranslatingPending);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_switch_that_needs_headphones_cannot_overtake_their_loss(bool test)
    {
        var delivery = new HeldAudioReports();
        using var rig = new DirectionsRig(audioListener: delivery.Between);
        rig.MakeEverythingPresent();
        var (_, headphones) = rig.MakeIncomingReady();
        var spare = rig.AddMicrophone("spare", "Unused");
        await delivery.WhileDelivering(spare, () =>
        {
            headphones.FailStream();
            var answer = test ? StartTest(rig) : rig.SwitchIncoming(true);
            Assert.False(answer.Accepted);
            rig.Settle();
            Assert.False(rig.View.Headphones.Present);
            Assert.False(rig.View.HeadphoneTest.Active);
            Assert.False(rig.View.Incoming.On);
        });
    }

    [Fact]
    public async Task A_headphone_loss_during_shared_preparation_is_taken_before_either_route_can_start()
    {
        var delivery = new HeldAudioReports();
        using var rig = new DirectionsRig(audioListener: delivery.Between);
        rig.MakeEverythingPresent();
        var (_, headphones) = rig.MakeIncomingReady();
        var spare = rig.AddMicrophone("spare", "Unused");
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(StartTest(rig).Accepted);
        await preparation.Entered.WaitAsync(EventWait.Limit);
        Assert.True(DirectionsRig.AnswerTo(rig.Directions.HandIntent(Intent.SwitchIncoming(true))).Accepted);
        rig.Settle();
        Assert.True(rig.View.HeadphoneTest.Active && rig.View.Incoming.Pending);
        await delivery.WhileDelivering(spare, () =>
        {
            headphones.FailStream();
            preparation.Finish();
            rig.WaitForView(view => !view.Incoming.Pending);
            Assert.False(rig.View.Incoming.On);
            Assert.False(rig.View.HeadphoneTest.Active);
            Assert.False(rig.View.Headphones.Present);
        });
    }

    [Fact]
    public async Task A_missed_headphone_loss_cancels_only_incoming_without_preparing_the_selected_engine_twice()
    {
        var delivery = new HeldAudioReports();
        using var rig = new DirectionsRig(audioListener: delivery.Between);
        rig.MakeEverythingPresent();
        var (_, headphones) = rig.MakeIncomingReady();
        var spare = rig.AddMicrophone("spare", "Unused");
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        await preparation.Entered.WaitAsync(EventWait.Limit);
        Assert.True(DirectionsRig.AnswerTo(rig.Directions.HandIntent(Intent.SwitchIncoming(true))).Accepted);
        rig.Gemini.SetReady(true);
        using var selection = rig.Gemini.HoldPreparation();
        Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        await selection.Entered.WaitAsync(EventWait.Limit);
        rig.Settle();
        Assert.True(rig.View.TranslatingPending && rig.View.Incoming.Pending);
        await delivery.WhileDelivering(spare, () =>
        {
            headphones.FailStream();
            headphones.Return();
            selection.Finish();
            rig.WaitForView(view => view.Engine == EngineName.Gemini && !view.TranslatingPending);
            Assert.False(rig.View.Incoming.On);
            Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
            Assert.Equal(1, rig.Gemini.PreparationCount);
        });
    }

    [Fact]
    public void A_listener_forwarding_public_reports_cannot_mistake_headphone_loss_for_cable_loss()
    {
        var delivery = new HeldAudioReports { PublicCallbacksOnly = true };
        using var rig = new DirectionsRig(audioListener: delivery.Between);
        rig.MakeEverythingPresent();
        var (_, headphones) = rig.MakeIncomingReady();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);

        headphones.FailStream();
        rig.Settle();
        Assert.False(rig.View.Incoming.On);
        Assert.False(rig.View.Headphones.Present);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
    }

    [Theory]
    [InlineData(OutgoingCaptureStyle.OpenMic)]
    [InlineData(OutgoingCaptureStyle.PushToTalk)]
    public async Task Accepting_a_headphone_test_while_translating_prepares_cancels_translating_and_keeps_speech_off_the_call(
        OutgoingCaptureStyle style)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var mic = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        var headphones = ChooseHeadphones(rig);
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(style).IsSaved);
        if (style == OutgoingCaptureStyle.OpenMic)
        {
            Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        }

        rig.Settle();
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        var shared = await preparation.Entered.WaitAsync(EventWait.Limit);
        Assert.True(rig.View.TranslatingPending);

        using var stillHeld = rig.Local.HoldPreparation();
        Assert.True(StartTest(rig).Accepted);
        Assert.False(shared.IsCancellationRequested);
        Assert.False(rig.View.TranslatingPending);
        Assert.True(rig.View.HeadphoneTest.Active);

        preparation.Finish();
        rig.WaitForView(view => style == OutgoingCaptureStyle.OpenMic
            ? view.HeadphoneTest.AwaitingSpeech
            : view.HeadphoneTest.AwaitingHold);

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.False(rig.View.TranslatingPending);
        // No Translating mode cue played on the headphones (G30).
        Assert.Empty(Signals.NonSilent(headphones.HandedToEveryStream));

        if (style == OutgoingCaptureStyle.OpenMic)
        {
            mic.Feed(SpeechSamples.Vowels(2 * Rate));
            rig.Advance(Ms(1200));
        }
        else
        {
            rig.Press(HotkeyAction.PushToTalk);
            mic.Sound = _ => 0.25f;
            rig.Advance(Ms(300));
            rig.Release(HotkeyAction.PushToTalk);
            rig.Advance(Ms(50));
        }

        rig.EndRecognize("こんにちは");
        rig.EndTranslate("Hello");
        rig.EndSynthesize(new SynthesizedClip(Signals.Constant(0.25f, Ms(200), 48_000), 48_000));
        rig.Advance(Second);

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.True(rig.Entry(1).IsTest);
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Contains(0.25f, headphones.HandedToEveryStream);
        // Zero original microphone samples and zero synthesized samples on VB-CABLE (G6, G26, G29).
        Assert.All(rig.Cable!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
    }

    [Theory]
    [InlineData("incoming", "finish")]
    [InlineData("incoming", "stop")]
    [InlineData("listening", "finish")]
    [InlineData("listening", "stop")]
    [InlineData("listening", "lose-headphones")]
    public async Task Superseding_pending_translating_with_a_test_preserves_shared_incoming_or_listening_even_if_test_ends(
        string sharedRoute, string testEnding)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var (_, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        if (sharedRoute == "listening")
        {
            // Unlock Listening through a committed switch first so enabling Listening joins the held preparation (G25).
            Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
            Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
        }

        using var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        var shared = await preparation.Entered.WaitAsync(EventWait.Limit);
        using var stillHeld = rig.Local.HoldPreparation();
        if (sharedRoute == "incoming")
        {
            Assert.True(DirectionsRig.AnswerTo(rig.Directions.HandIntent(Intent.SwitchIncoming(true))).Accepted);
            Assert.True(rig.View.Incoming.Pending);
        }
        else
        {
            Assert.True(rig.Settings.SetListening(true).IsSaved);
            rig.Settle();
            Assert.True(rig.View.Incoming.ListeningPending);
        }

        Assert.True(StartTest(rig).Accepted);
        Assert.False(rig.View.TranslatingPending);
        Assert.True(rig.View.HeadphoneTest.Active);

        if (testEnding == "stop")
        {
            Assert.True(StopTest(rig).Accepted);
            Assert.False(rig.View.HeadphoneTest.Active);
        }
        else if (testEnding == "lose-headphones")
        {
            headphones.Remove();
            rig.WaitForView(view => !view.HeadphoneTest.Active);
        }

        Assert.False(shared.IsCancellationRequested);
        preparation.Finish();

        if (sharedRoute == "incoming")
        {
            rig.WaitForView(view => view.Incoming.On);
        }
        else
        {
            rig.WaitForView(view => view.Incoming.ListeningActive);
        }

        rig.Settle();
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(testEnding == "finish", rig.View.HeadphoneTest.AwaitingHold);
        Assert.All(rig.Cable!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public async Task Losing_headphones_on_a_superseding_pending_test_does_not_resurrect_translating()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        var headphones = ChooseHeadphones(rig);
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        var token = await preparation.Entered.WaitAsync(EventWait.Limit);
        using var stillHeld = rig.Local.HoldPreparation();
        Assert.True(StartTest(rig).Accepted);

        headphones.Remove();
        rig.WaitForView(view => !view.HeadphoneTest.Active);
        Assert.True(token.IsCancellationRequested);
        Assert.False(rig.View.TranslatingPending);

        preparation.Finish();
        rig.Settle();
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.False(rig.View.HeadphoneTest.Active);
    }

    [Fact]
    public async Task A_refused_headphone_test_leaves_pending_translating_alive()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        // No headphones chosen: StartHeadphoneTest must refuse without clearing TranslatingRequested (G21).
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        var pending = await preparation.Entered.WaitAsync(EventWait.Limit);

        using var stillHeld = rig.Local.HoldPreparation();
        var refusal = StartTest(rig);
        Assert.False(refusal.Accepted);
        Assert.False(pending.IsCancellationRequested);
        Assert.True(rig.View.TranslatingPending);
        Assert.False(rig.View.HeadphoneTest.Active);

        preparation.Finish();
        rig.WaitForView(view => view.Mode == OutgoingMode.Translating);
        Assert.False(rig.View.TranslatingPending);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Holding_push_to_talk_across_test_activation_requires_release_before_capturing(bool holdPastActivation)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        ChooseHeadphones(rig);
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(StartTest(rig).Accepted);
        await preparation.Entered.WaitAsync(EventWait.Limit);

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(100));
        if (!holdPastActivation)
        {
            rig.Release(HotkeyAction.PushToTalk);
            rig.Advance(Ms(50));
        }

        preparation.Finish();
        rig.WaitForView(view => view.HeadphoneTest.AwaitingHold);

        Assert.Equal(holdPastActivation, rig.View.HeadphoneTest.ReleaseHoldFirst);
        Assert.Empty(rig.Entries);
        Assert.Empty(rig.Local.Steps);

        if (holdPastActivation)
        {
            rig.Advance(Ms(200));
            Assert.Empty(rig.Entries);
            Assert.Empty(rig.Local.Steps);

            rig.Release(HotkeyAction.PushToTalk);
            rig.WaitForView(view => !view.HeadphoneTest.ReleaseHoldFirst);
            Assert.True(rig.View.HeadphoneTest.AwaitingHold);
            Assert.Empty(rig.Entries);
        }

        rig.Hold();
        Assert.Single(rig.Given<RecognizeGiven>());
        Assert.True(rig.Entry(1).IsTest);
    }

    [Fact]
    public async Task Shared_activation_keeps_incoming_pending_until_incoming_turns_on()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        rig.MakeIncomingReady(silenceModeSounds: true);
        using var preparation = rig.Local.HoldPreparation();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        await preparation.Entered.WaitAsync(EventWait.Limit);
        using var stillHeld = rig.Local.HoldPreparation();
        Assert.True(DirectionsRig.AnswerTo(rig.Directions.HandIntent(Intent.SwitchIncoming(true))).Accepted);
        var viewsBeforeFinish = rig.Views.Count;

        preparation.Finish();
        rig.WaitForView(view => view.Mode == OutgoingMode.Translating && view.Incoming.On);

        var activationViews = rig.Views.Skip(viewsBeforeFinish).ToList();
        Assert.NotEmpty(activationViews);
        Assert.All(activationViews, view => Assert.True(view.Incoming.On || view.Incoming.Pending));
    }

    private static IntentAnswer StartTest(DirectionsRig rig) => rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>()));

    private static IntentAnswer StopTest(DirectionsRig rig) => rig.Ask(new Intent(Intent.StopHeadphoneTestName, new Dictionary<string, string>()));

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private static StandInEndpoint ChooseHeadphones(DirectionsRig rig)
    {
        var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();
        return headphones;
    }
}
