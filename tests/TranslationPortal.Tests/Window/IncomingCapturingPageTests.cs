using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OperatedPageSession;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Operated headless Edge checks for live Capturing → Recognizing transitions on Incoming and Listening utterances:
/// ongoing call-app speech renders "Capturing" / "Capturing…" across page reloads and maximum-length splits, moves to
/// "Recognizing" / "Recognizing…" once detection completes before recognition returns, withdraws cleanly on no speech,
/// marks Not voiced when stopped mid-capture, keeps Listening silent, and gates Incoming voicing on page acknowledgment
/// (G10, G13, G18, G19, G25).
/// </summary>
public sealed class IncomingCapturingPageTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Incoming_and_Listening_speech_renders_Capturing_across_reload_and_max_split_then_Recognizing_and_gates_voicing(
        bool listeningOnly)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName,
            format: new AudioFormat(Rate, 1));
        Assert.True(app.Settings.SetIncomingPauseMilliseconds(400).IsSaved);
        Assert.True(app.Settings.SetIncomingMaximumMilliseconds(1000).IsSaved);
        if (listeningOnly)
        {
            Assert.True(app.Settings.SetListening(true).IsSaved);
        }

        app.PageLoaded();
        app.Settle();
        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        // 1. Start Incoming or Listening via real pointer clicks and begin call-app speech.
        var initial = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            if (listeningOnly)
            {
                page.ClickId("outgoing-pass-through");
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
                app.WaitForView(view => (bool)view["incoming"]!["listeningActive"]!);
                DeliverNew(app, page, ref sentCursor);
            }
            else
            {
                page.ClickId("incoming-on");
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
                app.WaitForView(view => (bool)view["incoming"]!["on"]!);
                DeliverNew(app, page, ref sentCursor);
            }

            discord.LoopbackEndpoint!.Feed(SpeechSamples.Vowels(3 * Rate / 2));
            app.Advance(TimeSpan.FromMilliseconds(400));
            DeliverNew(app, page, ref sentCursor);

            return (Outcome: page.TextOf("entry-1-outcome"), Placeholder: page.TextOf("entry-1-placeholder"));
        });

        Assert.Equal("Capturing", initial.Outcome);
        Assert.Equal("Capturing…", initial.Placeholder);

        // 2. Reload the page mid-capture and continue through max-length split, no-speech withdrawal, pause, and outcome.
        var reloadStart = app.Sent.Count;
        app.PageLoaded();
        app.Settle();
        var reloadedSentCursor = app.Sent.Count;
        var reloadedIntentCursor = 0;

        var afterReload = OperateAtCssViewport(1280, 800, [.. app.Sent.Skip(reloadStart).Select(Deliver)], "", page =>
        {
            var replayedOutcome = page.TextOf("entry-1-outcome");
            var replayedPlaceholder = page.TextOf("entry-1-placeholder");

            // Continue past 1 s maximum length: #1 moves to Recognizing while #2 opens Capturing (G10).
            app.Advance(TimeSpan.FromMilliseconds(900));
            DeliverNew(app, page, ref reloadedSentCursor);
            var splitFirstOutcome = page.TextOf("entry-1-outcome");
            var splitFirstPlaceholder = page.TextOf("entry-1-placeholder");
            var splitSecondOutcome = page.TextOf("entry-2-outcome");
            var splitSecondPlaceholder = page.TextOf("entry-2-placeholder");

            // End #1 with no speech: withdraws cleanly with no failure sound (G18, G19).
            var soundBeforeNoSpeech = headphones.HandedToEveryStream.Length;
            app.Steps.FailStep<RecognizeGiven>(FailureCause.NoSpeech, "No speech.");
            app.Advance(TimeSpan.FromMilliseconds(100));
            DeliverNew(app, page, ref reloadedSentCursor);
            var firstWithdrawn = page.Evaluate<bool>("document.getElementById('entry-1') === null");
            var soundOnNoSpeech = Signals.NonSilent(headphones.HandedToEveryStream[soundBeforeNoSpeech..]);

            // Pause completes #2 detection: transitions Capturing -> Recognizing before recognition returns.
            discord.LoopbackEndpoint!.Feed(new float[Rate]);
            app.Advance(TimeSpan.FromMilliseconds(1200));
            DeliverNew(app, page, ref reloadedSentCursor);
            var secondRecognizingOutcome = page.TextOf("entry-2-outcome");
            var secondRecognizingPlaceholder = page.TextOf("entry-2-placeholder");

            var soundBeforeOutcome = headphones.HandedToEveryStream.Length;
            app.Steps.EndRecognize("Push right now");
            if (listeningOnly)
            {
                app.Advance(TimeSpan.FromMilliseconds(200));
                DeliverNew(app, page, ref reloadedSentCursor);
                var heardOutcome = page.TextOf("entry-2-outcome");
                var heardText = page.TextOf("entry-2-recognized");
                var soundInListening = Signals.NonSilent(headphones.HandedToEveryStream[soundBeforeOutcome..]);

                // Turning Listening off mid-capture on a new utterance marks it Not voiced (not stuck Capturing).
                discord.LoopbackEndpoint.Feed(SpeechSamples.Vowels(Rate));
                app.Advance(TimeSpan.FromMilliseconds(400));
                DeliverNew(app, page, ref reloadedSentCursor);
                Assert.Equal("Capturing", page.TextOf("entry-3-outcome"));
                Assert.True(app.Settings.SetListening(false).IsSaved);
                app.Settle();
                DeliverNew(app, page, ref reloadedSentCursor);
                Assert.Equal("Not voiced", page.TextOf("entry-3-outcome"));

                return (
                    replayedOutcome, replayedPlaceholder, splitFirstOutcome, splitFirstPlaceholder,
                    splitSecondOutcome, splitSecondPlaceholder, firstWithdrawn, soundOnNoSpeech,
                    secondRecognizingOutcome, secondRecognizingPlaceholder,
                    FinalOutcome: heardOutcome, FinalText: heardText,
                    SilentBeforeAck: soundInListening, SoundAfterAck: soundInListening);
            }
            else
            {
                app.Steps.EndTranslate("今すぐ押そう");
                app.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(0.3f, TimeSpan.FromMilliseconds(200), 48_000), 48_000));
                app.Advance(TimeSpan.FromMilliseconds(150));
                // Before page acknowledgment reaches the host, headphones stay silent (G18).
                var silentBeforeAck = Signals.NonSilent(headphones.HandedToEveryStream[soundBeforeOutcome..]);

                AcknowledgeEntry(app, page, 2, ref reloadedSentCursor);
                var voicedOutcome = page.TextOf("entry-2-outcome");
                var voicedText = page.TextOf("entry-2-translated");
                var soundAfterAck = Signals.NonSilent(headphones.HandedToEveryStream[soundBeforeOutcome..]);

                // Turning Incoming off mid-capture on a new utterance marks it Not voiced (not stuck Capturing).
                discord.LoopbackEndpoint.Feed(SpeechSamples.Vowels(Rate));
                app.Advance(TimeSpan.FromMilliseconds(400));
                DeliverNew(app, page, ref reloadedSentCursor);
                Assert.Equal("Capturing", page.TextOf("entry-3-outcome"));
                page.ClickId("incoming-off");
                AnswerLatestIntents(app, page, ref reloadedIntentCursor, ref reloadedSentCursor);
                Assert.Equal("Not voiced", page.TextOf("entry-3-outcome"));

                return (
                    replayedOutcome, replayedPlaceholder, splitFirstOutcome, splitFirstPlaceholder,
                    splitSecondOutcome, splitSecondPlaceholder, firstWithdrawn, soundOnNoSpeech,
                    secondRecognizingOutcome, secondRecognizingPlaceholder,
                    FinalOutcome: voicedOutcome, FinalText: voicedText,
                    SilentBeforeAck: silentBeforeAck, SoundAfterAck: soundAfterAck);
            }
        });

        Assert.Equal("Capturing", afterReload.replayedOutcome);
        Assert.Equal("Capturing…", afterReload.replayedPlaceholder);
        Assert.Equal("Recognizing", afterReload.splitFirstOutcome);
        Assert.Equal("Recognizing…", afterReload.splitFirstPlaceholder);
        Assert.Equal("Capturing", afterReload.splitSecondOutcome);
        Assert.Equal("Capturing…", afterReload.splitSecondPlaceholder);
        Assert.True(afterReload.firstWithdrawn);
        Assert.Empty(afterReload.soundOnNoSpeech);
        Assert.Equal("Recognizing", afterReload.secondRecognizingOutcome);
        Assert.Equal("Recognizing…", afterReload.secondRecognizingPlaceholder);
        Assert.Empty(afterReload.SilentBeforeAck);
        if (listeningOnly)
        {
            Assert.Equal("Heard", afterReload.FinalOutcome);
            Assert.Equal("Push right now", afterReload.FinalText);
        }
        else
        {
            Assert.Equal("Voiced", afterReload.FinalOutcome);
            Assert.Equal("今すぐ押そう", afterReload.FinalText);
            Assert.NotEmpty(afterReload.SoundAfterAck);
        }
    }
}
