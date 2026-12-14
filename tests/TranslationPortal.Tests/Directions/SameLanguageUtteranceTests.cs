using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Utterances under a same-language profile, one whose user's language and call's language are the same (G17): an
/// outgoing utterance or a test is voiced as it was recognized with no translation, its entry showing the recognized
/// text alone and released only once the page acknowledged it (G18); an incoming one is recognized and marked heard,
/// never voiced (G13, G15, G19); each judged by the profile it was stamped with (G16), and entering the recent
/// conversation as G24 says.
/// </summary>
public sealed class SameLanguageUtteranceTests
{
    private const int Rate = CapturedBlock.SampleRate;

    [Fact]
    public void An_outgoing_utterance_is_voiced_as_recognized_in_the_chosen_voice_on_the_virtual_microphone_with_its_monitor_copy()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = rig.MakeEverythingPresentUnderLagLimit(null, monitor: 0.5);
        SelectProfile(rig, "Japanese only", Language.Japanese, Language.Japanese);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.Japanese, "ja-voice-2").IsSaved);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        rig.Hold();
        Assert.Equal(Language.Japanese, rig.EndRecognize("右に敵が二人いる").Language);
        Assert.Equal(new SynthesizeGiven("右に敵が二人いる", Language.Japanese, "ja-voice-2"), rig.EndSynthesize());
        rig.Advance(Ms(400));

        Assert.Equal([typeof(RecognizeGiven), typeof(SynthesizeGiven)], rig.Local.Steps.Select(step => step.Given.GetType()));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.NotEmpty(rig.ClipFrames());
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        AssertRecognizedTextAlone(rig, 1, Language.Japanese, "右に敵が二人いる");
    }

    [Fact]
    public void A_headphone_test_is_voiced_as_recognized_in_the_headphones_only_and_marked_a_test()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = rig.MakeEverythingPresentUnderLagLimit(null);
        SelectProfile(rig, "English only", Language.English, Language.English);
        Assert.True(rig.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
        rig.Settle();

        Assert.True(StartTest(rig).Accepted);
        rig.Hold();
        Assert.Equal(Language.English, rig.EndRecognize("Testing one two").Language);
        Assert.Equal(new SynthesizeGiven("Testing one two", Language.English, "en-voice-2"), rig.EndSynthesize());
        rig.Advance(Ms(400));

        Assert.Empty(rig.Given<TranslateGiven>());
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.True(rig.Entry(1).IsTest);
        Assert.Contains(headphones.HandedToEveryStream, sample => sample != 0);
        Assert.Empty(rig.ClipFrames());
        AssertRecognizedTextAlone(rig, 1, Language.English, "Testing one two");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_clip_waits_for_the_acknowledgment_of_the_revision_carrying_the_recognized_text(bool isTest)
    {
        using var rig = new DirectionsRig();
        var headphones = rig.MakeEverythingPresentUnderLagLimit(null);
        SelectProfile(rig, "Japanese only", Language.Japanese, Language.Japanese);
        StartUtterance(rig, isTest);
        var opened = rig.Entry(1).Revision;
        rig.EndRecognize("気をつけて");
        var carrying = rig.Entries.First(entry => entry.Number == 1 && entry.RecognizedText is not null).Revision;
        rig.EndSynthesize();

        rig.Advance(Ms(300));
        rig.Acknowledge(1, opened);
        rig.Advance(Ms(300));
        rig.Acknowledge(1, carrying + 1);
        rig.Advance(Ms(300));
        Assert.Null(rig.Entry(1).Outcome);
        Assert.Null(rig.Entry(1).Delay);
        Assert.Empty(rig.ClipFrames());
        Assert.DoesNotContain(headphones.HandedToEveryStream, sample => sample != 0);

        rig.Acknowledge(1, carrying);
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.Equal(isTest, rig.ClipFrames().Count == 0);
        AssertRecognizedTextAlone(rig, 1, Language.Japanese, "気をつけて");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void After_a_reload_the_acknowledgment_of_the_entry_sent_again_releases_the_clip(bool isTest)
    {
        using var rig = new DirectionsRig();
        rig.MakeEverythingPresentUnderLagLimit(null);
        SelectProfile(rig, "Japanese only", Language.Japanese, Language.Japanese);
        StartUtterance(rig, isTest);
        rig.EndRecognize("気をつけて");
        rig.EndSynthesize();
        rig.Advance(Ms(300));
        Assert.Null(rig.Entry(1).Outcome);

        var sent = rig.Entries.Count;
        rig.Directions.HandPageLoaded(1);
        rig.Settle();
        Assert.Contains(rig.Entries.Skip(sent), entry => entry is { Number: 1, RecognizedText: "気をつけて" });

        rig.Acknowledge(1);
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
    }

    [Fact]
    public void Each_utterance_follows_the_profile_it_began_under_through_a_selection_and_an_edit()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        var pair = rig.Settings.Current.SelectedProfileId!;
        var same = CreateProfile(rig, "Japanese only", Language.Japanese, Language.Japanese);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        // Begun under Japanese-to-English, finished after Japanese-to-Japanese is selected: still translated.
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));
        Assert.True(rig.Settings.SelectProfile(same).IsSaved);
        rig.Settle();
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));
        rig.EndRecognize("一つ目");
        Assert.Equal(Language.English, rig.EndTranslate("First").To);
        Assert.Equal(new SynthesizeGiven("First", Language.English, "en-voice-1"), rig.EndSynthesize());
        rig.Advance(Ms(400));

        // Begun under Japanese-to-Japanese, finished after Japanese-to-English is selected: voiced as recognized.
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));
        Assert.True(rig.Settings.SelectProfile(pair).IsSaved);
        rig.Settle();
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));
        rig.EndRecognize("二つ目");
        Assert.Equal(new SynthesizeGiven("二つ目", Language.Japanese, "ja-voice-1"), rig.EndSynthesize());
        rig.Advance(Ms(400));
        Assert.Single(rig.Given<TranslateGiven>());

        // An edit to equal languages made mid-hold applies from the next utterance.
        rig.Press(HotkeyAction.PushToTalk);
        rig.Advance(Ms(300));
        Assert.True(rig.Settings.EditProfile(pair, "Apex – Japanese", Language.Japanese, Language.Japanese, "Edited.").IsSaved);
        rig.Settle();
        rig.Release(HotkeyAction.PushToTalk);
        rig.Advance(Ms(50));
        rig.EndRecognize("三つ目");
        rig.EndTranslate("Third");
        rig.EndSynthesize();
        rig.Advance(Ms(400));

        rig.Hold();
        rig.EndRecognize("四つ目");
        Assert.Equal(new SynthesizeGiven("四つ目", Language.Japanese, "ja-voice-1"), rig.EndSynthesize());
        rig.Advance(Ms(400));

        Assert.Equal(2, rig.Given<TranslateGiven>().Count);
        Assert.Equal("First", rig.Entry(1).TranslatedText);
        AssertRecognizedTextAlone(rig, 2, Language.Japanese, "二つ目");
        Assert.Equal("Third", rig.Entry(3).TranslatedText);
        AssertRecognizedTextAlone(rig, 4, Language.Japanese, "四つ目");
        Assert.All(Enumerable.Range(1, 4), number => Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(number).Outcome));
    }

    [Fact]
    public void A_same_language_outgoing_profile_beside_a_two_language_incoming_one_re_voices_outgoing_and_translates_incoming()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (pair, app, _) = ReadyBothDirections(rig);
        SelectProfile(rig, "Japanese only", Language.Japanese, Language.Japanese);
        Assert.True(rig.Settings.SelectIncomingProfile(pair).IsSaved);
        SwitchBothOn(rig);

        rig.Hold();
        rig.EndRecognize("まだ探している");
        Assert.Equal(new SynthesizeGiven("まだ探している", Language.Japanese, "ja-voice-1"), rig.EndSynthesize());
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);

        SpeakInCall(rig, app);
        Assert.Equal(Language.English, rig.EndRecognize("Has your sister found her keys?").Language);
        var translated = rig.EndTranslate("妹さんは鍵を見つけた？");
        Assert.Equal((Language.English, Language.Japanese), (translated.From, translated.To));
        Assert.Equal([new ConversationTurn(Direction.Outgoing, "まだ探している", null)], translated.Conversation);
        Assert.Equal(Language.Japanese, rig.EndSynthesize().Language);
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.Equal("妹さんは鍵を見つけた？", rig.Entry(2).TranslatedText);
    }

    [Fact]
    public void A_two_language_outgoing_profile_beside_a_same_language_incoming_one_translates_outgoing_and_marks_incoming_heard()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (_, app, headphones) = ReadyBothDirections(rig);
        var englishOnly = CreateProfile(rig, "English only", Language.English, Language.English);
        Assert.True(rig.Settings.SelectIncomingProfile(englishOnly).IsSaved);
        SwitchBothOn(rig);
        var heardBefore = headphones.HandedToEveryStream.Length;

        SpeakInCall(rig, app);
        Assert.Equal(Language.English, rig.EndRecognize("Has your sister found her keys?").Language);
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(1).Outcome);
        Assert.Empty(rig.Given<TranslateGiven>());
        Assert.Empty(rig.Given<SynthesizeGiven>());

        rig.Hold();
        rig.EndRecognize("まだ探している");
        var translated = rig.EndTranslate("She is still looking for them.");
        Assert.Equal([new ConversationTurn(Direction.Incoming, "Has your sister found her keys?", null)], translated.Conversation);
        Assert.Equal(new SynthesizeGiven("She is still looking for them.", Language.English, "en-voice-1"), rig.EndSynthesize());
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(2).Outcome);
        Assert.DoesNotContain(headphones.HandedToEveryStream.Skip(heardBefore), sample => sample != 0);

        // Selecting another profile for the incoming direction still empties the conversation (G24).
        Assert.True(rig.Settings.SelectIncomingProfile(null).IsSaved);
        rig.Settle();
        rig.Hold();
        rig.EndRecognize("確認");
        Assert.Empty(rig.EndTranslate("Confirmed.").Conversation);
    }

    [Fact]
    public void A_same_language_test_never_enters_the_recent_conversation()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (pair, app, _) = ReadyBothDirections(rig);
        SelectProfile(rig, "Japanese only", Language.Japanese, Language.Japanese);
        Assert.True(rig.Settings.SelectIncomingProfile(pair).IsSaved);
        rig.Settle();

        Assert.True(StartTest(rig).Accepted);
        rig.Hold();
        rig.EndRecognize("テストです");
        rig.EndSynthesize();
        rig.Advance(Ms(400));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);

        Assert.True(rig.SwitchIncoming(true).Accepted);
        SpeakInCall(rig, app);
        rig.EndRecognize("Hello?");
        Assert.Empty(rig.EndTranslate("もしもし？").Conversation);
    }

    [Fact]
    public void An_incoming_utterance_is_recognized_and_marked_heard_in_one_revision_and_never_synthesized_or_played()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, headphones) = ReadyIncomingUnderEnglishOnly(rig, lagLimitMilliseconds: null);

        SpeakInCall(rig, app);
        rig.EndRecognize("Nice, let's push now");
        rig.Advance(Ms(500));

        Assert.Equal([typeof(RecognizeGiven)], rig.Local.Steps.Select(step => step.Given.GetType()));
        var revisions = rig.Entries.Where(entry => entry.Number == 1).ToList();
        var withText = Assert.Single(revisions, entry => entry.RecognizedText is not null);
        Assert.Equal(UtteranceOutcome.Heard, withText.Outcome);
        Assert.Equal("Nice, let's push now", withText.RecognizedText);
        Assert.All(revisions, entry => Assert.Null(entry.TranslatedText));
        Assert.All(revisions, entry => Assert.Equal((Language.English, Language.English), (entry.RecognizedLanguage!.Value, entry.TranslatedLanguage!.Value)));
        Assert.Null(rig.Entry(1).Delay);
        Assert.DoesNotContain(headphones.HandedToEveryStream, sample => sample != 0);
    }

    [Fact]
    public void Under_the_shortest_incoming_lag_limit_utterances_spoken_back_to_back_each_end_heard_in_order()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, headphones) = ReadyIncomingUnderEnglishOnly(rig, SettingsRules.MinIncomingLagLimitMilliseconds);
        Assert.True(rig.Settings.SetIncomingMaximumMilliseconds(1000).IsSaved);
        rig.Settle();

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(3 * Rate), .. new float[Rate]]);
        rig.Advance(Ms(3500));
        Assert.True(rig.Entries.Select(entry => entry.Number).Distinct().Count() >= 3);

        // The first recognition is held past the limit, so the next waits behind it past its own before it begins.
        rig.Advance(Ms(SettingsRules.MinIncomingLagLimitMilliseconds + 1000));
        rig.EndRecognize("one");
        rig.Advance(Ms(SettingsRules.MinIncomingLagLimitMilliseconds + 1000));
        rig.EndRecognize("two");
        rig.EndRecognize("three");
        rig.Advance(Ms(500));

        Assert.Equal(["one", "two", "three"], Enumerable.Range(1, 3).Select(number => rig.Entry(number).RecognizedText));
        Assert.All(Enumerable.Range(1, 3), number => Assert.Equal(UtteranceOutcome.Heard, rig.Entry(number).Outcome));
        Assert.Empty(rig.Given<TranslateGiven>());
        Assert.DoesNotContain(headphones.HandedToEveryStream, sample => sample != 0);
    }

    [Fact]
    public void An_incoming_recognition_that_fails_is_marked_failed_with_its_cause_and_sounds_and_the_next_ends_heard()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, headphones) = ReadyIncomingUnderEnglishOnly(rig, lagLimitMilliseconds: null);

        SpeakInCall(rig, app);
        var soundStart = headphones.Handed.Length;
        rig.FailStep<RecognizeGiven>(FailureCause.ProviderUnreachable, "Could not reach the provider.");
        rig.Advance(Ms(600));
        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(FailureCause.ProviderUnreachable, rig.Entry(1).Failure?.Cause);
        HeardCues.AssertCue(ProductSound.IncomingFailure, Signals.Channel(headphones.Handed[soundStart..], 2, 0), tolerance: 1e-4f);

        SpeakInCall(rig, app);
        rig.EndRecognize("Again");
        Assert.Equal(UtteranceOutcome.Heard, rig.Entry(2).Outcome);
        Assert.Empty(rig.Given<SynthesizeGiven>());
    }

    [Fact]
    public void Incoming_turned_off_during_a_recognition_leaves_it_not_voiced_whatever_the_late_answer()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = ReadyIncomingUnderEnglishOnly(rig, lagLimitMilliseconds: null);

        SpeakInCall(rig, app);
        Assert.True(rig.SwitchIncoming(false).Accepted);
        rig.Advance(Ms(100));
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);

        rig.EndRecognize("Too late");
        rig.Advance(Ms(100));
        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        Assert.Null(rig.Entry(1).RecognizedText);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("leave translating")]
    public void An_utterance_cut_short_keeps_the_recognized_text_whose_voicing_was_interrupted(string how)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        SelectProfile(rig, "Japanese only", Language.Japanese, Language.Japanese);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        rig.Hold();
        rig.EndRecognize("長い文です");
        rig.EndSynthesize(DirectionsRig.ClipAt(0.3f, Ms(2000)));
        rig.Advance(Ms(200));
        Assert.NotNull(rig.Entry(1).Delay);
        if (how == "cancel")
        {
            rig.Cancel();
        }
        else
        {
            Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        }

        rig.Advance(Ms(200));
        Assert.Equal(UtteranceOutcome.CutShort, rig.Entry(1).Outcome);
        AssertRecognizedTextAlone(rig, 1, Language.Japanese, "長い文です");
        Assert.Equal("長い文です", Assert.Single(rig.Given<SynthesizeGiven>()).Text);
    }

    [Fact]
    public void An_utterance_past_the_outgoing_lag_limit_when_recognized_is_not_voiced_and_never_synthesized()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(SettingsRules.MinOutgoingLagLimitMilliseconds);
        SelectProfile(rig, "Japanese only", Language.Japanese, Language.Japanese);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        rig.Hold();
        rig.Advance(Ms(SettingsRules.MinOutgoingLagLimitMilliseconds + 500));
        rig.EndRecognize("遅すぎた");
        rig.Advance(Ms(200));

        Assert.Equal(UtteranceOutcome.NotVoiced, rig.Entry(1).Outcome);
        Assert.Equal([typeof(RecognizeGiven)], rig.Local.Steps.Select(step => step.Given.GetType()));
        AssertRecognizedTextAlone(rig, 1, Language.Japanese, "遅すぎた");
    }

    [Fact]
    public void An_utterance_whose_voicing_fails_is_marked_failed_with_its_cause_sounds_and_keeps_its_recognized_text()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var headphones = rig.MakeEverythingPresentUnderLagLimit(null);
        SelectProfile(rig, "English only", Language.English, Language.English);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        rig.Hold();
        rig.EndRecognize("Unsayable words");
        Assert.Equal("Unsayable words", rig.OpenStep<SynthesizeGiven>().Given is SynthesizeGiven given ? given.Text : null);
        var soundStart = headphones.Handed.Length;
        rig.FailStep<SynthesizeGiven>(FailureCause.EngineError, "The voice could not speak this text.");
        rig.Advance(Ms(600));

        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.Equal(FailureCause.EngineError, rig.Entry(1).Failure?.Cause);
        HeardCues.AssertCue(ProductSound.Failure, Signals.Channel(headphones.Handed[soundStart..], 2, 0), tolerance: 1e-4f);
        Assert.Empty(rig.ClipFrames());
        AssertRecognizedTextAlone(rig, 1, Language.English, "Unsayable words");
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("fail")]
    public void An_utterance_cancelled_or_failed_in_recognition_runs_no_later_step(string how)
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresentUnderLagLimit(null);
        SelectProfile(rig, "Japanese only", Language.Japanese, Language.Japanese);
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        rig.Hold();
        if (how == "cancel")
        {
            rig.Cancel();
            rig.EndRecognize("取り消し");
        }
        else
        {
            rig.FailStep<RecognizeGiven>(FailureCause.EngineError, "The engine stopped.");
        }

        rig.Advance(Ms(300));
        if (how == "cancel")
        {
            // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
            Assert.Contains(1, rig.Withdrawn);
        }
        else
        {
            Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        }
        Assert.Equal([typeof(RecognizeGiven)], rig.Local.Steps.Select(step => step.Given.GetType()));
        Assert.All(rig.Entries, entry => Assert.Null(entry.RecognizedText));
        Assert.All(rig.Entries, entry => Assert.Null(entry.TranslatedText));
    }

    /// <summary>Every revision of entry <paramref name="number"/> holds no translated text and both marks in <paramref name="language"/>; its last holds <paramref name="recognized"/>.</summary>
    private static void AssertRecognizedTextAlone(DirectionsRig rig, int number, Language language, string recognized)
    {
        var revisions = rig.Entries.Where(entry => entry.Number == number).ToList();
        Assert.All(revisions, entry => Assert.Null(entry.TranslatedText));
        Assert.All(revisions, entry => Assert.Equal((language, language), (entry.RecognizedLanguage!.Value, entry.TranslatedLanguage!.Value)));
        Assert.Equal(recognized, revisions[^1].RecognizedText);
    }

    private static string CreateProfile(DirectionsRig rig, string name, Language user, Language call)
    {
        var created = rig.Settings.CreateProfile(name, user, call, "Friends on a call.");
        Assert.True(created.IsSaved);
        rig.Settle();
        return created.ProfileId!;
    }

    private static string SelectProfile(DirectionsRig rig, string name, Language user, Language call)
    {
        var id = CreateProfile(rig, name, user, call);
        Assert.True(rig.Settings.SelectProfile(id).IsSaved);
        rig.Settle();
        return id;
    }

    private static IntentAnswer StartTest(DirectionsRig rig) => rig.Ask(new Intent(Intent.StartHeadphoneTestName, new Dictionary<string, string>()));

    /// <summary>A held utterance, while translating or as a headphone test.</summary>
    private static void StartUtterance(DirectionsRig rig, bool isTest)
    {
        Assert.True((isTest ? StartTest(rig) : rig.Switch(OutgoingMode.Translating)).Accepted);
        rig.Hold();
    }

    /// <summary>Outgoing and incoming both ready under the Japanese-to-English profile, mode sounds silenced.</summary>
    private static (string Pair, StandInProcess App, StandInEndpoint Headphones) ReadyBothDirections(DirectionsRig rig)
    {
        rig.MakeEverythingPresent();
        var (app, headphones) = rig.MakeIncomingReady(silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        return (rig.Settings.Current.SelectedProfileId!, app, headphones);
    }

    private static void SwitchBothOn(DirectionsRig rig)
    {
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        Assert.True(rig.SwitchIncoming(true).Accepted);
    }

    /// <summary>Incoming on under an English-only profile governing both directions, mode sounds silenced.</summary>
    private static (StandInProcess App, StandInEndpoint Headphones) ReadyIncomingUnderEnglishOnly(DirectionsRig rig, int? lagLimitMilliseconds)
    {
        SelectProfile(rig, "English only", Language.English, Language.English);
        var ready = rig.MakeIncomingReady(lagLimitMilliseconds: lagLimitMilliseconds, silenceModeSounds: true);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);
        return ready;
    }

    /// <summary>One short utterance from the call app, cut by the incoming pause, its recognition then asked.</summary>
    private static void SpeakInCall(DirectionsRig rig, StandInProcess app)
    {
        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Ms(1500));
        rig.OpenStep<RecognizeGiven>();
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
