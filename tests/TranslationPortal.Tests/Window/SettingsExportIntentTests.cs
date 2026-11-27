using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Exporting through the composed app driven as the page (G31): the user names the file at the window's edge, on the
/// window's thread; Settings writes it behind the saves asked before it; the window says whether it was written; a cancel
/// writes nothing; the file holds no cloud key (G3).
/// </summary>
public sealed class SettingsExportIntentTests : IDisposable
{
    private const string Key = "synthetic-export-key-Q7R8";
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(5);
    private readonly ScratchFolder elsewhere = new();

    public void Dispose() => elsewhere.Dispose();

    [Fact]
    public void An_export_named_through_the_window_writes_the_file_and_the_window_says_so()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Apex", Language.Japanese, Language.English, "Apex Legends.").IsSaved);
        app.PageLoaded();
        var target = elsewhere.File("moved.tpsettings");
        app.FileNaming.NamedPath = target;

        var answer = Export(app, 1);

        Assert.True((bool)answer["accepted"]!, answer.ToJsonString());
        var said = (string)answer["reason"]!;
        Assert.Contains("moved.tpsettings", said, StringComparison.Ordinal);
        // The page is never sent a path it could open.
        Assert.DoesNotContain(elsewhere.Path, said, StringComparison.OrdinalIgnoreCase);
        var (suggested, thread) = Assert.Single(app.FileNaming.Asked);
        Assert.EndsWith(".tpsettings", suggested, StringComparison.Ordinal);
        Assert.Equal("Window (stand-in)", thread);
        var (text, _) = SettingsExportTests.Split(File.ReadAllBytes(target));
        Assert.Equal("Apex", JsonDocument.Parse(text).RootElement.GetProperty("profiles")[0].GetProperty("name").GetString());
    }

    [Fact]
    public void A_cancelled_naming_writes_nothing_and_says_nothing_went_wrong()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.SetRecentConversationLength(4).IsSaved);
        app.PageLoaded();
        var settingsFile = Directory.EnumerateFiles(app.Settings.Folder).Single();
        var before = File.ReadAllBytes(settingsFile);
        app.FileNaming.NamedPath = null;

        var answer = Export(app, 1);

        Assert.True((bool)answer["accepted"]!);
        Assert.Null((string?)answer["reason"]);
        Assert.Single(app.FileNaming.Asked);
        Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere.Path));
        Assert.Equal([settingsFile], Directory.EnumerateFileSystemEntries(app.Settings.Folder));
        Assert.Equal(before, File.ReadAllBytes(settingsFile));
    }

    [Fact]
    public void An_export_into_a_folder_that_refuses_the_file_is_said_and_names_no_success()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var target = elsewhere.File("refused.tpsettings");
        app.FileNaming.NamedPath = target;
        JsonObject answer;
        using (elsewhere.DenyCreatingFiles())
        {
            answer = Export(app, 1);
        }

        Assert.False((bool)answer["accepted"]!);
        Assert.Contains("not exported", (string)answer["reason"]!, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void An_export_onto_the_settings_file_is_refused_and_says_why()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.CreateProfile("Kept", Language.Japanese, Language.English, "").IsSaved);
        app.PageLoaded();
        var settingsFile = Directory.EnumerateFiles(app.Settings.Folder).Single();
        var before = File.ReadAllBytes(settingsFile);
        app.FileNaming.NamedPath = settingsFile;

        var answer = Export(app, 1);

        Assert.False((bool)answer["accepted"]!);
        Assert.Contains("choose another", (string)answer["reason"]!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, File.ReadAllBytes(settingsFile));
    }

    [Fact]
    public void An_export_asked_with_arguments_is_refused_and_no_file_is_asked_for()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.FileNaming.NamedPath = elsewhere.File("never.tpsettings");

        var answer = HotkeysPage.Ask(app, SettingsFileIntents.ExportName, 1, new JsonObject { ["path"] = elsewhere.File("page.tpsettings") });

        Assert.False((bool)answer["accepted"]!);
        Assert.Empty(app.FileNaming.Asked);
        Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere.Path));
    }

    [Fact]
    public void An_export_follows_the_saves_asked_before_it_in_the_order_asked()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var target = elsewhere.File("ordered.tpsettings");
        app.FileNaming.NamedPath = target;
        using var entered = new ManualResetEventSlim();
        using var releaseSave = new ManualResetEventSlim();
        using var subscription = app.Settings.Subscribe(document =>
        {
            if (document.RecentConversationLength == 3)
            {
                entered.Set();
                releaseSave.Wait();
            }
        });

        try
        {
            app.WindowThread.Post(() => app.Host.Receive(SetLength(1, 3)));
            Assert.True(entered.Wait(WaitLimit), "The first save never reached Settings.");
            // Asked while the first save is still being made: the second save, then the export.
            app.WindowThread.Post(() => app.Host.Receive(SetLength(2, 5)));
            app.WindowThread.Post(() => app.Host.Receive(ExportIntent(3)));
            app.WindowThread.Drain();
        }
        finally
        {
            releaseSave.Set();
        }

        Assert.True(SpinWait.SpinUntil(() => Answers(app).Any(answer => (long)answer["id"]! == 3), WaitLimit), "The export was not answered.");
        Assert.True((bool)Answers(app).Single(answer => (long)answer["id"]! == 3)["accepted"]!);
        var (text, _) = SettingsExportTests.Split(File.ReadAllBytes(target));
        Assert.Equal(5, JsonDocument.Parse(text).RootElement.GetProperty("recentConversationLength").GetInt32());
    }

    [Fact]
    public void Exported_while_a_cloud_key_is_stored_the_file_holds_the_key_nowhere()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(1, Key));
        app.PageChoosesEngine(EngineName.Gemini, 2);
        var target = elsewhere.File("with-key.tpsettings");
        app.FileNaming.NamedPath = target;

        Assert.True((bool)Export(app, 3)["accepted"]!);

        AssertHoldsNoPartOfTheKey(File.ReadAllBytes(target));
    }

    [CurrentUserDpapiFact]
    public void Exported_while_a_cloud_key_is_stored_under_Windows_protection_the_file_holds_the_key_nowhere()
    {
        using var data = new ScratchFolder();
        static GeminiKeys Open(string path) => GeminiKeys.Open(path, (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using var app = new AppRig(storage: data, openProductionKeys: Open);
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(1, Key));
        Assert.True(File.Exists(data.File("gemini.key")));
        app.PageChoosesEngine(EngineName.Gemini, 2);
        var target = elsewhere.File("with-key.tpsettings");
        app.FileNaming.NamedPath = target;

        Assert.True((bool)Export(app, 3)["accepted"]!);

        AssertHoldsNoPartOfTheKey(File.ReadAllBytes(target));
    }

    private static void AssertHoldsNoPartOfTheKey(byte[] bytes)
    {
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("\"gemini\"", text, StringComparison.Ordinal);
        for (var start = 0; start + 8 <= Key.Length; start++)
        {
            Assert.DoesNotContain(Key.Substring(start, 8), text, StringComparison.Ordinal);
        }
    }

    private static JsonObject Export(AppRig app, long id) => HotkeysPage.Ask(app, SettingsFileIntents.ExportName, id);

    private static string ExportIntent(long id) => new JsonObject
    {
        ["type"] = WindowMessages.IntentType,
        ["id"] = id,
        ["name"] = SettingsFileIntents.ExportName,
        ["arguments"] = new JsonObject(),
    }.ToJsonString();

    private static string SetLength(long id, int length) => new JsonObject
    {
        ["type"] = WindowMessages.IntentType,
        ["id"] = id,
        ["name"] = "set-recent-conversation-length",
        ["arguments"] = new JsonObject { ["value"] = length.ToString(System.Globalization.CultureInfo.InvariantCulture) },
    }.ToJsonString();

    private static List<JsonObject> Answers(AppRig app) =>
        [.. app.Sent.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == WindowMessages.AnswerType)];
}
