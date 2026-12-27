using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A confirmed import takes effect without a restart as the same choices made by hand would (G31 with G16, G21, G24, the
/// G5 entry, G11, G32, G7): through the composed app driven as the page, each file made from this PC's own export with
/// one part changed.
/// </summary>
public sealed class SettingsImportEffectTests : IDisposable
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    private static readonly ConversationTurn First = new(Direction.Outgoing, "北口で待って。", "Wait at the north entrance.");
    private static readonly ConversationTurn Later = new(Direction.Outgoing, "裏口を開けて！", "Open the back door!");
    private readonly ScratchFolder elsewhere = new();

    public void Dispose() => elsewhere.Dispose();

    [Fact]
    public void Confirming_the_same_microphone_retries_a_failed_open_without_leaving_Audio()
    {
        using var app = new AppRig();
        var mic = app.MakeEverythingPresent();
        mic.Sound = _ => 0.5f;
        mic.RefusesToOpen = true;
        app.PageLoaded();
        app.PageShowsMicrophoneChooser(1);
        app.Settle();
        Assert.False((bool)app.View["microphone"]!["present"]!);
        var file = elsewhere.File("same.tpsettings");
        Assert.True(app.Settings.Export(file).IsSaved);

        mic.RefusesToOpen = false;
        Import(app, file);

        Assert.True((bool)app.View["microphone"]!["present"]!);
        app.Advance(Second);
        Assert.Contains(app.MicrophoneLevelsSent, level => (double)level["peak"]! > 0.4);
    }

    [Fact]
    public void A_changed_selected_profile_governs_the_next_utterance_and_empties_the_conversation_while_one_begun_before_keeps_its_stamp()
    {
        using var app = Translating();
        Voice(app, First);
        var file = ExportEdited(app, json =>
        {
            json["profiles"]!.AsArray().Add(new JsonObject
            {
                ["id"] = "mika",
                ["name"] = "Mika",
                ["userLanguage"] = "ja",
                ["callLanguage"] = "en",
                ["context"] = "Mika is Captain M.",
            });
            json["selectedProfile"] = "mika";
        });
        app.Hold();

        Import(app, file);

        var begunBefore = Translate(app, Later, held: true);
        Assert.Equal("We are playing Apex Legends.", begunBefore.Context);
        Assert.Empty(begunBefore.Conversation);
        app.Steps.EndSynthesize(ScriptedSteps.ShortClip);
        app.Advance(Second);
        var next = Translate(app, First);
        Assert.Equal("Mika is Captain M.", next.Context);
        Assert.Empty(next.Conversation);
        Assert.Equal("translating", app.Mode);
    }

    [Fact]
    public void An_import_changing_neither_profile_nor_engine_keeps_the_conversation_within_the_files_length()
    {
        using var app = Translating();
        var file = ExportEdited(app, json =>
        {
            json["recentConversationLength"] = 1;
            json["theme"] = "dark";
        });
        Voice(app, First);
        Voice(app, Later);

        Import(app, file);

        var next = Translate(app, First);
        Assert.Equal([Later], next.Conversation);
    }

    [Fact]
    public async Task An_engine_the_file_changes_takes_effect_when_its_preparation_ends_and_empties_the_conversation_then()
    {
        await RunEngineImportPreparationCheckAsync();
    }

    [Fact]
    public async Task An_engine_the_file_changes_takes_effect_deterministically_under_thread_pool_load()
    {
        // Run six concurrent engine-import preparation flows in parallel to exercise concurrent scheduling without starving sibling test collections.
        var runs = Enumerable.Range(0, 6).Select(_ => Task.Run(RunEngineImportPreparationCheckAsync)).ToArray();
        await Task.WhenAll(runs);
    }

    private async Task RunEngineImportPreparationCheckAsync()
    {
        using var app = Translating();
        app.Gemini.SetReady(true);
        app.Settle();
        Voice(app, First);
        var file = ExportEdited(app, json => json["engine"] = "gemini");
        using var preparation = app.Gemini.HoldPreparation();

        Import(app, file);
        await preparation.Entered.WaitAsync(EventWait.Limit);

        Assert.Equal(EngineName.Gemini, app.Settings.Current.Engine);
        Assert.Equal("local", (string?)app.View["engine"]!["name"]);
        // Until the preparation ends the selection has not taken effect: the conversation is still there (the G5 entry, G24).
        Assert.Equal([First], Translate(app, Later).Conversation);
        app.Steps.EndSynthesize(ScriptedSteps.ShortClip);
        app.Advance(Second);
        preparation.Finish();
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        app.Hold();
        app.Gemini.WaitForStep<RecognizeGiven>();
        app.Steps.EndRecognize(Later.RecognizedText);
        var request = app.Steps.EndTranslate(Later.TranslatedText!);
        Assert.Empty(request.Conversation);
        Assert.Single(app.Gemini.Steps, step => step.Given is TranslateGiven);
    }

    [Fact]
    public void The_files_hotkeys_act_and_the_replaced_ones_do_not()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var file = ExportEdited(app, json => json["hotkeys"]!["passThrough"] = new JsonObject
        {
            ["scanCode"] = KeyboardKey.F7.ScanCode,
            ["extended"] = false,
            ["modifiers"] = new JsonArray(),
        });

        Import(app, file);

        app.Tap(KeyboardKey.F9);
        app.Advance(Second);
        Assert.Equal("off", app.Mode);
        app.Tap(KeyboardKey.F7);
        Assert.Equal("translating", app.Mode);
    }

    [Fact]
    public void The_files_theme_and_voices_show_and_the_voice_is_the_one_voiced()
    {
        using var app = Translating();
        var file = ExportEdited(app, json =>
        {
            json["theme"] = "dark";
            json["voices"]!["local"]!["en"] = "en-voice-2";
        });

        Import(app, file);

        Assert.Equal("dark", (string?)app.View["theme"]!["choice"]);
        Assert.Equal("dark", (string?)app.View["theme"]!["shown"]);
        var english = app.View["voices"]!["languages"]!.AsArray().Single(language => (string?)language!["language"] == "en")!;
        Assert.Equal("en-voice-2", (string?)english["inUse"]);
        Translate(app, First);
        Assert.Equal("en-voice-2", app.Steps.EndSynthesize(ScriptedSteps.ShortClip).Voice);
        app.Advance(Second);
        Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
        Assert.NotEmpty(app.ClipFrames());
    }

    [Fact]
    public void An_import_while_translating_that_leaves_the_direction_without_its_microphone_sends_it_to_off_with_the_warning()
    {
        using var app = Translating();
        var headphones = app.MakeHeadphonesPresent();
        var file = ExportEdited(app, json => json["microphone"] = null);
        app.Advance(Second);
        var start = headphones.FramesHanded;

        Import(app, file);
        app.Advance(Second);

        Assert.Equal("off", app.Mode);
        var setback = app.View["outgoing"]!["setback"]!;
        Assert.Contains("microphone", setback["lacked"]!.AsArray().Select(item => (string?)item));
        Assert.Contains("No microphone is chosen.", setback["items"]!.AsArray().Select(item => (string?)item!["says"]));
        HeardCues.AssertCue(ProductSound.Warning, headphones.Handed[start..]);
    }

    // Everything present, the mode sounds silenced so only the warning and failure sounds play, and the direction translating.
    private static AppRig Translating()
    {
        var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent().Sound = _ => 0.125f;
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        return app;
    }

    // An utterance held and taken through recognition and translation; one already held when <paramref name="held"/>.
    private static TranslateGiven Translate(AppRig app, ConversationTurn turn, bool held = false)
    {
        if (!held)
        {
            app.Hold();
        }

        app.Steps.EndRecognize(turn.RecognizedText);
        return app.Steps.EndTranslate(turn.TranslatedText!);
    }

    private static void Voice(AppRig app, ConversationTurn turn)
    {
        Translate(app, turn);
        app.Steps.EndSynthesize(ScriptedSteps.ShortClip);
        app.Advance(Second);
    }

    private static void Import(AppRig app, string file)
    {
        app.FileNaming.NamedFileToRead = file;
        Assert.True((bool)app.PageAsks(901, SettingsFileIntents.ImportName)["accepted"]!);
        var answer = app.PageAsks(902, SettingsImportIntents.ConfirmName);
        Assert.True((bool)answer["accepted"]!, answer.ToJsonString());
        app.Settle();
    }

    // This PC's own export, one part changed, sealed again as an export file is.
    private string ExportEdited(AppRig app, Action<JsonNode> edit)
    {
        var exported = elsewhere.File($"{Guid.NewGuid():N}.tpsettings");
        Assert.True(app.Settings.Export(exported).IsSaved);
        var json = JsonNode.Parse(SettingsExportTests.Split(File.ReadAllBytes(exported)).Text)!;
        edit(json);
        File.WriteAllBytes(exported, SettingsImportTests.Seal(json));
        return exported;
    }
}
