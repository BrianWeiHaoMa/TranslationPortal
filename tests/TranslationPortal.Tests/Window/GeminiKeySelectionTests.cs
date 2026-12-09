using System.Net;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

public sealed class GeminiKeySelectionTests
{
    private const string Candidate = "synthetic-auto-selection-key-A1B2";
    private const long KeyIntent = 40;
    private static readonly TimeSpan WaitLimit = EventWait.Limit;
    private static readonly ConversationTurn First = new(Direction.Outgoing, "First speech", "First translation");
    private static readonly ConversationTurn WhilePreparing = new(Direction.Outgoing, "Second speech", "Second translation");
    private static readonly ConversationTurn AcrossSwitch = new(Direction.Outgoing, "Third speech", "Third translation");
    private static readonly ConversationTurn AfterSwitch = new(Direction.Outgoing, "Fourth speech", "Fourth translation");

    [Theory]
    [InlineData(GeminiKeyCheckResult.Accepted, true)]
    [InlineData(GeminiKeyCheckResult.Unchecked, false)]
    public void A_saved_key_selects_Gemini_when_Local_is_unready(GeminiKeyCheckResult verdict, bool isChecked)
    {
        var gemini = new ScriptedGeminiEngine { Check = _ => Task.FromResult(new GeminiKeyEntryResult(verdict, GeminiKeyChange.Saved)) };
        using var app = new AppRig(gemini: gemini);
        app.MakeEverythingPresent().Sound = _ => 0.125f;
        app.Local.SetReady(false);
        app.PageLoaded();
        AssertSelection(app, EngineName.Local);

        app.PageSays(AppRig.EnterGeminiKey(KeyIntent, Candidate));

        Assert.True((bool)Answer(app, KeyIntent)["accepted"]!);
        // The confirmation says the save selected Gemini, because it did.
        Assert.EndsWith("Gemini is now the selected engine.", (string?)Answer(app, KeyIntent)["reason"], StringComparison.Ordinal);
        AssertKeyState(app, isChecked);
        Assert.Equal(EngineName.Gemini, ReopenSettings(app).Engine);
        app.WaitForView(view => EffectiveEngine(view) == "gemini");
        AssertSelection(app, EngineName.Gemini);
        Assert.Equal("off", app.Mode);
        Assert.True((bool)app.PageAsks("translating", 41)["accepted"]!);
        app.Hold();
        Assert.IsType<RecognizeGiven>(Assert.Single(gemini.Steps).Given);
        Assert.Empty(app.Local.Steps);
    }

    [Fact]
    public void A_saved_key_preserves_a_ready_Local_route_and_its_conversation()
    {
        var gemini = new ScriptedGeminiEngine();
        using var app = new AppRig(gemini: gemini) { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent().Sound = _ => 0.125f;
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 41)["accepted"]!);
        app.Hold();
        Assert.Empty(Voice(app, app.Local, First).Conversation);

        app.PageSays(AppRig.EnterGeminiKey(KeyIntent, Candidate));

