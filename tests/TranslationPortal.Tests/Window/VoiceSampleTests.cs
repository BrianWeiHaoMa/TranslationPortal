using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.VoicesPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Voice samples through the composed app (G29 "Wherever the user chooses a voice, they can hear a sample of it in the
/// headphones. No test or sample reaches the virtual microphone"; the G6 entry): a sample is the engine's
/// <c>synthesize</c> of a fixed sentence in the sampled voice's language, played on the headphones only, and is not an
/// utterance (G18, G24).
/// </summary>
public sealed class VoiceSampleTests
{
    private const int PlaybackRate = 48_000;
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Theory]
    [Trait("Needs", "Browser")]
    [InlineData(1, 0.1, "100%")]
    [InlineData(0.1, 1, "10%")]
    public void A_sample_names_the_confirmed_call_level_before_playback(double outgoing, double incoming, string level)
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetOutgoingVoiceVolume(outgoing).IsSaved);
        Assert.True(app.Settings.SetIncomingVoiceVolume(incoming).IsSaved);
        app.PageLoaded();
        var page = HeadlessPage.Run([.. app.Sent.Select(HeadlessPage.Deliver), HeadlessPage.Click("nav-voices")]);
        Assert.True(page.IsShown("voice-sample-level"));
        var hint = page.TextOf("voice-sample-level");
        Assert.Contains($"Settings → Outgoing → Translated voice ({level})", hint);
        Assert.Contains("call", hint);
        Assert.Contains("Hear the translation", hint);
        Assert.Contains("headphones only", hint);
        Assert.Matches("""<button(?=[^>]*id="sample-voice-ja-ja-voice-1")[^>]*aria-describedby="voice-sample-level"[^>]*>""", page.Dom);
    }

    [Theory]
    [InlineData(1, 0.1, 0.25f)]
    [InlineData(0.1, 1, 0.025f)]
    public void A_sample_uses_the_call_level_even_for_the_incoming_language(double outgoing, double incoming, float expected)
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetOutgoingVoiceVolume(outgoing).IsSaved);
        Assert.True(app.Settings.SetIncomingVoiceVolume(incoming).IsSaved);
        app.PageLoaded();
        Assert.True(Accepted(Sample(app, "local", "ja", "ja-voice-1", id: 2)));
        app.Steps.EndSynthesize(Clip(0.25f, Second / 5));
        app.Advance(Second);
        Assert.Equal(expected, Assert.Single(Played(headphones).Distinct()));
        Assert.Empty(Signals.NonSilent(app.Cable!.HandedToEveryStream));
    }

    [Theory]
    [InlineData("off")]
    [InlineData("pass-through")]
    [InlineData("translating")]
    public void A_sample_plays_the_voice_beside_it_on_the_headphones_only_whatever_the_outgoing_mode(string mode)
    {
        using var app = NewApp();
        var microphone = app.MakeEverythingPresent(new(16_000, 1));
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();
        if (mode != "off")
        {
            Assert.True((bool)app.PageAsks(mode, id: 1)["accepted"]!);
        }

        Assert.True(Accepted(Sample(app, "local", "ja", "ja-voice-1", id: 2)));
        Assert.False((bool)Voices(app)["sample"]!["playing"]!);
        var given = app.Steps.EndSynthesize(Clip(0.25f, Second / 5));
        Assert.Equal((DirectionsPart.SampleSentence(Language.Japanese), Language.Japanese, "ja-voice-1"), (given.Text, given.Language, given.Voice));
        Assert.True((bool)Voices(app)["sample"]!["playing"]!);
        app.Advance(Second);

        Assert.Equal(PlaybackRate / 5, Played(headphones).Length);
        Assert.Empty(Signals.NonSilent(app.Cable!.HandedToEveryStream));
        Assert.Null(Voices(app)["sample"]);
        Assert.Equal("ja-voice-2", InUse(app, Language.Japanese));
        Assert.Equal("ja-voice-2", app.Settings.Current.VoiceFor(EngineName.Local, Language.Japanese));
        Assert.Empty(app.EntriesSent);
        Assert.Equal(mode, app.Mode);

        if (mode == "translating")
        {
            // The next utterance is given an empty recent conversation: the sample left no turn in it (G24).
            app.AcknowledgeEachEntry = true;
            microphone.Sound = _ => 0.25f;
            app.Hold();
            app.Steps.EndRecognize("右に敵が二人");
            Assert.Empty(app.Steps.EndTranslate("Two enemies on the right.").Conversation);
            Assert.Equal(1, (int)Assert.Single(app.EntriesSent.DistinctBy(entry => (int)entry["number"]!))["number"]!);
        }
    }

    [Fact]
    public void Each_language_is_sampled_in_its_own_sentence_and_the_English_sentence_is_English()
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();

        foreach (var (language, id) in new[] { (Language.English, 1L), (Language.Japanese, 2L), (Language.MandarinChinese, 3L) })
        {
            Assert.True(Accepted(Sample(app, "local", language.Name(), $"{language.Name()}-voice-2", id)));
            var given = app.Steps.EndSynthesize();
            Assert.Equal((DirectionsPart.SampleSentence(language), language), (given.Text, given.Language));
            app.Advance(Second);
        }

        Assert.Equal(3, app.Steps.Given<SynthesizeGiven>().Select(given => given.Text).Distinct().Count());
    }

    [Fact]
    public void A_second_sample_ends_the_first_unplayed_while_it_is_synthesized_and_stopped_while_it_plays()
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();

        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-1", id: 1)));
        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-2", id: 2)));
        var first = SynthesisOf(app, "en-voice-1");
        var second = SynthesisOf(app, "en-voice-2");
        // Superseded during its synthesis, the first step is left to end, never abandoned.
        Assert.False(first.IsAbandoned);
        first.Succeed(Clip(0.25f, Second));
        app.Settle();
        app.Advance(Second / 2);
        Assert.Empty(Played(headphones));
        Assert.Equal("en-voice-2", (string?)Voices(app)["sample"]!["voice"]);

        second.Succeed(Clip(0.5f, 2 * Second));
        app.Settle();
        app.Advance(Second / 2);
        Assert.InRange(Played(headphones).Length, PlaybackRate / 2 - PlaybackRate / 50, PlaybackRate / 2 + PlaybackRate / 50);

        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-1", id: 3)));
        app.Advance(Second);
        // The second clip was stopped by its identifier: nothing more of it was handed to the headphones.
        var playedOfSecond = Played(headphones).Length;
        Assert.InRange(playedOfSecond, 1, (int)(0.6 * PlaybackRate));
        Assert.All(Signals.NonSilent(headphones.HandedToEveryStream), sample => Assert.Equal(Played(headphones)[0], sample));

        var third = SynthesisOf(app, "en-voice-1", skip: 1);
        third.Succeed(Clip(-0.5f, Second / 5));
        app.Settle();
        app.Advance(Second);
        var heard = Played(headphones);
        Assert.Equal(playedOfSecond + PlaybackRate / 5, heard.Length);
        Assert.True(heard[^1] < 0);
        Assert.Empty(app.EntriesSent);
    }

    [Fact]
    public void While_a_sample_is_synthesized_the_hotkeys_still_switch_and_a_hold_is_captured_and_handed_to_the_engine()
    {
        using var app = NewApp();
        var microphone = app.MakeEverythingPresent(new(16_000, 1));
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-2", id: 1)));

        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
        microphone.Sound = _ => 0.25f;
        app.Hold();
        app.Local.WaitForStep<RecognizeGiven>();
        Assert.Single(app.Steps.Given<RecognizeGiven>());
        Assert.True(app.Steps.OpenStep<SynthesizeGiven>().IsOpen);
    }

    [Fact]
    public void A_sample_that_fails_says_why_and_adds_nothing_to_the_transcript()
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();

        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-2", id: 1)));
        app.Steps.FailStep<SynthesizeGiven>(FailureCause.EngineError, "The voice model stopped with an error.");
        app.Advance(Second);

        Assert.Null(Voices(app)["sample"]);
        Assert.Contains("The voice model stopped with an error.", SetbackWords(app), StringComparison.Ordinal);
        Assert.Equal("en-voice-2", (string?)Voices(app)["setback"]!["voice"]);
        Assert.Empty(app.EntriesSent);
        Assert.Empty(Played(headphones));

        // The next sample clears the reason.
        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-1", id: 2)));
        Assert.Null(Voices(app)["setback"]);
    }

    [Fact]
    public void A_sample_is_refused_without_headphones_or_a_ready_engine_and_nothing_is_synthesized()
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        app.PageLoaded();

        var answer = Sample(app, "local", "en", "en-voice-2", id: 1);
        Assert.False(Accepted(answer));
        Assert.Contains("headphones", (string?)answer["reason"], StringComparison.Ordinal);
        Assert.Contains("No headphones are chosen.", SetbackWords(app), StringComparison.Ordinal);

        app.MakeHeadphonesPresent();
        app.Local.SetReady(false);
        app.Settle();
        Assert.False(Accepted(Sample(app, "local", "en", "en-voice-2", id: 2)));
        Assert.Contains("models are not downloaded", SetbackWords(app), StringComparison.Ordinal);

        Assert.Empty(app.Steps.Given<SynthesizeGiven>());
        Assert.Empty(app.EntriesSent);
    }

    [Fact]
    public void A_sample_refused_under_one_engine_is_not_said_in_the_words_of_the_engine_selected_after_it()
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetReady(false);
        app.PageLoaded();
        Assert.False(Accepted(Sample(app, "local", "en", "en-voice-2", id: 1)));
        Assert.Contains("models are not downloaded", SetbackWords(app), StringComparison.Ordinal);

        app.Gemini.SetReady(true);
        app.PageChoosesEngine(EngineName.Gemini, id: 2);
        WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");

        // The refusal was about the local engine's voice, which the view no longer lists.
        Assert.Null(Voices(app)["setback"]);
    }

    [Fact]
    public void A_sample_in_progress_names_the_engine_of_its_voice_after_another_engine_takes_effect()
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Gemini.SetReady(true);
        app.PageLoaded();
        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-2", id: 1)));
        Assert.Equal("local", (string?)Voices(app)["sample"]!["engine"]);

        app.PageChoosesEngine(EngineName.Gemini, id: 2);
        WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");

        // The page lists Gemini's voices now; the sample still names the local engine, so no Gemini row takes its state.
        var sample = Voices(app)["sample"]!;
        Assert.Equal(("local", "en", "en-voice-2"), ((string?)sample["engine"], (string?)sample["language"], (string?)sample["voice"]));
    }

    [Theory]
    [InlineData("local", "en", "ja-voice-1")]
    [InlineData("local", "en", "a-voice-nobody-offers")]
    [InlineData("gemini", "en", "en-voice-1")]
    [InlineData("local", "fr", "en-voice-1")]
    public void A_sample_naming_a_voice_the_engine_in_effect_does_not_offer_is_refused(string engine, string language, string voice)
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Gemini.SetReady(true);
        app.PageLoaded();

        Assert.False(Accepted(Sample(app, engine, language, voice, id: 1)));
        Assert.Empty(app.Steps.Given<SynthesizeGiven>());
        Assert.Null(Voices(app)["sample"]);
    }

    [Fact]
    public void A_sample_under_the_local_engine_asks_no_other_engine()
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Gemini.SetReady(true);
        app.PageLoaded();

        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-2", id: 1)));
        app.Steps.EndSynthesize();

        Assert.Single(app.Local.Steps);
        Assert.Empty(app.Gemini.Steps);
    }

    [Fact]
    public void Headphones_lost_while_a_sample_plays_are_named_as_the_reason()
    {
        using var app = NewApp();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();

        Assert.True(Accepted(Sample(app, "local", "en", "en-voice-2", id: 1)));
        app.Steps.EndSynthesize(Clip(0.25f, 2 * Second));
        app.Advance(Second / 4);
        headphones.Remove();
        app.Advance(Second);

        Assert.Null(Voices(app)["sample"]);
        Assert.Contains("are not connected or are turned off", SetbackWords(app), StringComparison.Ordinal);
    }

    private static AppRig NewApp() => new(beforeStart: app =>
    {
        // Every outgoing gain above silent: a sample handed over as an outgoing clip, or with a monitor copy, would be heard.
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.True(app.Settings.SetMonitorVolume(0.5).IsSaved);
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        Assert.True(app.Settings.ChooseVoice(EngineName.Local, Language.Japanese, "ja-voice-2").IsSaved);
    });

    private static SynthesizedClip Clip(float level, TimeSpan length) => new(Signals.Constant(level, length, PlaybackRate), PlaybackRate);

    private static float[] Played(StandInEndpoint headphones) => Signals.NonSilent(headphones.Handed[..(int)headphones.PlayedFrames]);

    private static ScriptedStep<SynthesizedClip> SynthesisOf(AppRig app, string voice, int skip = 0) =>
        (ScriptedStep<SynthesizedClip>)app.Local.Steps.Where(step => step.Given is SynthesizeGiven given && given.Voice == voice).Skip(skip).First();
}
