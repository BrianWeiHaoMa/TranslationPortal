using System.Diagnostics;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The local models' intents and state message through the app's own composition, with the scripted download source
/// at Engines' network edge and scratch storage (G2, State Models): what the host sends the page, which keeps nothing.
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class LocalModelIntentTests
{
    [Fact]
    public void A_loaded_page_is_sent_the_manifests_total_before_any_download()
    {
        var source = ScriptedModelSource.ThreeFiles();
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        app.PageLoaded();

        var state = Latest(app);
        Assert.False((bool)state["ready"]!);
        Assert.False((bool)state["onDisk"]!);
        Assert.Equal(source.Manifest.TotalBytes, (long)state["totalBytes"]!);
        Assert.Null(state["arrivedBytes"]);
        Assert.Null(state["failure"]);
        Assert.Empty(source.Requests);
    }

    [Fact]
    public async Task A_download_held_mid_file_survives_a_reload_refuses_a_second_start_and_a_cancel_leaves_no_final_name()
    {
        var source = ScriptedModelSource.ThreeFiles();
        var hold = source.HoldInBody("translation.gguf");
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, openLocalModels: path => Open(path, source));
        app.PageLoaded();

        Assert.True(Ask(app, "download-local-models", 1));
        await hold.Reached;
        WaitFor(app, state => state["arrivedBytes"] is not null && (long)state["arrivedBytes"]! > 40_000);

        app.PageFails();
        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        var replayed = app.Sent.Skip(reloadAt).Where(IsModels).Select(text => JsonNode.Parse(text)!.AsObject()).First();
        Assert.NotNull(replayed["arrivedBytes"]);
        Assert.Equal(source.Manifest.TotalBytes, (long)replayed["totalBytes"]!);
        Assert.False(Ask(app, "download-local-models", 2));
        Assert.Equal(2, source.Requests.Count);

        Assert.True(Ask(app, "cancel-local-models-download", 3));
        var cancelled = WaitFor(app, state => state["arrivedBytes"] is null);
        Assert.False((bool)cancelled["ready"]!);
        Assert.True((bool)cancelled["onDisk"]!);
        Assert.Null(cancelled["failure"]);
        Assert.True(File.Exists(source.Stored(storage.Path, "recognition.bin")));
        Assert.False(File.Exists(source.Stored(storage.Path, "translation.gguf")));
        // The half that arrived is kept for the next download, and said so.
        Assert.Equal(40_000 + hold.At, (long)cancelled["keptBytes"]!);
    }

    [Fact]
    public void An_intent_that_does_not_fit_the_state_is_refused_and_changes_nothing()
    {
        var source = ScriptedModelSource.ThreeFiles();
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, openLocalModels: path => Open(path, source));
        app.PageLoaded();

        Assert.False(Ask(app, "cancel-local-models-download", 1));
        Assert.False(Ask(app, "remove-local-models", 2));
        Assert.False(Ask(app, "download-local-models", 5, """{"now":"yes"}"""));
        Assert.Empty(source.Requests);
        Assert.False(Directory.Exists(Path.Combine(storage.Path, "models")));

        Assert.True(Ask(app, "download-local-models", 3));
        WaitFor(app, state => (bool)state["ready"]!);
        var files = Directory.GetFiles(Path.Combine(storage.Path, "models")).Order().ToArray();
        Assert.False(Ask(app, "download-local-models", 4));
        Assert.Equal(files, Directory.GetFiles(Path.Combine(storage.Path, "models")).Order().ToArray());
        Assert.Equal(3, source.Requests.Count);
        Assert.True((bool)Latest(app)["ready"]!);

        Assert.True(Ask(app, "remove-local-models", 6));
        var removed = Latest(app);
        Assert.False((bool)removed["ready"]!);
        Assert.False((bool)removed["onDisk"]!);
        Assert.False((bool)removed["removing"]!);
        Assert.Empty(Directory.GetFiles(Path.Combine(storage.Path, "models")));
    }

    [Fact]
    public async Task A_failed_download_says_its_cause_and_what_to_do_and_downloading_again_ends_ready()
    {
        var source = ScriptedModelSource.ThreeFiles();
        var hold = source.HoldInBody("translation.gguf");
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        app.PageLoaded();

        Assert.True(Ask(app, "download-local-models", 1));
        await hold.Reached;
        hold.Fail();
        var failed = WaitFor(app, state => state["failure"] is not null);
        Assert.False((bool)failed["ready"]!);
        Assert.Null(failed["arrivedBytes"]);
        Assert.Equal(LocalModelDownloadFailure.Network, (string?)failed["failure"]!["text"]);
        Assert.Equal("Check the network connection, then download the models again.", (string?)failed["failure"]!["action"]);

        Assert.True(Ask(app, "download-local-models", 2));
        var ready = WaitFor(app, state => (bool)state["ready"]!);
        Assert.Null(ready["failure"]);
    }

    [Fact]
    public void A_download_the_drive_has_no_room_for_is_refused_before_any_request_and_the_reload_still_says_why()
    {
        var source = ScriptedModelSource.ThreeFiles();
        source.FreeBytes = source.Manifest.TotalBytes - 1;
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, openLocalModels: path => Open(path, source));
        app.PageLoaded();
        Assert.Equal(source.Manifest.TotalBytes - 1, (long)Latest(app)["freeBytes"]!);

        Assert.False(Ask(app, "download-local-models", 1));
        var answer = app.Sent.Select(text => JsonNode.Parse(text)!.AsObject()).Last(message => (string?)message["type"] == "answer");
        Assert.Equal(LocalModelDownloadFailure.Space, (string?)answer["reason"]);
        Assert.Empty(source.Requests);
        Assert.DoesNotContain(Messages(app), state => state["arrivedBytes"] is not null);
        Assert.False(Directory.Exists(Path.Combine(storage.Path, "models")));

        app.PageFails();
        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        var replayed = app.Sent.Skip(reloadAt).Where(IsModels).Select(text => JsonNode.Parse(text)!.AsObject()).Last();
        Assert.Equal(LocalModelDownloadFailure.Space, (string?)replayed["failure"]!["text"]);
        Assert.Equal("Free some space on that drive, then download the models again.", (string?)replayed["failure"]!["action"]);
        Assert.Equal(source.Manifest.TotalBytes - 1, (long)replayed["freeBytes"]!);

        source.FreeBytes = source.Manifest.TotalBytes;
        Assert.True(Ask(app, "download-local-models", 2));
        Assert.Null(WaitFor(app, state => (bool)state["ready"]!)["failure"]);
    }

    [Fact]
    public async Task A_remove_during_a_download_ends_the_download_and_deletes_every_file()
    {
        var source = ScriptedModelSource.ThreeFiles();
        var hold = source.HoldInBody("translation.gguf");
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, openLocalModels: path => Open(path, source));
        app.PageLoaded();

        Assert.True(Ask(app, "download-local-models", 1));
        await hold.Reached;
        Assert.True(Ask(app, "remove-local-models", 2));

        var removed = Latest(app);
        Assert.False((bool)removed["onDisk"]!);
        Assert.Null(removed["arrivedBytes"]);
        Assert.Empty(Directory.GetFiles(Path.Combine(storage.Path, "models")));
    }

    [Fact]
    public async Task Shutdown_during_a_download_returns_promptly_and_leaves_the_models_not_ready()
    {
        var source = ScriptedModelSource.ThreeFiles();
        var hold = source.HoldInBody("translation.gguf");
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, openLocalModels: path => Open(path, source));
        app.PageLoaded();
        Assert.True(Ask(app, "download-local-models", 1));
        await hold.Reached;

        // A shutdown waiting for the held body would never return; five seconds only bounds "promptly" generously.
        var clock = Stopwatch.StartNew();
        app.Parts.Shutdown();
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Shutdown took {clock.Elapsed}.");

        using var reopened = Open(storage.Path, source);
        Assert.False(reopened.State.IsReady);
    }
}
