using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.VoicesPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Choosing a voice in the Voices view through the composed app: for the engine the window shows, from the voices it
/// offers, saved in that engine's slot and in effect from the next utterance (G7, G23, the stamp entry).
/// </summary>
public sealed class VoiceChoiceTests
{
    private const int CaptureRate = 16_000;

    [Fact]
    public void A_voice_chosen_for_English_is_the_voice_a_test_and_a_translating_utterance_are_synthesized_in()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent(new(CaptureRate, 1));
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.AcknowledgeEachEntry = true;
        Assert.Equal("en-voice-1", InUse(app, Language.English));

        Assert.True(Accepted(Choose(app, "local", "en", "en-voice-2", id: 1)));
        Assert.Equal("en-voice-2", InUse(app, Language.English));
        Assert.Equal("en-voice-2", app.Settings.Current.VoiceFor(EngineName.Local, Language.English));

        microphone.Sound = _ => 0.25f;
        Assert.True(Accepted(HotkeysPage.Ask(app, "start-headphone-test", id: 2)));
        app.WaitForView(view => (bool)view["headphoneTest"]!["awaitingHold"]!);
        app.Hold();
        app.Steps.EndRecognize("右に敵が二人");
        app.Steps.EndTranslate("Two enemies on the right.");
        Assert.Equal("en-voice-2", app.Steps.EndSynthesize().Voice);

