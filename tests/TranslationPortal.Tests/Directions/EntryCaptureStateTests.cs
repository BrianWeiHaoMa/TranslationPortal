using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Outgoing, incoming, and listening entries say whether their sound is still being captured, which only Directions
/// knows (R1): from press or speech onset until release or detection completion, across page reloads and maximum-length
/// splits, and cleared on withdrawal, stop, or outcome (G10, G12, G13, G18, G19, G25).
/// </summary>
public sealed class EntryCaptureStateTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private static (StandInProcess CallApp, StandInEndpoint Headphones) StartIncomingOrListening(
        DirectionsRig rig, bool listeningOnly, int pauseMs = 400, int maxMs = 2000)
    {
        rig.MakeEverythingPresent();
        var (app, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(pauseMs).IsSaved);
        Assert.True(rig.Settings.SetIncomingMaximumMilliseconds(maxMs).IsSaved);
        if (listeningOnly)
        {
            Assert.True(rig.Settings.SetListening(true).IsSaved);
            rig.Settle();
            Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
            rig.WaitForView(view => view.Incoming.ListeningActive);
        }
        else
        {
            rig.Settle();
            Assert.True(rig.SwitchIncoming(true).Accepted);
        }

        rig.Settle();
        return (app, headphones);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hold_entry_is_capturing_until_the_release_and_then_awaits_recognition(bool test)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        if (test)
        {
            var headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
            Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
            rig.Settle();
            Assert.True(rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>())).Accepted);
        }
        else
        {
            Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        }

        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.3 * Second);
        Assert.True(rig.Entry(1).Capturing);
        Assert.Equal(test, rig.Entry(1).IsTest);

        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(0.05 * Second);

        var released = rig.Entry(1);
        Assert.False(released.Capturing);
        Assert.Null(released.Outcome);
        Assert.Null(released.RecognizedText);
    }

    [Fact]
    public void A_cancelled_hold_entry_is_no_longer_capturing()
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(0.3 * Second);

        rig.Cancel();

        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        // Its capturing entry leaves the transcript rather than being revised.
        Assert.Equal([1], rig.Withdrawn);
        Assert.Single(rig.Entries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Incoming_and_listening_entries_open_capturing_replay_capturing_and_clear_when_detection_completes(bool listeningOnly)
    {
        using var rig = new DirectionsRig();
        var (app, headphones) = StartIncomingOrListening(rig, listeningOnly, pauseMs: 400, maxMs: 2000);
        var headphonesBefore = headphones.HandedToEveryStream.Length;

        app.LoopbackEndpoint!.Feed(SpeechSamples.Vowels(Rate));
        rig.Advance(TimeSpan.FromMilliseconds(400));

        var capturing = rig.Entry(1);
        Assert.Equal(Direction.Incoming, capturing.Direction);
        Assert.True(capturing.Capturing);
        Assert.Null(capturing.Outcome);
        Assert.Null(capturing.RecognizedText);
        Assert.Empty(rig.Local.Steps);

        // Reloading the page mid-capture replays the live capturing state (G18).
        var countBeforeReload = rig.Entries.Count;
        rig.Directions.HandPageLoaded(1);
        rig.Settle();
        Assert.True(rig.Entries.Count > countBeforeReload);
        Assert.True(rig.Entry(1).Capturing);

        // Once pause completes detection, Capturing clears before recognition returns.
        app.LoopbackEndpoint.Feed(new float[Rate]);
        rig.Advance(TimeSpan.FromMilliseconds(1200));

        var recognizing = rig.Entry(1);
        Assert.False(recognizing.Capturing);
        Assert.Null(recognizing.Outcome);
        Assert.Null(recognizing.RecognizedText);
        Assert.Single(rig.Local.Steps, step => step.Given is RecognizeGiven && step.IsOpen);

        rig.EndRecognize("Watch out on the left");
        if (listeningOnly)
        {
            Assert.Equal(UtteranceOutcome.Heard, rig.Entry(1).Outcome);
            Assert.False(rig.Entry(1).Capturing);
            Assert.All(headphones.HandedToEveryStream[headphonesBefore..], sample => Assert.Equal(0f, sample));
        }
        else
        {
            rig.EndTranslate("左に気をつけて");
            rig.EndSynthesize(DirectionsRig.ClipAt(0.3f, TimeSpan.FromMilliseconds(200)));
            // Acknowledgment gate holds headphone voicing until the page acknowledges the translated revision (G18).
            rig.Advance(TimeSpan.FromMilliseconds(100));
            Assert.All(headphones.HandedToEveryStream[headphonesBefore..], sample => Assert.Equal(0f, sample));

            rig.Acknowledge(1);
            rig.Advance(TimeSpan.FromMilliseconds(400));
            Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
            Assert.False(rig.Entry(1).Capturing);
            Assert.NotEmpty(Signals.NonSilent(headphones.HandedToEveryStream[headphonesBefore..]));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Incoming_and_listening_max_length_split_clears_first_entry_capturing_and_opens_second_capturing(bool listeningOnly)
    {
        using var rig = new DirectionsRig();
        var (app, _) = StartIncomingOrListening(rig, listeningOnly, pauseMs: 500, maxMs: 1000);

        app.LoopbackEndpoint!.Feed(SpeechSamples.Vowels(2 * Rate));
        rig.Advance(TimeSpan.FromMilliseconds(1400));

        Assert.False(rig.Entry(1).Capturing);
        Assert.Null(rig.Entry(1).Outcome);
        Assert.Single(rig.Local.Steps, step => step.Given is RecognizeGiven && step.IsOpen);

        var second = rig.Entry(2);
        Assert.Equal(Direction.Incoming, second.Direction);
        Assert.True(second.Capturing);
        Assert.Null(second.Outcome);

        app.LoopbackEndpoint.Feed(new float[Rate]);
        rig.Advance(TimeSpan.FromMilliseconds(1200));

        Assert.False(rig.Entry(2).Capturing);
        Assert.Null(rig.Entry(2).Outcome);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Incoming_and_listening_capturing_entries_withdraw_on_no_speech_and_mark_not_voiced_when_stopped(bool listeningOnly)
    {
        using var rig = new DirectionsRig();
        var (app, headphones) = StartIncomingOrListening(rig, listeningOnly, pauseMs: 300, maxMs: 2000);
        var headphonesBefore = headphones.HandedToEveryStream.Length;

        // 1. No-speech recognition withdraws cleanly with no sound (G18, G19).
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        rig.Advance(TimeSpan.FromMilliseconds(1200));
        Assert.False(rig.Entry(1).Capturing);
        rig.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No speech.");
        Assert.Equal([1], rig.Withdrawn);
        Assert.All(headphones.HandedToEveryStream[headphonesBefore..], sample => Assert.Equal(0f, sample));

        // 2. Stopping Incoming or Listening mid-capture marks the capturing entry NotVoiced and clears Capturing.
        app.LoopbackEndpoint.Feed(SpeechSamples.Vowels(Rate));
        rig.Advance(TimeSpan.FromMilliseconds(400));
        Assert.True(rig.Entry(2).Capturing);

        if (listeningOnly)
        {
            Assert.True(rig.Settings.SetListening(false).IsSaved);
            rig.Settle();
        }
        else
        {
            Assert.True(rig.SwitchIncoming(false).Accepted);
        }

        var stopped = rig.Entry(2);
        Assert.Equal(UtteranceOutcome.NotVoiced, stopped.Outcome);
        Assert.False(stopped.Capturing);
        Assert.Equal(listeningOnly ? null : NotVoicedReason.Ended, stopped.WhyNotVoiced);
    }
}
