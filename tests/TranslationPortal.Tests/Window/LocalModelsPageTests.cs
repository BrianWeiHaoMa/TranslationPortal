using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.LocalModelsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The local card in the shipped page, given only what the composed app sent it, with the scripted download source
/// (G2, L5, P5, Composition Window).
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class LocalModelsPageTests
{
    private const string OpenEngines = "nav-engines";

    [Fact]
    public void Before_any_download_the_card_shows_the_manifests_size_beside_the_reference_hardware_and_offers_download()
    {
        // About 4.9 MB, a total no page could have typed in.
        var source = new ScriptedModelSource(3, ("recognition.bin", 40_000), ("translation.gguf", 5_100_000));
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        app.PageLoaded();

        var page = Run([.. app.Sent.Select(Deliver), Click(OpenEngines), Click("local-engine-row"), RevealNearest("download-local-models"), Click("download-local-models")]);
        var intent = Assert.Single(page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()), message => (string?)message["type"] == "intent");
        // Read as the download intent left the page: the size and hardware were shown before it.
        var shownThen = page.ShownWhenPosted[page.Posted.ToList().FindIndex(text => text.Contains("\"intent\"", StringComparison.Ordinal))];
        Assert.Contains("Not downloaded · 4.9 MB download", shownThen, StringComparison.Ordinal);
        Assert.Contains("GeForce RTX 4080 (16 GB)", shownThen, StringComparison.Ordinal);
        var hardware = page.TextOf("local-model-hardware");
        foreach (var part in new[] { "GeForce RTX 4080 (16 GB)", "Ryzen 9 9950X3D", "96 GB of memory", "NVIDIA's display driver", "A graphics card is not required" })
        {
            Assert.Contains(part, hardware, StringComparison.Ordinal);
        }

        Assert.True(page.IsShown("local-model-hardware"));
        Assert.True(page.IsShown("download-local-models"));
        Assert.True(page.IsHidden("cancel-local-models-download"));
        Assert.True(page.IsHidden("remove-local-models"));
        Assert.Equal("download-local-models", (string?)intent["name"]);
        app.PageSays(intent.ToJsonString());
        Assert.True((bool)app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == "answer")["accepted"]!, "The host refused the page's own download intent.");
    }

    [Fact]
    public async Task A_running_download_shows_its_progress_and_a_reloaded_page_shows_it_again()
    {
        var source = ScriptedModelSource.ThreeFiles();
        var hold = source.HoldInBody("translation.gguf");
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        app.PageLoaded();
        Assert.True(Ask(app, "download-local-models", 1));
        await hold.Reached;
        WaitFor(app, state => state["arrivedBytes"] is not null && (long)state["arrivedBytes"]! > 40_000);

        app.PageFails();
        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        // The card's controls are reached by the view's own scroll.
        var page = Run([.. app.Sent.Skip(reloadAt).Select(Deliver), Click(OpenEngines), Click("local-engine-row"), RevealNearest("cancel-local-models-download"), Click("cancel-local-models-download")]);
        Assert.Matches(@"^Downloading · \d\.\d MB of 2\.6 MB · \d{1,2}%$", page.TextOf("local-model-status"));
        Assert.True(page.IsShown("local-model-progress"));
        var progress = double.Parse(
            Regex.Match(page.Dom, "id=\"local-model-progress\"[^>]*value=\"([0-9.]+)\"|value=\"([0-9.]+)\"[^>]*id=\"local-model-progress\"") is { Success: true } found
                ? found.Groups[1].Success ? found.Groups[1].Value : found.Groups[2].Value
                : "0",
            CultureInfo.InvariantCulture);
        Assert.InRange(progress, 1, 99);
        Assert.True(page.IsShown("cancel-local-models-download"));
        var cancel = Assert.Single(page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()), message => (string?)message["type"] == "intent");
        app.PageSays(cancel.ToJsonString());
        WaitFor(app, state => state["arrivedBytes"] is null);
        var resumed = source.HoldInBody("translation.gguf");
        Assert.True(Ask(app, "download-local-models", 50));
        await resumed.Reached;
        resumed.Release();
        Assert.True(page.IsHidden("download-local-models"));
        Assert.True(page.IsHidden("remove-local-models"));
        var ready = WaitFor(app, state => (bool)state["ready"]!);

        var downloaded = Run([Deliver(ready.ToJsonString()), Click(OpenEngines), RevealNearest("remove-local-models")]);
        Assert.Equal("Downloaded · 2.6 MB", downloaded.TextOf("local-model-status"));
        Assert.True(downloaded.IsShown("remove-local-models"));
        Assert.True(downloaded.IsHidden("download-local-models"));
    }

    [Fact]
    public async Task The_reference_hardware_stands_beside_the_size_until_the_models_are_downloaded_and_returns_once_they_are_removed()
    {
        var source = ScriptedModelSource.ThreeFiles();
        var hold = source.HoldInBody("translation.gguf");
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        app.PageLoaded();
        PageStep[] Shown() => [.. app.Sent.Select(Deliver), Click(OpenEngines)];
        AssertHardwareInline(Run(Shown()));

        Assert.True(Ask(app, "download-local-models", 1));
        await hold.Reached;
        WaitFor(app, state => state["arrivedBytes"] is not null);
        AssertHardwareInline(Run(Shown()));

        Assert.True(Ask(app, "cancel-local-models-download", 2));
        WaitFor(app, state => state["arrivedBytes"] is null);
        AssertHardwareInline(Run(Shown()));

        Assert.True(Ask(app, "download-local-models", 3));
        WaitFor(app, state => (bool)state["ready"]!);
        var downloaded = Run([.. Shown(), Reveal("local-model-hardware-toggle")]);
        Assert.True(downloaded.IsHidden("local-model-hardware"));
        Assert.False(downloaded.IsHidden("local-model-hardware-toggle"));
        Assert.Contains("aria-expanded=\"false\"", Tag(downloaded, "local-model-hardware-toggle"), StringComparison.Ordinal);
        var clicked = Run([.. Shown(), Reveal("local-model-hardware-toggle"), Click("local-model-hardware-toggle")]);
        Assert.False(clicked.IsHidden("local-model-hardware"));
        Assert.Contains("aria-expanded=\"true\"", Tag(clicked, "local-model-hardware-toggle"), StringComparison.Ordinal);
        Assert.Contains("GeForce RTX 4080 (16 GB)", clicked.TextOf("local-model-hardware"), StringComparison.Ordinal);
        var pressed = Run([.. Shown(), Reveal("local-model-hardware-toggle"), PressKey("local-model-hardware-toggle", "Enter")]);
        Assert.False(pressed.IsHidden("local-model-hardware"));
        Assert.Equal("local-model-hardware-toggle", pressed.FocusedId);

        Assert.True(Ask(app, "remove-local-models", 4));
        WaitFor(app, state => !(bool)state["ready"]! && !(bool)state["onDisk"]!);
        AssertHardwareInline(Run(Shown()));
    }

    [Fact]
    public async Task A_failed_download_shows_its_cause_and_what_to_do_and_offers_download_and_removal()
    {
        var source = ScriptedModelSource.ThreeFiles();
        var hold = source.HoldInBody("translation.gguf");
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        app.PageLoaded();
        Assert.True(Ask(app, "download-local-models", 1));
        await hold.Reached;
        hold.Fail();
        var failed = WaitFor(app, state => state["failure"] is not null);

        var page = Run([Deliver(failed.ToJsonString()), Click(OpenEngines), Click("remove-local-models"), Click("confirm-remove-local-models"),
            Deliver("""{"type":"answer","id":1,"accepted":false,"reason":"No local model files are on this PC."}"""), Reveal("local-model-note")]);
        Assert.True(page.IsShown("local-model-failure"));
        AssertHardwareInline(page);
        Assert.Equal(
            "The models could not be downloaded because the network or the download server failed. Check the network connection, then download the models again.",
            page.TextOf("local-model-failure"));
        Assert.True(page.IsShown("download-local-models"));
        Assert.True(page.IsShown("local-model-note"));
        Assert.Equal("No local model files are on this PC.", page.TextOf("local-model-note"));
        Assert.True(page.IsShown("remove-local-models"));
        Assert.False(page.IsDisabled("remove-local-models"));
    }

    [Fact]
    public async Task A_stopped_download_says_what_it_kept_and_offers_to_resume_on_the_card_and_in_Sessions_engine_row()
    {
        // The recognition model, 1.0 MB, arrives whole and verified; the translation model stops halfway, its 1.25 MB kept too.
        var source = new ScriptedModelSource(0, ("recognition.bin", 1_100_000), ("translation.gguf", 2_621_440), ("voice.onnx", 30_000));
        var hold = source.HoldInBody("translation.gguf");
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        app.PageLoaded();
        Assert.True(Ask(app, "download-local-models", 1));
        await hold.Reached;
        Assert.True(Ask(app, "cancel-local-models-download", 2));
        var stopped = WaitFor(app, state => state["arrivedBytes"] is null);
        Assert.Equal(1_100_000 + hold.At, (long)stopped["keptBytes"]!);

        var card = Run([.. app.Sent.Select(Deliver), Click(OpenEngines)]);
        Assert.Equal("Partly downloaded · 2.3 MB of 3.6 MB kept", card.TextOf("local-model-status"));
        Assert.Equal("Resume download", card.TextOf("download-local-models-words"));
        AssertHardwareInline(card);

        // Session's row resumes it, with the size kept and the reference hardware shown before the request leaves (P5).
        var session = Run([.. app.Sent.Select(Deliver), Click("setup-engine")]);
        var resumed = Assert.Single(session.Posted.Select(text => JsonNode.Parse(text)!.AsObject()), message => (string?)message["type"] == "intent");
        Assert.Equal("download-local-models", (string?)resumed["name"]);
        var shownThen = session.ShownWhenPosted[session.Posted.ToList().FindIndex(text => text.Contains("\"intent\"", StringComparison.Ordinal))];
        Assert.Contains("Partly downloaded · 2.3 MB of 3.6 MB kept", shownThen, StringComparison.Ordinal);
        Assert.Contains("Resume download", shownThen, StringComparison.Ordinal);
        Assert.Contains("GeForce RTX 4080 (16 GB)", shownThen, StringComparison.Ordinal);
        hold.Release();
    }

    [Fact]
    public async Task A_drive_without_room_for_the_rest_shows_its_free_space_and_refusal_on_the_card_and_in_Sessions_row_after_a_reload()
    {
        // The recognition model and half the translation model are kept; 0.5 MB free is too little for the 1.3 MB left.
        var source = new ScriptedModelSource(0, ("recognition.bin", 1_100_000), ("translation.gguf", 2_621_440), ("voice.onnx", 30_000));
        var hold = source.HoldInBody("translation.gguf");
        using var app = new AppRig(openLocalModels: path => Open(path, source));
        app.PageLoaded();
        Assert.True(Ask(app, "download-local-models", 1));
        await hold.Reached;
        Assert.True(Ask(app, "cancel-local-models-download", 2));
        WaitFor(app, state => state["arrivedBytes"] is null);
        source.FreeBytes = 524_288;
        Assert.False(Ask(app, "download-local-models", 3));
        var requests = source.Requests.Count;

        app.PageFails();
        var reloadAt = app.Sent.Count;
        app.PageLoaded();
        app.Settle();
        const string Status = "Partly downloaded · 2.3 MB of 3.6 MB kept · 0.5 MB free";
        static string Refusal(string intent) =>
            $$"""{"type":"answer","id":{{(long)JsonNode.Parse(intent)!["id"]!}},"accepted":false,"reason":"{{LocalModelDownloadFailure.Space}}"}""";
        OperateAtCssViewport(1280, 800, [.. app.Sent.Skip(reloadAt).Select(Deliver)], "", page =>
        {
            // Session's Engine row: the size kept, the free space and the reference hardware, then a real click on it.
            Assert.Equal(Status, page.TextOf("setup-engine-state"));
            var note = page.TextOf("setup-engine-note");
            Assert.StartsWith(LocalModelDownloadFailure.Space + " Free some space on that drive", note, StringComparison.Ordinal);
            Assert.Contains("GeForce RTX 4080 (16 GB)", note, StringComparison.Ordinal);
            page.ClickId("setup-engine");
            var fromSession = Assert.Single(page.Intents());
            Assert.Equal("download-local-models", (string?)JsonNode.Parse(fromSession)!["name"]);
            page.Deliver(Refusal(fromSession));
            // Said once, in the note, never again in the refusal line beside it.
            Assert.True(page.Evaluate<bool>("document.getElementById('setup-engine-refusal').hidden"));
            Assert.False(page.Evaluate<bool>("document.getElementById('setup-engine-note').hidden"));

            // Engines' card says the same beside the reference hardware, and its own press is refused once too.
            page.ClickId(OpenEngines);
            page.ClickId("local-engine-row");
            Assert.Equal(Status, page.TextOf("local-model-status"));
            Assert.Contains("GeForce RTX 4080 (16 GB)", page.TextOf("local-model-hardware"), StringComparison.Ordinal);
            Assert.False(page.Evaluate<bool>("document.getElementById('local-model-hardware').hidden"));
            Assert.StartsWith(LocalModelDownloadFailure.Space, page.TextOf("local-model-failure"), StringComparison.Ordinal);
            Assert.Equal("Resume download", page.TextOf("download-local-models-words"));
            page.ClickId("download-local-models");
            var fromCard = page.Intents()[^1];
            Assert.Equal(2, page.Intents().Length);
            page.Deliver(Refusal(fromCard));
            Assert.True(page.Evaluate<bool>("document.getElementById('local-model-note').hidden"));
            Assert.False(page.Evaluate<bool>("document.getElementById('local-model-failure').hidden"));
            return true;
        });

        Assert.Equal(requests, source.Requests.Count);
        hold.Release();
    }

    [Fact]
    public void A_running_download_says_its_percent_and_its_time_left_once_measured_and_a_new_attempt_starts_unmeasured()
    {
        using var app = new AppRig();
        app.PageLoaded();
        const long total = 1_073_741_824;
        static PageStep At(long? arrived) => Deliver(WindowMessages.LocalModels(
            new LocalModelsState(false, true, total, arrived, null), removing: false, arrived is null ? 0 : null));
        PageStep[] first = [InstallPageTimers(), .. app.Sent.Select(Deliver), Click(OpenEngines), At(0)];

        var unmeasured = Run(first);
        Assert.Equal("Downloading · 0.0 MB of 1.0 GB · 0%", unmeasured.TextOf("local-model-status"));
        Assert.Equal("You can keep setting up meanwhile.", unmeasured.TextOf("local-model-meanwhile"));
        Assert.False(unmeasured.IsHidden("local-model-meanwhile"));

        // 100 MB in 20 s: 5 MB/s, with 924 MB left.
        PageStep[] measured = [.. first, AdvancePageTimers(20_000), At(104_857_600)];
        Assert.Equal("Downloading · 100.0 MB of 1.0 GB · 9% · about 3 min left", Run(measured).TextOf("local-model-status"));

        // Stopped and started again: nothing of the earlier rate is carried over.
        var again = Run([.. measured, At(null), AdvancePageTimers(60_000), At(104_857_600)]);
        Assert.Equal("Downloading · 100.0 MB of 1.0 GB · 9%", again.TextOf("local-model-status"));

        // A file starting over moves the arrival back: the estimate starts unmeasured from there, then measures anew.
        var restarted = Run([.. measured, AdvancePageTimers(20_000), At(52_428_800)]);
        Assert.Equal("Downloading · 50.0 MB of 1.0 GB · 4%", restarted.TextOf("local-model-status"));
        // 50 MB in 10 s from the restart: 5 MB/s, with 924 MB left.
        var remeasured = Run([.. measured, AdvancePageTimers(20_000), At(52_428_800), AdvancePageTimers(10_000), At(104_857_600)]);
        Assert.Equal("Downloading · 100.0 MB of 1.0 GB · 9% · about 3 min left", remeasured.TextOf("local-model-status"));
    }

    // Not downloaded: the reference hardware stands beside the size with nothing to open (P5).
    private static void AssertHardwareInline(PageRun page)
    {
        Assert.False(page.IsHidden("local-model-hardware"));
        Assert.True(page.IsHidden("local-model-hardware-toggle"));
        Assert.Contains("GeForce RTX 4080 (16 GB)", page.TextOf("local-model-hardware"), StringComparison.Ordinal);
    }

    private static string Tag(PageRun page, string id) => Regex.Match(page.Dom, $"<\\w+[^>]*\\bid=\"{id}\"[^>]*>").Value;
}
