using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Shared and separate incoming profiles, start-stamp isolation, chosen UserLanguage voice (G1-G4, G16, G17, G29),
/// held and failed prepare() with G19 utterance failure and retry, step failures (G5, G19), and EngineUse retention (T2).
/// </summary>
public sealed class IncomingProfileAndEngineTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly StepFailure PrepError = new(FailureCause.ProviderUnreachable, "Could not prepare engine.");

    [Fact]
    public void Shared_and_separate_incoming_profiles_stamp_languages_context_and_chosen_user_voice()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.Japanese, "ja-voice-2").IsSaved);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.MandarinChinese, "zh-voice-2").IsSaved);
        rig.Settle();

        Assert.True(rig.SwitchIncoming(true).Accepted);

        // Shared profile (Japanese user, English call): recognizes English, translates to Japanese, voices in ja-voice-2.
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        Assert.Equal(Language.English, rig.EndRecognize("shared line").Language);
        var sharedTranslate = rig.EndTranslate("共有の翻訳");
        Assert.Equal(Language.English, sharedTranslate.From);
        Assert.Equal(Language.Japanese, sharedTranslate.To);
        Assert.Equal("We are playing Apex Legends.", sharedTranslate.Context);
        var sharedSynth = rig.EndSynthesize();
        Assert.Equal(Language.Japanese, sharedSynth.Language);
        Assert.Equal("ja-voice-2", sharedSynth.Voice);
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);

        // Select a separate incoming profile (Mandarin user, English call, different context).
        var second = rig.Settings.CreateProfile("Incoming Mandarin", Language.MandarinChinese, Language.English, "Speak formal Mandarin.");
        Assert.True(second.IsSaved);
        Assert.True(rig.Settings.SelectIncomingProfile(second.ProfileId!).IsSaved);
        rig.Settle();

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        Assert.Equal(Language.English, rig.EndRecognize("separate line").Language);
        var separateTranslate = rig.EndTranslate("单独的翻译");
        Assert.Equal(Language.English, separateTranslate.From);
        Assert.Equal(Language.MandarinChinese, separateTranslate.To);
        Assert.Equal("Speak formal Mandarin.", separateTranslate.Context);
        var separateSynth = rig.EndSynthesize();
        Assert.Equal(Language.MandarinChinese, separateSynth.Language);
        Assert.Equal("zh-voice-2", separateSynth.Voice);
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);

        // Return to one shared profile: incoming goes back to Japanese.
        Assert.True(rig.Settings.SelectIncomingProfile(null).IsSaved);
        rig.Settle();
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize("back to shared");
        Assert.Equal(Language.Japanese, rig.EndTranslate("戻った").To);
        Assert.Equal("ja-voice-2", rig.EndSynthesize().Voice);
    }

    [Fact]
    public async Task Held_and_failed_prepare_enters_on_fails_first_utterance_under_G19_and_retries_on_next()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();

        using var held = rig.Local.HoldPreparation();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        await held.Entered.WaitAsync(EventWait.Limit);
        // While prepare() is held, incoming stays off and pending.
        Assert.False(rig.View.Incoming.On);
        Assert.True(rig.View.Incoming.Pending);
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);

        // Fail prepare(): incoming still enters on (not a G21 refusal), with no setback.
        held.Finish(PrepError);
        rig.WaitForView(view => view.Incoming.On);
        Assert.True(rig.View.Incoming.On);
        Assert.False(rig.View.Incoming.Pending);
        Assert.Null(rig.View.Incoming.Setback);

        // First utterance fails with preparation cause + failure sound, nothing voiced.
        var soundStart = headphones.Handed.Length;
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(PrepError, rig.Entry(1).Failure);
        Assert.Empty(rig.Local.Steps);
        rig.Advance(Ms(600));
        HeardCues.AssertCue(ProductSound.IncomingFailure, Signals.Channel(headphones.Handed[soundStart..], 2, 0), tolerance: 1e-4f);

        // Next utterance retries prepare() off-thread and succeeds normally.
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.Local.WaitForStep<RecognizeGiven>();
        rig.EndRecognize("retried");
        rig.EndTranslate("再試行");
        rig.EndSynthesize();
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
    }

    [Fact]
    public void Step_failure_marks_failed_plays_failure_sound_and_next_utterance_proceeds()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);

        var soundStart = headphones.Handed.Length;
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        // No speech is no failure (G19, NoWordsUtteranceTests); an engine error is one.
        rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "The engine stopped.");
        rig.Advance(Ms(600));

        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(FailureCause.EngineError, rig.Entry(1).Failure?.Cause);
        HeardCues.AssertCue(ProductSound.IncomingFailure, Signals.Channel(headphones.Handed[soundStart..], 2, 0), tolerance: 1e-4f);

        // Next utterance still works.
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.EndRecognize("second works");
        rig.EndTranslate("次は成功");
        rig.EndSynthesize();
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
    }

    [Fact]
    public void EngineUse_retains_local_engine_across_incoming_utterances_and_reachable_stamps_until_done()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Gemini.SetReady(true);
        rig.Settle();

        Assert.True(rig.SwitchIncoming(true).Accepted);

        // Start a local incoming utterance, then switch engine to Gemini while it is still in recognize.
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        Assert.IsType<RecognizeGiven>(Assert.Single(rig.Local.Steps).Given);

        rig.ChooseEngine(EngineName.Gemini);
        rig.Advance(Ms(100));
        // Local must NOT be released while the incoming utterance stamped with Local is still unfinished.
        Assert.Empty(rig.Released);

        // Even a non-finite call-app sample (detector error) must NOT release Local while the utterance is in flight!
        app.LoopbackEndpoint!.Feed([float.NaN, 0f, 0f, 0f]);
        rig.Advance(Ms(100));
        Assert.Empty(rig.Released);

        // Complete the Local utterance on Local (never touching Gemini).
        rig.EndRecognize("local incoming");
        rig.EndTranslate("ローカル受信");
        rig.EndSynthesize();
        Assert.Empty(rig.Released);
        rig.Advance(Ms(500));

        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Empty(rig.Gemini.Steps);
        Assert.Equal([EngineName.Local], rig.Released);
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
