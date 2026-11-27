using System.Text;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Importing through the composed app driven as the page (G31, State Export and import): the user names the file at the
/// window's edge; the window shows what it would replace and changes nothing until the user confirms; a confirmation
/// replaces everything saved at once, a refusal or failure changes nothing, and product check 12 holds end to end.
/// </summary>
public sealed class SettingsImportIntentTests : IDisposable
{
    private const string Key = "synthetic-import-key-K3M9";
    private static readonly Hotkey F7 = Hotkey.FromScanCode(0x41, false, HotkeyModifiers.None);
    private static readonly Hotkey F6 = Hotkey.FromScanCode(0x40, false, HotkeyModifiers.None);
    private readonly ScratchFolder elsewhere = new();

    public void Dispose() => elsewhere.Dispose();

    [Fact]
    public void Product_check_12_export_change_import_on_this_pc_and_a_second_pc_and_refuse_a_copy_cut_short()
    {
        var file = elsewhere.File("moved.tpsettings");
        using (var app = new AppRig(gemini: new ScriptedGeminiEngine()))
        {
            app.MakeEverythingPresent();
            var chat = app.Settings.CreateProfile("Chat", Language.MandarinChinese, Language.English, "A chat.").ProfileId!;
            // Exported off their defaults, so an import that resets them cannot pass for one that restores them.
            Assert.True(app.Settings.AssignHotkey(HotkeyAction.PassThrough, F7).IsSaved);
            Assert.True(app.Settings.ChooseTheme(ThemeChoice.Light).IsSaved);
            app.PageLoaded();
            app.PageSays(AppRig.EnterGeminiKey(1, Key));
            app.PageChoosesEngine(EngineName.Gemini, 2);
            app.FileNaming.NamedPath = file;
            Assert.True((bool)Ask(app, 3, SettingsFileIntents.ExportName)["accepted"]!);
            var text = Encoding.UTF8.GetString(File.ReadAllBytes(file));
            for (var start = 0; start + 8 <= Key.Length; start++)
            {
                Assert.DoesNotContain(Key.Substring(start, 8), text, StringComparison.Ordinal);
            }

            var exported = app.Settings.Current;
            var exportedWords = PassThroughWords(app);
            Assert.True((bool)Ask(app, 4, "delete-profile", new JsonObject { ["id"] = chat })["accepted"]!);
            Assert.True(app.Settings.AssignHotkey(HotkeyAction.PassThrough, F6).IsSaved);
            var changedWords = PassThroughWords(app);
            Assert.True((bool)Ask(app, 5, "choose-theme", new JsonObject { ["theme"] = "dark" })["accepted"]!);
            var settingsFile = Path.Combine(app.Settings.Folder, SettingsStore.FileName);
            var beforeImport = File.ReadAllBytes(settingsFile);
            var changed = app.Settings.Current;
            app.FileNaming.NamedFileToRead = file;

            Assert.True((bool)Ask(app, 6, SettingsFileIntents.ImportName)["accepted"]!);

            // Shown, and nothing replaced yet.
            var pending = ImportState(app)["pending"]!;
            Assert.Equal("moved.tpsettings", (string?)pending["file"]);
            var differences = pending["differences"]!.AsArray().Select(line => (string)line!).ToList();
            Assert.Contains("Profile “Chat” is added (Mandarin Chinese → English).", differences);
            Assert.Contains($"Pass-through hotkey: {changedWords} → {exportedWords}", differences);
            Assert.Contains("Theme: Dark → Light", differences);
            Assert.Equal(3, differences.Count);
            Assert.Same(changed, app.Settings.Current);
            Assert.Equal(beforeImport, File.ReadAllBytes(settingsFile));

            var answer = Ask(app, 7, SettingsImportIntents.ConfirmName);

            Assert.True((bool)answer["accepted"]!, answer.ToJsonString());
            Assert.Null(ImportState(app)["pending"]);
            var imported = app.Settings.Current;
            Assert.Equal(exported.Profiles, imported.Profiles);
            Assert.Equal(F7, imported.HotkeyFor(HotkeyAction.PassThrough));
            Assert.Equal(ThemeChoice.Light, imported.Theme);
            Assert.Equal("light", (string?)app.View["theme"]!["choice"]);
            Assert.Equal(exportedWords, PassThroughWords(app));
        }

        // A second PC: a fresh data folder with no key and without the file's microphone.
        using (var second = new AppRig(gemini: new ScriptedGeminiEngine()))
        {
            second.PageLoaded();
            second.FileNaming.NamedFileToRead = file;
            Assert.True((bool)Ask(second, 1, SettingsFileIntents.ImportName)["accepted"]!);
            Assert.True((bool)Ask(second, 2, SettingsImportIntents.ConfirmName)["accepted"]!);

            var document = second.Settings.Current;
            Assert.Equal(["Apex – Japanese", "Chat"], document.Profiles.Select(profile => profile.Name));
            Assert.Equal(F7, document.HotkeyFor(HotkeyAction.PassThrough));
            Assert.Equal(ThemeChoice.Light, document.Theme);
            Assert.Equal(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName), document.Microphone);
            Assert.Equal(EngineName.Gemini, document.Engine);
            var lacks = second.View["outgoing"]!["translatingLacks"]!.AsArray().Select(lack => (string?)lack).ToList();
            Assert.Contains("microphone", lacks);
            Assert.Contains("engine-not-ready", lacks);
            Assert.False((bool)second.PageAsks("translating", 3)["accepted"]!);
            var said = second.View["outgoing"]!["setback"]!["items"]!.AsArray().Select(item => (string)item!["says"]!).ToList();
            Assert.Contains($"Your microphone, {AppRig.MicrophoneName}, is not connected or is turned off.", said);
            Assert.Contains("Gemini is not ready: no API key is stored.", said);

            // A copy cut short.
            var whole = File.ReadAllBytes(file);
            var cut = elsewhere.File("cut.tpsettings");
            File.WriteAllBytes(cut, whole[..(whole.Length - 20)]);
            second.FileNaming.NamedFileToRead = cut;
            var settingsFile = Path.Combine(second.Settings.Folder, SettingsStore.FileName);
            var before = File.ReadAllBytes(settingsFile);

            var refused = Ask(second, 4, SettingsFileIntents.ImportName);

            Assert.False((bool)refused["accepted"]!);
            Assert.Contains("nothing was imported", (string)refused["reason"]!, StringComparison.Ordinal);
            Assert.Null(ImportState(second)["pending"]);
            Assert.Same(document, second.Settings.Current);
            Assert.Equal(before, File.ReadAllBytes(settingsFile));
        }
    }

    [Fact]
    public void A_file_that_matches_what_is_saved_is_shown_as_differing_in_nothing()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "").IsSaved);
        app.PageLoaded();
        app.FileNaming.NamedPath = elsewhere.File("same.tpsettings");
        Assert.True((bool)Ask(app, 1, SettingsFileIntents.ExportName)["accepted"]!);
        app.FileNaming.NamedFileToRead = elsewhere.File("same.tpsettings");

        Assert.True((bool)Ask(app, 2, SettingsFileIntents.ImportName)["accepted"]!);

        Assert.Empty(ImportState(app)["pending"]!["differences"]!.AsArray());
    }

    [Fact]
    public void A_cancel_leaves_everything_as_it_was_and_a_later_confirmation_replaces_nothing()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetRecentConversationLength(3).IsSaved);
        var before = app.Settings.Current;
        var bytes = File.ReadAllBytes(Path.Combine(app.Settings.Folder, SettingsStore.FileName));
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(settings => settings.SetRecentConversationLength(5));
        Assert.True((bool)Ask(app, 1, SettingsFileIntents.ImportName)["accepted"]!);

        var cancelled = Ask(app, 2, SettingsImportIntents.CancelName);

        Assert.True((bool)cancelled["accepted"]!);
        Assert.Null(ImportState(app)["pending"]);
        Assert.False((bool)Ask(app, 3, SettingsImportIntents.ConfirmName)["accepted"]!);
        Assert.Same(before, app.Settings.Current);
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(app.Settings.Folder, SettingsStore.FileName)));
        Assert.Equal(3, (int)app.View["recentConversation"]!["length"]!);
    }

    [Fact]
    public void A_change_saved_while_the_comparison_waits_ends_the_import_and_its_confirmation_replaces_nothing()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(settings => settings.ChooseTheme(ThemeChoice.Light));
        Assert.True((bool)Ask(app, 1, SettingsFileIntents.ImportName)["accepted"]!);

        Assert.True((bool)Ask(app, 2, "set-recent-conversation-length", new JsonObject { ["value"] = "4" })["accepted"]!);

        var state = ImportState(app);
        Assert.Null(state["pending"]);
        Assert.Contains("nothing was imported", (string)state["notice"]!, StringComparison.Ordinal);
        Assert.False((bool)Ask(app, 3, SettingsImportIntents.ConfirmName)["accepted"]!);
        Assert.Equal(ThemeChoice.MatchWindows, app.Settings.Current.Theme);
        Assert.Equal(4, app.Settings.Current.RecentConversationLength);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_confirmed_import_whose_replacement_fails_is_said_and_changes_nothing(bool denyCreate)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Kept", Language.Japanese, Language.English, "").IsSaved);
        var path = Path.Combine(app.Settings.Folder, SettingsStore.FileName);
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(settings => settings.ChooseTheme(ThemeChoice.Dark));
        Assert.True((bool)Ask(app, 1, SettingsFileIntents.ImportName)["accepted"]!);
        var before = File.ReadAllBytes(path);
        var current = app.Settings.Current;
        var viewsBefore = app.ViewsSent.Count;

        JsonObject answer;
        if (denyCreate)
        {
            using (app.DenyCreatingSettingsFiles())
            {
                answer = Ask(app, 2, SettingsImportIntents.ConfirmName);
            }
        }
        else
        {
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                answer = Ask(app, 2, SettingsImportIntents.ConfirmName);
            }
        }

        Assert.False((bool)answer["accepted"]!);
        Assert.Contains("not imported", (string)answer["reason"]!, StringComparison.Ordinal);
        Assert.Same(current, app.Settings.Current);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.All(app.ViewsSent.Skip(viewsBefore), view => Assert.Equal("match-windows", (string?)view["theme"]!["choice"]));
        Assert.Equal(["Kept"], app.Settings.Current.Profiles.Select(profile => profile.Name));
    }

    [Fact]
    public void The_imported_choices_are_in_effect_at_the_next_start()
    {
        using var data = new ScratchFolder();
        var file = ExportFrom(settings =>
        {
            settings.CreateProfile("Apex", Language.Japanese, Language.English, "Apex Legends.");
            settings.ChooseTheme(ThemeChoice.Light);
        });
        using (var app = new AppRig(storage: data))
        {
            app.PageLoaded();
            app.FileNaming.NamedFileToRead = file;
            Assert.True((bool)Ask(app, 1, SettingsFileIntents.ImportName)["accepted"]!);
            Assert.True((bool)Ask(app, 2, SettingsImportIntents.ConfirmName)["accepted"]!);
        }

        using var restarted = new AppRig(storage: data);
        Assert.Equal(["Apex"], restarted.Settings.Current.Profiles.Select(profile => profile.Name));
        Assert.Equal(ThemeChoice.Light, restarted.Settings.Current.Theme);
    }

    [Fact]
    public void The_import_intents_take_no_path_and_the_page_is_sent_only_the_files_name()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(settings => settings.ChooseTheme(ThemeChoice.Dark));

        foreach (var name in new[] { SettingsFileIntents.ImportName, SettingsImportIntents.ConfirmName, SettingsImportIntents.CancelName })
        {
            Assert.False((bool)Ask(app, 1, name, new JsonObject { ["path"] = app.FileNaming.NamedFileToRead })["accepted"]!);
        }

        Assert.Empty(app.FileNaming.AskedToRead);
        Assert.True((bool)Ask(app, 2, SettingsFileIntents.ImportName)["accepted"]!);
        Assert.Equal("Window (stand-in)", Assert.Single(app.FileNaming.AskedToRead));
        Assert.All(app.Sent, message => Assert.DoesNotContain(elsewhere.Path.Replace(@"\", @"\\", StringComparison.Ordinal), message, StringComparison.OrdinalIgnoreCase));
        // A second import while one waits is refused before any file is asked for.
        Assert.False((bool)Ask(app, 3, SettingsFileIntents.ImportName)["accepted"]!);
        Assert.Single(app.FileNaming.AskedToRead);
    }

    [Fact]
    public void A_page_loaded_again_ends_the_waiting_import()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(settings => settings.ChooseTheme(ThemeChoice.Dark));
        Assert.True((bool)Ask(app, 1, SettingsFileIntents.ImportName)["accepted"]!);

        Assert.True(app.Settings.SetRecentConversationLength(2).IsSaved);
        app.Settle();
        Assert.NotNull(ImportState(app)["notice"]);
        app.FileNaming.NamedFileToRead = ExportFrom(settings => settings.ChooseTheme(ThemeChoice.Dark));
        Assert.True((bool)Ask(app, 2, SettingsFileIntents.ImportName)["accepted"]!);

        app.PageLoaded();

        // Neither the import nor an earlier one's notice is shown to the page loaded again.
        Assert.Null(ImportState(app)["pending"]);
        Assert.Null(ImportState(app)["notice"]);
        Assert.False((bool)Ask(app, 1, SettingsImportIntents.ConfirmName)["accepted"]!);
        Assert.Equal(ThemeChoice.MatchWindows, app.Settings.Current.Theme);
    }

    [Fact]
    public void A_confirmation_the_window_received_is_carried_out_though_the_page_loads_again_before_it_is_saved()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = ExportFrom(settings => settings.ChooseTheme(ThemeChoice.Dark));
        Assert.True((bool)Ask(app, 1, SettingsFileIntents.ImportName)["accepted"]!);

        // In one turn of the window's thread: the confirmation arrives, then the page loads again, before the saves thread runs it.
        app.WindowThread.Run(() =>
        {
            app.Host.Receive($$$"""{"type":"intent","id":2,"name":"{{{SettingsImportIntents.ConfirmName}}}","arguments":{}}""");
            app.Host.Receive("""{"type":"loaded"}""");
        });

        Assert.True(SpinWait.SpinUntil(() => app.Settings.Current.Theme == ThemeChoice.Dark, TimeSpan.FromSeconds(5)), "The confirmed import was dropped.");
    }

    internal static JsonObject Ask(AppRig app, long id, string name, JsonObject? arguments = null)
    {
        var at = app.Sent.Count;
        app.PageSays(new JsonObject
        {
            ["type"] = WindowMessages.IntentType,
            ["id"] = id,
            ["name"] = name,
            ["arguments"] = arguments ?? new JsonObject(),
        }.ToJsonString());
        app.Settle();
        return app.Sent.Skip(at).Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);
    }

    internal static JsonObject ImportState(AppRig app) => app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
        .Last(message => (string?)message["type"] == SettingsImportMessages.ImportType);

    // The pass-through hotkey in D01's words, as the Hotkeys & sounds view was last sent it.
    private static string PassThroughWords(AppRig app)
    {
        app.Settle();
        return (string)app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == HotkeyMessages.HotkeysType)["rows"]!.AsArray()
            .Single(row => (string?)row!["hotkey"] == "pass-through")!["words"]!;
    }

    private string ExportFrom(Func<SettingsStore, SettingsResult> change)
    {
        using var source = new ScratchFolder();
        var settings = SettingsStore.Open(source.Path);
        Assert.True(change(settings).IsSaved);
        var file = elsewhere.File($"{Guid.NewGuid():N}.tpsettings");
        Assert.True(settings.Export(file).IsSaved);
        return file;
    }

    private string ExportFrom(Action<SettingsStore> change) => ExportFrom(settings =>
    {
        change(settings);
        return new SettingsResult(SettingsOutcome.Saved);
    });
}
