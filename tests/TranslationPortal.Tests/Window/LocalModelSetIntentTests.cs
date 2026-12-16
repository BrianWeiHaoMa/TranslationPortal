using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The local engine's two model sets and its processing choice through the app's own composition, the stand-in
/// graphics probe, the scripted download source, and, where a direction must translate, the real engine host over the
/// checks' small model files (G1, G2, G21, G23, G24, G31, State Models, State Startup on this PC).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class LocalModelSetIntentTests
{
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData(null, "high-quality", 8_192, "high-quality", true)]
    [InlineData(null, "", 16_376, "high-quality", false)]
    [InlineData(null, "", 8_192, "standard", false)]
    [InlineData("standard", "high-quality", 16_376, "standard", false)]
    [InlineData(null, "standard high-quality", 16_376, "high-quality", true)]
    public void A_run_starts_on_the_saved_set_else_the_only_one_downloaded_else_the_recommended_one(
        string? saved, string downloaded, long cardMebibytes, string starting, bool ready)
    {
        var source = TwoSetSource();
        using var storage = new ScratchFolder();
        foreach (var set in downloaded.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            Place(source, storage.Path, FilesOf(source, set == "standard" ? StandardModel : HighQualityModel));
        }

        if (saved is not null)
        {
            File.WriteAllText(StartupPath(storage), $$"""{"localModelSet":"{{saved}}"}""");
        }

        var graphics = StandInGraphics.Nvidia(cardMebibytes);
        using var app = new AppRig(storage: storage, openLocalModels: path => OpenTwoSets(path, source), graphics: graphics, startHidden: true);
        app.PageLoaded();

        var state = Latest(app);
        Assert.Equal(starting, (string?)state["activeSet"]);
        Assert.Equal(ready, (bool)state["ready"]!);
        Assert.Equal(cardMebibytes >= 12_000 ? "high-quality" : "standard", (string?)state["recommendedSet"]);
        Assert.Equal(cardMebibytes << 20, (long)state["graphics"]!["dedicatedBytes"]!);
        Assert.Equal(SetIn(state, starting)["totalBytes"]!.GetValue<long>(), (long)state["totalBytes"]!);
        // The start reads the choice and writes nothing: the default stays no file, a saved choice stays as it was.
        Assert.Equal(saved is not null, File.Exists(StartupPath(storage)));
        Assert.Empty(source.Requests);
    }

    [Fact]
    public void Each_set_is_sent_with_its_reference_hardware_size_and_what_a_removal_would_delete()
    {
        var source = TwoSetSource();
        using var storage = new ScratchFolder();
        Place(source, storage.Path, FilesOf(source, HighQualityModel));
        using var app = new AppRig(storage: storage, openLocalModels: path => OpenTwoSets(path, source), startHidden: true);
        app.PageLoaded();

        var state = Latest(app);
        var standard = SetIn(state, "standard");
        var highQuality = SetIn(state, "high-quality");
        Assert.Equal(("Standard", LocalModelPresets.Standard.ReferenceHardware), ((string?)standard["name"], (string?)standard["referenceHardware"]));
        Assert.Equal(LocalModelPresets.HighQuality.ReferenceHardware, (string?)highQuality["referenceHardware"]);
        Assert.Equal((false, true), ((bool)standard["ready"]!, (bool)highQuality["ready"]!));
        Assert.Equal(40_000 + 60_000 + 30_000, (long)standard["totalBytes"]!);
        // High quality alone holds the shared files, so removing it deletes them too; Standard has nothing to delete.
        Assert.Equal(40_000 + 2_621_440 + 30_000, (long)highQuality["removableBytes"]!);
        Assert.Equal(0, (long)standard["removableBytes"]!);
        Assert.Equal(40_000 + 30_000, (long)standard["keptBytes"]!);
        Assert.Null(state["graphics"]);
        Assert.Equal("standard", (string?)state["recommendedSet"]);
        Assert.Null(state["downloadingSet"]);
        Assert.Null(state["download"]);
        Assert.Null(state["saveRefusal"]);
        Assert.Equal("automatic", (string?)state["compute"]!["preference"]);
        Assert.False((bool)state["compute"]!["canRetryCard"]!);
    }

    [Fact]
    public async Task A_second_sets_download_leaves_the_set_in_use_translating_until_it_verifies_then_serves_from_it()
    {
        var source = RealTwoSetSource();
        using var storage = new ScratchFolder();
        Place(source, storage.Path, FilesOf(source, HighQualityModel));
        using var app = new AppRig(storage: storage, openLocalModels: path => OpenTwoSets(path, source));
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        WaitForMode(app, "translating");
        var engineChoice = app.Settings.Current.Engine;
        var conversation = (int)app.View["recentConversation"]!["count"]!;

        // Started, carried across a page reload, then cancelled: High quality serves throughout.
        var hold = source.HoldInBody(StandardModel);
        Assert.True(Ask(app, LocalModelIntents.DownloadName, 2, """{"set":"standard"}"""));
        await hold.Reached;
        var running = WaitFor(app, state => (string?)state["downloadingSet"] == "standard");
        AssertServing(running, "high-quality");
        Assert.Null(running["arrivedBytes"]);
        Assert.NotNull(SetIn(running, "standard")["arrivedBytes"]);
        app.PageFails();
        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        var replayed = app.Sent.Skip(reloadAt).Where(IsModels).Select(text => JsonNode.Parse(text)!.AsObject()).First();
        Assert.Equal("standard", (string?)replayed["downloadingSet"]);
        AssertServing(replayed, "high-quality");
        Assert.True(Ask(app, LocalModelIntents.CancelName, 3));
        AssertServing(WaitFor(app, state => (string?)state["download"]?["outcome"] == "cancelled"), "high-quality");
        Assert.Equal("translating", Settled(app).Mode);

        // Failed: still High quality.
        var failing = source.HoldInBody(StandardModel);
        Assert.True(Ask(app, LocalModelIntents.DownloadName, 4, """{"set":"standard"}"""));
        await failing.Reached;
        failing.Fail();
        var failed = WaitFor(app, state => (string?)state["download"]?["outcome"] == "failed");
        AssertServing(failed, "high-quality");
        Assert.Null(failed["failure"]);
        Assert.NotNull(SetIn(failed, "standard")["failure"]);
        Assert.Equal("translating", Settled(app).Mode);

        // Verified: Standard is this PC's set from now on, saved, with no engine selected and translating still on.
        Assert.True(Ask(app, LocalModelIntents.DownloadName, 5, """{"set":"standard"}"""));
        var promoted = WaitFor(app, state => (string?)state["activeSet"] == "standard");
        Assert.True((bool)promoted["ready"]!);
        Assert.Equal("verified", (string?)promoted["download"]!["outcome"]);
        Assert.Contains("\"localModelSet\":\"standard\"", File.ReadAllText(StartupPath(storage)), StringComparison.Ordinal);
        Assert.Equal("translating", Settled(app).Mode);
        Assert.Equal(engineChoice, app.Settings.Current.Engine);
        Assert.Equal(conversation, (int)app.View["recentConversation"]!["count"]!);
    }

    [Fact]
    public async Task A_set_is_chosen_only_when_ready_or_when_none_is_and_a_refused_save_changes_nothing()
    {
        var source = TwoSetSource();
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, openLocalModels: path => OpenTwoSets(path, source));
        app.PageLoaded();
        Assert.Equal("standard", (string?)Latest(app)["activeSet"]);

        Assert.False(Ask(app, LocalModelIntents.ChooseName, 1, """{"set":"ultra"}"""));
        Assert.False(Ask(app, LocalModelIntents.ChooseName, 2));
        Assert.False(Ask(app, LocalModelIntents.ChooseName, 3, """{"set":"standard","now":"yes"}"""));
        Assert.False(File.Exists(StartupPath(storage)));

        // Neither set ready: either can be chosen.
        Assert.True(Ask(app, LocalModelIntents.ChooseName, 4, """{"set":"high-quality"}"""));
        Assert.Equal("high-quality", (string?)Latest(app)["activeSet"]);
        Assert.Equal("""{"localModelSet":"high-quality"}""", File.ReadAllText(StartupPath(storage)));

        // High quality downloading: a removal or a download of the other set is refused while it runs.
        var hold = source.HoldInBody(HighQualityModel);
        Assert.True(Ask(app, LocalModelIntents.DownloadName, 5));
        await hold.Reached;
        Assert.False(Ask(app, LocalModelIntents.DownloadName, 6, """{"set":"standard"}"""));
        Assert.False(Ask(app, LocalModelIntents.RemoveName, 7, """{"set":"standard"}"""));
        hold.Release();
        WaitFor(app, state => (bool)state["ready"]!);

        // High quality ready: Standard, not downloaded, cannot be chosen.
        Assert.False(Ask(app, LocalModelIntents.ChooseName, 8, """{"set":"standard"}"""));
        Assert.Equal("high-quality", (string?)Latest(app)["activeSet"]);

        Assert.True(Ask(app, LocalModelIntents.DownloadName, 9, """{"set":"standard"}"""));
        WaitFor(app, state => (string?)state["activeSet"] == "standard" && (bool)state["ready"]!);
        var saved = File.ReadAllBytes(StartupPath(storage));
        using (app.DenyCreatingSettingsFiles())
        {
            Assert.False(Ask(app, LocalModelIntents.ChooseName, 10, """{"set":"high-quality"}"""));
        }

        Assert.Equal("standard", (string?)Latest(app)["activeSet"]);
        Assert.Equal(saved, File.ReadAllBytes(StartupPath(storage)));
        Assert.True(Ask(app, LocalModelIntents.ChooseName, 11, """{"set":"high-quality"}"""));
        Assert.Equal("high-quality", (string?)Latest(app)["activeSet"]);
    }

    [Fact]
    public void A_verified_download_whose_choice_cannot_be_saved_keeps_its_files_and_the_set_in_use_and_says_so_after_a_reload()
    {
        var source = TwoSetSource();
        using var storage = new ScratchFolder();
        Place(source, storage.Path, FilesOf(source, StandardModel));
        using var app = new AppRig(storage: storage, openLocalModels: path => OpenTwoSets(path, source), startHidden: true);
        app.PageLoaded();
        Assert.Equal("standard", (string?)Latest(app)["activeSet"]);

        JsonObject refused;
        using (app.DenyCreatingSettingsFiles())
        {
            Assert.True(Ask(app, LocalModelIntents.DownloadName, 1, """{"set":"high-quality"}"""));
            refused = WaitFor(app, state => state["saveRefusal"] is not null);
        }

        AssertServing(refused, "standard");
        Assert.True((bool)SetIn(refused, "high-quality")["ready"]!);
        Assert.False(File.Exists(StartupPath(storage)));
        app.PageFails();
        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        var replayed = app.Sent.Skip(reloadAt).Where(IsModels).Select(text => JsonNode.Parse(text)!.AsObject()).First();
        Assert.Equal(LocalModelIntents.PromotionNotSaved, (string?)replayed["saveRefusal"]);

        Assert.True(Ask(app, LocalModelIntents.ChooseName, 2, """{"set":"high-quality"}"""));
        var chosen = Latest(app);
        Assert.Equal("high-quality", (string?)chosen["activeSet"]);
        Assert.Null(chosen["saveRefusal"]);
    }

    [Fact]
    public void A_download_refused_before_the_end_of_a_verified_one_is_handled_leaves_that_one_this_pcs_set()
    {
        var source = TwoSetSource();
        using var storage = new ScratchFolder();
        using var verifiedHeld = new ManualResetEventSlim(true);
        LocalModels? store = null;
        using var app = new AppRig(storage: storage, openLocalModels: path => store = OpenHeldAtVerified(path, source, verifiedHeld));
        app.PageLoaded();
        Assert.True(Ask(app, LocalModelIntents.ChooseName, 1, """{"set":"high-quality"}"""));

        verifiedHeld.Reset();
        Assert.True(Ask(app, LocalModelIntents.DownloadName, 2, """{"set":"standard"}"""));
        Assert.True(SpinWait.SpinUntil(() => store!.Download is { Outcome: LocalModelDownloadOutcome.Verified }, Generous));
        source.FreeBytes = 1_000;
        Assert.False(Ask(app, LocalModelIntents.DownloadName, 3));
        verifiedHeld.Set();

        var state = WaitFor(app, state => (string?)state["activeSet"] == "standard");
        Assert.True((bool)state["ready"]!);
        Assert.Contains("\"localModelSet\":\"standard\"", File.ReadAllText(StartupPath(storage)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_state_sent_says_a_verified_download_before_its_set_is_in_use_or_its_save_refusal_is_said(bool saveRefused)
    {
        var source = TwoSetSource();
        using var storage = new ScratchFolder();
        using var verifiedHeld = new ManualResetEventSlim(true);
        LocalModels? store = null;
        using var app = new AppRig(storage: storage, openLocalModels: path => store = OpenHeldAtVerified(path, source, verifiedHeld));
        app.PageLoaded();
        Assert.True(Ask(app, LocalModelIntents.ChooseName, 1, """{"set":"high-quality"}"""));

        JsonObject settled;
        using (saveRefused ? app.DenyCreatingSettingsFiles() : null)
        {
            verifiedHeld.Reset();
            try
            {
                Assert.True(Ask(app, LocalModelIntents.DownloadName, 2, """{"set":"standard"}"""));
                Assert.True(SpinWait.SpinUntil(() => store!.Download is { Outcome: LocalModelDownloadOutcome.Verified }, Generous));
                // Any intent sends the state at once, while the end's listeners are still held.
                Assert.False(Ask(app, LocalModelIntents.CancelName, 3));
            }
            finally
            {
                verifiedHeld.Set();
            }

            settled = WaitFor(app, state => saveRefused ? state["saveRefusal"] is not null : (string?)state["activeSet"] == "standard");
        }

        // High quality was chosen before any set was downloaded, so a refused save leaves it chosen and not ready.
        Assert.Equal(saveRefused ? "high-quality" : "standard", (string?)settled["activeSet"]);
        Assert.Equal(!saveRefused, (bool)settled["ready"]!);
        Assert.Equal("verified", (string?)settled["download"]?["outcome"]);
        var torn = Messages(app).Where(state => (string?)state["download"]?["outcome"] == "verified"
            && (string?)state["activeSet"] != "standard" && state["saveRefusal"] is null).ToList();
        Assert.True(torn.Count == 0, $"Sent before the promotion settled: {torn.FirstOrDefault()?.ToJsonString()}");
    }

    [Fact]
    public void Removing_the_set_not_in_use_keeps_translating_and_removing_the_one_in_use_turns_it_off_and_keeps_it_chosen()
    {
        var source = RealTwoSetSource();
        using var storage = new ScratchFolder();
        Place(source, storage.Path, [.. source.Names]);
        File.WriteAllText(StartupPath(storage), """{"localModelSet":"high-quality"}""");
        using var app = new AppRig(storage: storage, openLocalModels: path => OpenTwoSets(path, source));
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        WaitForMode(app, "translating");

        Assert.True(Ask(app, LocalModelIntents.RemoveName, 2, """{"set":"standard"}"""));
        var removed = Latest(app);
        AssertServing(removed, "high-quality");
        Assert.False((bool)SetIn(removed, "standard")["onDisk"]!);
        Assert.False(File.Exists(source.Stored(storage.Path, StandardModel)));
        Assert.True(File.Exists(source.Stored(storage.Path, "recognition.bin")));
        Assert.Equal("translating", Settled(app).Mode);

        // Downloaded again, Standard becomes this PC's set; choosing High quality back makes it the one in use.
        Assert.True(Ask(app, LocalModelIntents.DownloadName, 3, """{"set":"standard"}"""));
        WaitFor(app, state => (string?)state["activeSet"] == "standard");
        Assert.True(Ask(app, LocalModelIntents.ChooseName, 4, """{"set":"high-quality"}"""));
        Assert.True(Ask(app, LocalModelIntents.RemoveName, 5));
        var gone = Latest(app);
        Assert.Equal("high-quality", (string?)gone["activeSet"]);
        Assert.False((bool)gone["ready"]!);
        Assert.False(File.Exists(source.Stored(storage.Path, HighQualityModel)));
        Assert.True((bool)SetIn(gone, "standard")["ready"]!);
        Assert.Equal("off", Settled(app).Mode);
        Assert.Contains("\"localModelSet\":\"high-quality\"", File.ReadAllText(StartupPath(storage)), StringComparison.Ordinal);
    }

    [Fact]
    public void Processor_only_saved_on_this_pc_loads_the_first_host_on_the_processor_by_choice()
    {
        var source = RealTwoSetSource();
        using var storage = new ScratchFolder();
        Place(source, storage.Path, FilesOf(source, HighQualityModel));
        File.WriteAllText(StartupPath(storage), """{"localProcessorOnly":true}""");
        using var app = new AppRig(storage: storage, openLocalModels: path => OpenTwoSets(path, source));
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.Equal("processor-only", (string?)Latest(app)["compute"]!["preference"]);

        Assert.True((bool)app.PageAsks("translating", 1)["accepted"]!);
        var loaded = WaitFor(app, state => state["compute"]!["lastLoad"] is not null);
        Assert.Equal("processor-chosen", (string?)loaded["compute"]!["lastLoad"]);
        Assert.Equal("processor-chosen", (string?)loaded["runningOn"]);
    }

    [Fact]
    public void The_processing_choice_is_saved_for_this_pc_replayed_after_a_reload_and_a_refused_save_or_retry_changes_nothing()
    {
        var source = TwoSetSource();
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, openLocalModels: path => OpenTwoSets(path, source));
        app.PageLoaded();

        Assert.False(Ask(app, LocalModelIntents.ProcessingName, 1, """{"processing":"graphics-card"}"""));
        Assert.False(Ask(app, LocalModelIntents.ProcessingName, 2));
        // Nothing has fallen back to the processor, so no new graphics-card attempt can be asked for.
        Assert.False(Ask(app, LocalModelIntents.TryCardName, 3));
        Assert.False(Ask(app, LocalModelIntents.TryCardName, 4, """{"now":"yes"}"""));
        Assert.False(File.Exists(StartupPath(storage)));

        Assert.True(Ask(app, LocalModelIntents.ProcessingName, 5, """{"processing":"processor-only"}"""));
        Assert.Equal("""{"localProcessorOnly":true}""", File.ReadAllText(StartupPath(storage)));
        Assert.Equal("processor-only", (string?)Latest(app)["compute"]!["preference"]);
        Assert.False(Ask(app, LocalModelIntents.TryCardName, 6));
        app.PageFails();
        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        var replayed = app.Sent.Skip(reloadAt).Where(IsModels).Select(text => JsonNode.Parse(text)!.AsObject()).First();
        Assert.Equal("processor-only", (string?)replayed["compute"]!["preference"]);

        // Back at its defaults the file is deleted, which a program holding it open refuses.
        using (new FileStream(StartupPath(storage), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(Ask(app, LocalModelIntents.ProcessingName, 7, """{"processing":"automatic"}"""));
        }

        Assert.Equal("processor-only", (string?)Latest(app)["compute"]!["preference"]);
        Assert.Equal("""{"localProcessorOnly":true}""", File.ReadAllText(StartupPath(storage)));
        Assert.True(Ask(app, LocalModelIntents.ProcessingName, 8, """{"processing":"automatic"}"""));
        Assert.False(File.Exists(StartupPath(storage)));
        Assert.Equal("automatic", (string?)Latest(app)["compute"]!["preference"]);
    }

    [Fact]
    public void A_settings_export_and_import_neither_carry_nor_replace_this_pcs_model_set_and_processing()
    {
        using var storage = new ScratchFolder();
        using var elsewhere = new ScratchFolder();
        var choices = """{"localModelSet":"standard","localProcessorOnly":true}""";
        File.WriteAllText(StartupPath(storage), choices);
        using var app = new AppRig(storage: storage, openLocalModels: path => OpenTwoSets(path, TwoSetSource()));
        app.PageLoaded();
        var exported = elsewhere.File("moved.tpsettings");
        app.FileNaming.NamedPath = exported;
        Assert.True((bool)app.PageAsks(1, SettingsFileIntents.ExportName)["accepted"]!);
        var text = File.ReadAllText(exported);
        Assert.DoesNotContain("localModelSet", text, StringComparison.Ordinal);
        Assert.DoesNotContain("localProcessorOnly", text, StringComparison.Ordinal);

        // A choice made since the export stays through the import.
        Assert.True(Ask(app, LocalModelIntents.ProcessingName, 2, """{"processing":"automatic"}"""));
        var before = File.ReadAllBytes(StartupPath(storage));
        app.FileNaming.NamedFileToRead = exported;
        Assert.True((bool)app.PageAsks(3, SettingsFileIntents.ImportName)["accepted"]!);
        Assert.True((bool)app.PageAsks(4, SettingsImportIntents.ConfirmName)["accepted"]!);
        Assert.Equal(before, File.ReadAllBytes(StartupPath(storage)));
        Assert.Equal("automatic", (string?)Latest(app)["compute"]!["preference"]);
        Assert.Equal("standard", (string?)Latest(app)["activeSet"]);
    }

    [Fact]
    public void A_step_served_on_the_processor_by_choice_is_sent_as_chosen()
    {
        var steps = TranscriptStepMessages.Steps(new(TimeSpan.Zero, null, TimeSpan.Zero, TimeSpan.Zero, LocalModelsHardware.ProcessorByChoice));

        Assert.Equal("processor-chosen", (string?)steps!["hardware"]);
    }

    private static string StartupPath(ScratchFolder storage) => Path.Combine(storage.Path, "startup.json");

    // Both sets, with a listener subscribed before the composition's, so it holds every listener of a verified download's end while held is reset.
    private static LocalModels OpenHeldAtVerified(string path, ScriptedModelSource source, ManualResetEventSlim held)
    {
        var store = OpenTwoSets(path, source);
        store.SetChanged += _ =>
        {
            if (store.Download is { Outcome: LocalModelDownloadOutcome.Verified })
            {
                held.Wait();
            }
        };
        return store;
    }

    private static void AssertServing(JsonObject state, string set)
    {
        Assert.Equal(set, (string?)state["activeSet"]);
        Assert.True((bool)state["ready"]!, state.ToJsonString());
    }

    private static AppRig Settled(AppRig app)
    {
        app.Settle();
        return app;
    }

    // The switch takes effect once the real host has loaded the models, which can take seconds while other checks run.
    private static void WaitForMode(AppRig app, string mode) =>
        Assert.True(SpinWait.SpinUntil(() => Settled(app).Mode == mode, Generous), $"Mode {app.Mode}.");
}
