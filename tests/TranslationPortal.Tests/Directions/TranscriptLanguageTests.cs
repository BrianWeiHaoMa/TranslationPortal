using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Each transcript entry carries the language each of its texts is in, taken from the profile its utterance was stamped
/// with when it began (G16, G18): outgoing recognizes the user's language and translates into the call's, incoming the
/// reverse, a heard entry's one text is in the call's language (G25), and a headphone test's entry reads as an outgoing
/// one (G29). A later selection leaves an entry's languages as they were.
/// </summary>
public sealed class TranscriptLanguageTests
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(1500);

    [Fact]
    public void An_outgoing_entry_keeps_its_stamps_languages_through_a_profile_selection_and_the_next_entry_takes_the_new_ones()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);

        rig.Hold();
        AssertLanguages(rig.Entry(1), Language.Japanese, Language.English);
        rig.EndRecognize("右に敵");

        // Selected while the first utterance is still being translated: only the next utterance is stamped with it.
        rig.SelectNewProfile(Language.MandarinChinese, Language.English);
        rig.EndTranslate("Enemies on the right");
        rig.EndSynthesize();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        Assert.All(rig.Entries.Where(entry => entry.Number == 1), entry => AssertLanguages(entry, Language.Japanese, Language.English));

        rig.Hold();
        AssertLanguages(rig.Entry(2), Language.MandarinChinese, Language.English);
        rig.EndRecognize("右边有敌人");
        Assert.All(rig.Entries.Where(entry => entry.Number == 2), entry => AssertLanguages(entry, Language.MandarinChinese, Language.English));
    }

    // A failure that arrives after a selection is told against the engine its utterance ran on (the stamp entry), so
    // every revision carries the stamped engine, on the wire too.
    [Fact]
    public void Every_revision_of_an_entry_carries_the_engine_its_utterance_was_stamped_with_through_a_selection()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        rig.Gemini.SetReady(true);
        rig.Hold();
        rig.ChooseEngine(EngineName.Gemini);
        rig.Settle();
        rig.Steps.FailStep<RecognizeGiven>(FailureCause.EngineError, "The local engine failed.");
        rig.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(UtteranceOutcome.Failed, rig.Entry(1).Outcome);
        Assert.All(rig.Entries.Where(entry => entry.Number == 1), entry => Assert.Equal(EngineName.Local, entry.Engine));
        Assert.Equal("local", (string?)JsonNode.Parse(WindowMessages.Entry(rig.Entry(1)))!["engine"]);

        rig.Hold();
        Assert.Equal(EngineName.Gemini, rig.Entry(2).Engine);
        Assert.Equal("gemini", (string?)JsonNode.Parse(WindowMessages.Entry(rig.Entry(2)))!["engine"]);
    }

    [Fact]
    public void An_incoming_entry_under_a_separate_profile_is_recognized_in_its_calls_language_and_translated_into_its_users()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        var incoming = rig.Settings.CreateProfile("Incoming Mandarin", Language.MandarinChinese, Language.English, "");
        Assert.True(rig.Settings.SelectIncomingProfile(incoming.ProfileId!).IsSaved);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        rig.Settle();
        Assert.True(rig.SwitchIncoming(true).Accepted);

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Pause);
        rig.EndRecognize("Push now");
        rig.EndTranslate("现在推进");

        Assert.Equal(Direction.Incoming, rig.Entry(1).Direction);
        Assert.All(rig.Entries, entry => AssertLanguages(entry, Language.English, Language.MandarinChinese));
    }

    [Fact]
    public void A_heard_entrys_one_text_is_in_the_calls_language_of_the_profile_governing_incoming()
    {
        using var rig = new DirectionsRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var (app, _) = rig.MakeIncomingReady(silenceModeSounds: true);
        var incoming = rig.Settings.CreateProfile("Incoming from Japanese", Language.English, Language.Japanese, "");
        Assert.True(rig.Settings.SelectIncomingProfile(incoming.ProfileId!).IsSaved);
        Assert.True(rig.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.WaitForView(view => view.Incoming.ListeningActive);

        app.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        rig.Advance(Pause);
        rig.EndRecognize("まだ探している");
        rig.Settle();

        var heard = rig.Entry(1);
        Assert.Equal(UtteranceOutcome.Heard, heard.Outcome);
        Assert.Null(heard.TranslatedText);
        Assert.Equal(Language.Japanese, heard.RecognizedLanguage);
    }

    [Fact]
    public void A_headphone_tests_entry_is_marked_as_an_outgoing_one()
    {
        using var rig = new DirectionsRig(withCable: false);
        rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        rig.SelectNewProfile(Language.MandarinChinese, Language.Japanese);
        var headphones = rig.Edge.AddHeadphones();
        Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
        rig.Settle();

        Assert.True(rig.Ask(new Intent("start-headphone-test", new Dictionary<string, string>())).Accepted);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        rig.Hold();

        Assert.True(rig.Entry(1).IsTest);
        AssertLanguages(rig.Entry(1), Language.MandarinChinese, Language.Japanese);
    }

    private static void AssertLanguages(TranscriptEntry entry, Language recognized, Language translated)
    {
        Assert.Equal(recognized, entry.RecognizedLanguage);
        Assert.Equal(translated, entry.TranslatedLanguage);
    }
}