        Assert.True((bool)app.PageAsks("translating", id: 3)["accepted"]!);
        app.Hold();
        app.Steps.EndRecognize("右に敵が二人");
        app.Steps.EndTranslate("Two enemies on the right.");
        var synthesis = app.Steps.EndSynthesize();
        Assert.Equal((Language.English, "en-voice-2"), (synthesis.Language, synthesis.Voice));
    }

    [Fact]
    public void Under_Gemini_a_voice_chosen_for_Korean_is_stored_shown_in_use_and_stamped_on_the_next_utterance_voiced_in_Korean()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        var microphone = app.MakeEverythingPresent(new(CaptureRate, 1));
        var created = app.Settings.CreateProfile("Seoul friends", Language.Japanese, Language.Korean, "");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.Gemini.SetReady(true);
        app.PageLoaded();
        app.AcknowledgeEachEntry = true;
        app.PageChoosesEngine(EngineName.Gemini, id: 1);
        WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        Assert.Contains("ko", Voices(app)["languages"]!.AsArray().Select(entry => (string?)entry!["language"]));
        Assert.Equal("Korean", (string?)Voices(app)["languages"]!.AsArray().Single(entry => (string?)entry!["language"] == "ko")!["label"]);
        Assert.Equal("ko-voice-1", InUse(app, Language.Korean));

        Assert.True(Accepted(Choose(app, "gemini", "ko", "ko-voice-2", id: 2)));
        Assert.Equal("ko-voice-2", app.Settings.Current.VoiceFor(EngineName.Gemini, Language.Korean));
        Assert.Equal("ko-voice-2", InUse(app, Language.Korean));

        microphone.Sound = _ => 0.25f;
        Assert.True((bool)app.PageAsks("translating", id: 3)["accepted"]!);
        app.Hold();
        Assert.Equal(Language.Japanese, app.Steps.EndRecognize("右に敵が二人").Language);
        var translation = app.Steps.EndTranslate("오른쪽에 적이 두 명 있어요.");
        Assert.Equal((Language.Japanese, Language.Korean), (translation.From, translation.To));
        var synthesis = app.Steps.EndSynthesize();
        Assert.Equal(("오른쪽에 적이 두 명 있어요.", Language.Korean, "ko-voice-2"), (synthesis.Text, synthesis.Language, synthesis.Voice));
    }

    [Fact]
    public void An_utterance_whose_hold_began_before_a_choice_keeps_the_earlier_voice_and_the_next_takes_the_new_one()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent(new(CaptureRate, 1));
        app.PageLoaded();
        app.AcknowledgeEachEntry = true;
        Assert.True((bool)app.PageAsks("translating", id: 1)["accepted"]!);
        microphone.Sound = _ => 0.25f;

        // Chosen while the first hold is still being captured: its stamp was taken at the press.
        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(300));
        Assert.True(Accepted(Choose(app, "local", "en", "en-voice-2", id: 2)));
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(50));
        app.Hold();

        app.Steps.EndRecognize("一つ目");
        app.Steps.EndTranslate("The first.");
        Assert.Equal("en-voice-1", app.Steps.EndSynthesize().Voice);
        app.Steps.EndRecognize("二つ目");
        app.Steps.EndTranslate("The second.");
        Assert.Equal("en-voice-2", app.Steps.EndSynthesize().Voice);
    }

    [Fact]
    public async Task The_list_follows_the_engine_in_effect_and_a_choice_there_leaves_the_other_engines_choices_as_they_were()
    {
        using var app = new AppRig(gemini: new ScriptedEngine(EngineName.Gemini) { VoicePrefix = "gemini-" });
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.Equal("local", (string?)Voices(app)["engine"]);
        Assert.Equal(["en", "ja", "zh"], Voices(app)["languages"]!.AsArray().Select(entry => (string?)entry!["language"]));
        Assert.Equal(app.Local.Voices(Language.Japanese), Listed(app, Language.Japanese));
        Assert.True(Accepted(Choose(app, "local", "en", "en-voice-2", id: 1)));

        app.Gemini.SetReady(true);
        var preparation = app.Gemini.HoldPreparation();
        app.PageChoosesEngine(EngineName.Gemini, id: 2);
        await preparation.Entered.WaitAsync(EventWait.Limit);
        app.Settle();
        // Saved but not yet in effect: utterances still go to the local engine, so its voices are the ones listed.
        Assert.Equal("local", (string?)Voices(app)["engine"]);
        Assert.Equal(["en-voice-1", "en-voice-2"], Listed(app, Language.English));
        Assert.Equal("en-voice-2", InUse(app, Language.English));

        preparation.Finish();
        WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");
        Assert.Equal(["gemini-en-voice-1", "gemini-en-voice-2"], Listed(app, Language.English));
        // Gemini's own slot: nothing is chosen there, so its default is in use, not the local engine's choice.
        Assert.Equal("gemini-en-voice-1", InUse(app, Language.English));
        Assert.False(Accepted(Choose(app, "gemini", "ja", "ja-voice-2", id: 3)));
        Assert.True(Accepted(Choose(app, "gemini", "ja", "gemini-ja-voice-2", id: 5)));
        Assert.Equal("gemini-ja-voice-2", InUse(app, Language.Japanese));

        var voices = app.Settings.Current.Voices;
        Assert.Equal(2, voices.Count);
        Assert.Equal("en-voice-2", app.Settings.Current.VoiceFor(EngineName.Local, Language.English));
        Assert.Equal("gemini-ja-voice-2", app.Settings.Current.VoiceFor(EngineName.Gemini, Language.Japanese));
        Assert.Null(app.Settings.Current.VoiceFor(EngineName.Local, Language.Japanese));

        app.PageChoosesEngine(EngineName.Local, id: 4);
        WaitForVoices(app, voices => (string?)voices["engine"] == "local");
        Assert.Equal(["en-voice-1", "en-voice-2"], Listed(app, Language.English));
        Assert.Equal("en-voice-2", InUse(app, Language.English));
        Assert.Equal("ja-voice-1", InUse(app, Language.Japanese));
    }

    [Fact]
    public void The_view_follows_a_voice_saved_by_another_route_and_shows_a_stored_voice_the_engine_lacks_as_its_default()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();

        Assert.True(app.Settings.ChooseVoice(EngineName.Local, Language.MandarinChinese, "zh-voice-2").IsSaved);
        WaitForVoices(app, voices => InUse(voices, Language.MandarinChinese) == "zh-voice-2");

        Assert.True(app.Settings.ChooseVoice(EngineName.Local, Language.English, "en-voice-2").IsSaved);
        WaitForVoices(app, voices => InUse(voices, Language.English) == "en-voice-2");
        Assert.True(app.Settings.ChooseVoice(EngineName.Local, Language.English, "a-voice-no-longer-offered").IsSaved);
        WaitForVoices(app, voices => InUse(voices, Language.English) == "en-voice-1");
        Assert.Equal("en-voice-1", (string?)Voices(app)["languages"]![0]!["default"]);
    }

    [Theory]
    [InlineData("local", "en", "ja-voice-1")]
    [InlineData("local", "en", "a-voice-nobody-offers")]
    [InlineData("local", "fr", "en-voice-1")]
    [InlineData("nobody", "en", "en-voice-1")]
    public void A_voice_the_engine_does_not_offer_for_that_language_is_refused_and_nothing_is_saved(string engine, string language, string voice)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var before = app.Settings.Current;

        var answer = Choose(app, engine, language, voice, id: 1);

        Assert.False(Accepted(answer));
        Assert.EndsWith("The change was not saved.", (string?)answer["reason"], StringComparison.Ordinal);
        Assert.Same(before, app.Settings.Current);
        Assert.Equal("en-voice-1", InUse(app, Language.English));
    }

    [Fact]
    public void A_choice_is_in_effect_after_a_restart_over_the_same_data_folder()
    {
        using var storage = new ScratchFolder();
        using (var first = new AppRig(storage: storage))
        {
            first.MakeEverythingPresent();
            first.PageLoaded();
            Assert.True(Accepted(Choose(first, "local", "en", "en-voice-2", id: 1)));
        }

        using var app = new AppRig(storage: storage);
        var microphone = app.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName, new(CaptureRate, 1));
        app.Local.SetReady(true);
        app.Settle();
        app.PageLoaded();
        app.AcknowledgeEachEntry = true;
        Assert.Equal("en-voice-2", InUse(app, Language.English));

        Assert.True((bool)app.PageAsks("translating", id: 2)["accepted"]!);
        microphone.Sound = _ => 0.25f;
        app.Hold();
        app.Steps.EndRecognize("右に敵が二人");
        app.Steps.EndTranslate("Two enemies on the right.");
        Assert.Equal("en-voice-2", app.Steps.EndSynthesize().Voice);
    }

    [Fact]
    public void The_message_lists_the_voices_with_the_one_in_use_and_the_default()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseVoice(EngineName.Local, Language.Japanese, "ja-voice-2").IsSaved);
        app.PageLoaded();

        var japanese = Voices(app)["languages"]!.AsArray().Single(entry => (string?)entry!["language"] == "ja")!;
        Assert.Equal(
            JsonNode.Parse("""
                {"language":"ja","label":"Japanese","voices":["ja-voice-1","ja-voice-2"],
                 "names":{"ja-voice-1":{"name":"ja-voice-1","detail":null},"ja-voice-2":{"name":"ja-voice-2","detail":null}},
                 "inUse":"ja-voice-2","default":"ja-voice-1","testText":null}
                """)!.ToJsonString(),
            japanese.ToJsonString());
        Assert.Equal("Local engine", (string?)Voices(app)["engineLabel"]);
    }

    [Fact]
    public void A_described_Gemini_voice_is_listed_chosen_saved_and_compared_by_its_bare_name()
    {
        var gemini = new ScriptedEngine(EngineName.Gemini)
        {
            NamedVoices = new Dictionary<Language, IReadOnlyList<string>> { [Language.English] = GeminiCatalogue.Voices },
        };
        gemini.SetReady(true);
        using var app = new AppRig(gemini: gemini);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        WaitForVoices(app, voices => (string?)voices["engine"] == "gemini");

        var english = Voices(app)["languages"]!.AsArray().Single(entry => (string?)entry!["language"] == "en")!;
        Assert.Equal(GeminiCatalogue.Voices, english["voices"]!.AsArray().Select(voice => (string)voice!));
        Assert.Equal(("Kore", "Firm · female"), ((string?)english["names"]!["Kore"]!["name"], (string?)english["names"]!["Kore"]!["detail"]));

        Assert.True(Accepted(Choose(app, "gemini", "en", "Kore", id: 900)));
        Assert.Equal("Kore", InUse(app, Language.English));
        Assert.Equal("Kore", app.Settings.Current.VoiceFor(EngineName.Gemini, Language.English));
        Assert.False(Accepted(Choose(app, "gemini", "en", "Kore (Firm · female)", id: 901)));
        Assert.Equal("Kore", app.Settings.Current.VoiceFor(EngineName.Gemini, Language.English));

        // What an import would replace names distinct voices bare, and still tells apart names that look alike (G31).
        var saved = app.Settings.Current;
        var puck = saved with { Voices = saved.Voices.SetItem(new VoiceSlot(EngineName.Gemini, Language.English), "Puck") };
        var spaced = saved with { Voices = saved.Voices.SetItem(new VoiceSlot(EngineName.Gemini, Language.English), "Kore ") };
        var bare = Assert.Single(SettingsComparison.Differences(saved, puck, hotkey => hotkey.ToString()));
        Assert.Equal(("Gemini voice for English", "Kore", "Puck"), (bare.Label, bare.Before, bare.After));
        var alike = Assert.Single(SettingsComparison.Differences(saved, spaced, hotkey => hotkey.ToString()));
        Assert.Equal(("Kore (Firm · female)", "“Kore ”"), (alike.Before, alike.After));
    }
}