        AssertKeyState(app, isChecked: true);
        AssertSelection(app, EngineName.Local);
        // A ready Local engine stays selected, and the confirmation claims no change of engine.
        Assert.Equal("Gemini accepted the API key. The key was saved.", (string?)Answer(app, KeyIntent)["reason"]);
        Assert.Equal(0, gemini.PreparationCount);
        Assert.Equal("translating", app.Mode);
        app.Hold();
        Assert.Equal([First], Voice(app, app.Local, WhilePreparing).Conversation);
        Assert.Empty(gemini.Steps);
    }

    [Theory]
    [InlineData(GeminiKeyCheckResult.Rejected, GeminiKeyChange.Unchanged)]
    [InlineData(GeminiKeyCheckResult.Accepted, GeminiKeyChange.SaveFailed)]
    public void A_key_that_was_never_saved_leaves_the_unready_Local_choice_in_place(
        GeminiKeyCheckResult verdict, GeminiKeyChange change)
    {
        var gemini = new ScriptedGeminiEngine { Check = _ => Task.FromResult(new GeminiKeyEntryResult(verdict, change)) };
        using var app = new AppRig(gemini: gemini);
        app.MakeEverythingPresent();
        app.Local.SetReady(false);
        app.PageLoaded();

        app.PageSays(AppRig.EnterGeminiKey(KeyIntent, Candidate));

        Assert.False((bool)Answer(app, KeyIntent)["accepted"]!);
        Assert.False((bool)LastKeyState(app)["stored"]!);
        AssertSelection(app, EngineName.Local);
        Assert.Equal(0, gemini.PreparationCount);
        Assert.DoesNotContain(app.ViewsSent, view => EffectiveEngine(view) == "gemini");
    }

    [Fact]
    public async Task A_key_save_uses_readiness_when_the_check_finishes()
    {
        var gemini = new ScriptedGeminiEngine();
        using var app = new AppRig(gemini: gemini);
        app.MakeEverythingPresent();
        app.Local.SetReady(false);
        app.PageLoaded();

        await WhileCheckingKey(app, gemini, () =>
        {
            app.Local.SetReady(true);
            app.Settle();
            Assert.Empty(app.View["outgoing"]!["translatingLacks"]!.AsArray());
        });

        AssertKeyState(app, isChecked: true);
        AssertSelection(app, EngineName.Local);
        Assert.Equal(0, gemini.PreparationCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_Local_choice_made_during_the_key_check_keeps_a_saved_unready_Local_and_never_moves_to_it(bool alreadyLocal)
    {
        var gemini = new ScriptedGeminiEngine();
        using var app = new AppRig(gemini: gemini);
        app.MakeEverythingPresent();
        app.Local.SetReady(false);
        app.PageLoaded();
        if (!alreadyLocal)
        {
            SaveUnreadyGemini(app);
        }

        await WhileCheckingKey(app, gemini, () =>
        {
            app.PageChoosesEngine(EngineName.Local, 42);
            // Keeping the saved Local is a choice; moving to it while its models are missing is refused (G21).
            Assert.Equal(alreadyLocal, (bool)Answer(app, 42)["accepted"]!);
            AssertSelection(app, alreadyLocal ? EngineName.Local : EngineName.Gemini);
        });

        AssertKeyState(app, isChecked: true);
        AssertSelection(app, alreadyLocal ? EngineName.Local : EngineName.Gemini);
        if (alreadyLocal)
        {
            Assert.Equal(0, gemini.PreparationCount);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_import_confirmed_during_the_key_check_keeps_its_unready_Local_choice(bool alreadyLocal)
    {
        using var source = new ScratchFolder();
        using var export = new ScratchFolder();
        var imported = SettingsStore.Open(source.Path);
        Assert.True(imported.ChooseEngine(EngineName.Local).IsSaved);
        Assert.True(imported.ChooseTheme(ThemeChoice.Dark).IsSaved);
        var file = export.File("local.tpsettings");
        Assert.True(imported.Export(file).IsSaved);

        var gemini = new ScriptedGeminiEngine();
        using var app = new AppRig(gemini: gemini);
        app.MakeEverythingPresent();
        app.Local.SetReady(false);
        app.PageLoaded();
        if (!alreadyLocal)
        {
            SaveUnreadyGemini(app);
        }

        await WhileCheckingKey(app, gemini, () =>
        {
            app.FileNaming.NamedFileToRead = file;
            Assert.True((bool)app.PageAsks(42, SettingsFileIntents.ImportName)["accepted"]!);
            Assert.True((bool)app.PageAsks(43, SettingsImportIntents.ConfirmName)["accepted"]!);
            AssertSelection(app, EngineName.Local);
            Assert.Equal(ThemeChoice.Dark, ReopenSettings(app).Theme);
        });

        AssertKeyState(app, isChecked: true);
        AssertSelection(app, EngineName.Local);
        Assert.Equal(ThemeChoice.Dark, ReopenSettings(app).Theme);
        Assert.Equal(0, gemini.PreparationCount);
    }

    [Fact]
    public async Task A_theme_save_during_the_key_check_keeps_the_theme_and_allows_auto_selection()
    {
        var gemini = new ScriptedGeminiEngine();
        using var app = new AppRig(gemini: gemini);
        app.MakeEverythingPresent();
        app.Local.SetReady(false);
        app.PageLoaded();

        await WhileCheckingKey(app, gemini, () =>
        {
            var answer = app.PageAsks(41, "choose-theme", new JsonObject { ["theme"] = "dark" });
            Assert.True((bool)answer["accepted"]!, answer.ToJsonString());
        });

        AssertKeyState(app, isChecked: true);
        Assert.Equal(EngineName.Gemini, ReopenSettings(app).Engine);
        app.WaitForView(view => EffectiveEngine(view) == "gemini");
        AssertSelection(app, EngineName.Gemini);
        Assert.Equal(ThemeChoice.Dark, ReopenSettings(app).Theme);
    }

    [Fact]
    public async Task Auto_selection_takes_effect_after_preparation_and_keeps_the_stamp_of_a_hold_already_started()
    {
        var gemini = new ScriptedGeminiEngine();
        using var app = new AppRig(gemini: gemini) { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent().Sound = _ => 0.125f;
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 41)["accepted"]!);
        app.Hold();
        Assert.Empty(Voice(app, app.Local, First).Conversation);
        using var preparation = gemini.HoldPreparation();

        await WhileCheckingKey(app, gemini, () =>
        {
            app.Local.SetReady(false);
            app.Settle();
            Assert.Equal("off", app.Mode);
        });

        Assert.Equal(EngineName.Gemini, ReopenSettings(app).Engine);
        await preparation.Entered.WaitAsync(WaitLimit);
        app.Settle();
        Assert.Equal("gemini", (string?)app.View["engine"]!["savedName"]);
        Assert.Equal("local", EffectiveEngine(app.View));
        Assert.True((bool)app.PageAsks(43, "choose-theme", new JsonObject { ["theme"] = "dark" })["accepted"]!);
        Assert.Equal(ThemeChoice.Dark, ReopenSettings(app).Theme);

        // Local can serve again while Gemini prepares. The saved choice has yet to change the route and conversation.
        app.Local.SetReady(true);
        app.Settle();
        Assert.True((bool)app.PageAsks("translating", 42)["accepted"]!);
        app.Hold();
        Assert.Equal([First], Voice(app, app.Local, WhilePreparing).Conversation);

        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(300));
        preparation.Finish();
        app.WaitForView(view => EffectiveEngine(view) == "gemini");
        Assert.Equal("translating", app.Mode);
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(50));
        Assert.Empty(Voice(app, app.Local, AcrossSwitch).Conversation);

        app.Hold();
        Assert.Empty(Voice(app, gemini, AfterSwitch).Conversation);
        app.Hold();
        Assert.Equal([AfterSwitch], Voice(app, gemini, First).Conversation);
        AssertSelection(app, EngineName.Gemini);
    }

    [Fact]
    public void A_failed_settings_replacement_keeps_Local_and_the_new_key_status()
    {
        var gemini = new ScriptedGeminiEngine();
        using var app = new AppRig(gemini: gemini);
        app.MakeEverythingPresent();
        app.Local.SetReady(false);
        app.PageLoaded();

        EnterKeyWithSettingsHeldOpen(app);

        AssertKeyState(app, isChecked: true);
        AssertSelection(app, EngineName.Local);
        Assert.True(gemini.IsReady);
        Assert.Equal(0, gemini.PreparationCount);
        Assert.DoesNotContain(app.ViewsSent, view => EffectiveEngine(view) == "gemini");
        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        AssertKeyState(LastKeyState(app, reloadAt), isChecked: true);
    }

    [CurrentUserDpapiFact]
    public void The_protected_key_reopens_after_the_automatic_settings_replacement_fails()
    {
        using var storage = new ScratchFolder();
        GeminiKeys OpenKeys(string path) => GeminiKeys.Open(path, (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        using (var app = new AppRig(storage: storage, openProductionKeys: OpenKeys))
        {
            app.MakeEverythingPresent();
            app.PageLoaded();
            AssertSelection(app, EngineName.Local);
            EnterKeyWithSettingsHeldOpen(app);
            AssertKeyState(app, isChecked: true);
            AssertSelection(app, EngineName.Local);
        }

        using var reopened = new AppRig(storage: storage, openProductionKeys: OpenKeys);
        reopened.PageLoaded();
        AssertSelection(reopened, EngineName.Local);
        AssertKeyState(reopened, isChecked: true);
    }

    private static async Task WhileCheckingKey(AppRig app, ScriptedGeminiEngine gemini, Action whileChecking)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reply = new TaskCompletionSource<GeminiKeyEntryResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        gemini.Check = _ =>
        {
            entered.SetResult();
            return reply.Task;
        };

        // AppRig waits for an answer. Keep that wait off the test thread so it can send another page intent first.
        var submission = Task.Run(() => app.PageSays(AppRig.EnterGeminiKey(KeyIntent, Candidate)));
        try
        {
            await entered.Task.WaitAsync(WaitLimit);
            app.Settle();
            Assert.True((bool)LastKeyState(app)["busy"]!);
            whileChecking();
        }
        finally
        {
            reply.SetResult(new(GeminiKeyCheckResult.Accepted, GeminiKeyChange.Saved));
            await submission;
        }

        Assert.True((bool)Answer(app, KeyIntent)["accepted"]!);
    }

    private static void EnterKeyWithSettingsHeldOpen(AppRig app)
    {
        var path = Path.Combine(app.Settings.Folder, SettingsStore.FileName);
        var before = File.ReadAllBytes(path);
        using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            app.PageSays(AppRig.EnterGeminiKey(KeyIntent, Candidate));
        }

        Assert.Equal(before, File.ReadAllBytes(path));
        var answer = Answer(app, KeyIntent);
        Assert.False((bool)answer["accepted"]!);
        var feedback = (string?)LastKeyState(app)["feedback"]!["text"];
        Assert.Equal((string?)answer["reason"], feedback);
        Assert.Contains("key was saved", feedback, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("engine choice could not be saved", feedback, StringComparison.OrdinalIgnoreCase);
    }

    private static TranslateGiven Voice(AppRig app, ScriptedEngine engine, ConversationTurn turn)
    {
        Assert.Contains(app.Steps.OpenStep<RecognizeGiven>(), engine.Steps);
        app.Steps.EndRecognize(turn.RecognizedText);
        Assert.Contains(app.Steps.OpenStep<TranslateGiven>(), engine.Steps);
        var translation = app.Steps.EndTranslate(turn.TranslatedText!);
        Assert.Contains(app.Steps.OpenStep<SynthesizeGiven>(), engine.Steps);
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("voiced", (string?)app.EntriesSent[^1]["outcome"]);
        return translation;
    }

    // Gemini chosen without a key, as an imported file or a removed key leaves it: the page cannot choose it unready.
    private static void SaveUnreadyGemini(AppRig app)
    {
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        AssertSelection(app, EngineName.Gemini);
    }

    private static void AssertSelection(AppRig app, EngineName expected)
    {
        app.Settle();
        Assert.Equal(expected, app.Settings.Current.Engine);
        Assert.Equal(expected, ReopenSettings(app).Engine);
        Assert.Equal(expected.Name(), (string?)app.View["engine"]!["savedName"]);
        Assert.Equal(expected.Name(), EffectiveEngine(app.View));
        Assert.Equal(expected == EngineName.Local, (bool)app.View["engine"]!["isLocal"]!);
    }

    private static void AssertKeyState(AppRig app, bool isChecked) => AssertKeyState(LastKeyState(app), isChecked);

    private static void AssertKeyState(JsonObject state, bool isChecked)
    {
        Assert.True((bool)state["stored"]!);
        Assert.Equal(isChecked, (bool)state["checked"]!);
        Assert.Equal("A1B2", (string?)state["lastFour"]);
        Assert.False((bool)state["busy"]!);
    }

    private static SettingsDocument ReopenSettings(AppRig app) => SettingsStore.Open(app.Settings.Folder).Current;

    private static string? EffectiveEngine(JsonObject view) => (string?)view["engine"]!["name"];

    private static JsonObject LastKeyState(AppRig app, int from = 0) => app.Sent.Skip(from).Select(text => JsonNode.Parse(text)!.AsObject())
        .Last(message => (string?)message["type"] == WindowMessages.GeminiKeyType);

    private static JsonObject Answer(AppRig app, long id) => app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
        .Single(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);
}
