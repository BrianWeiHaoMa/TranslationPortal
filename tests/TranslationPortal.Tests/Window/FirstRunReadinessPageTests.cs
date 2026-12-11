using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class FirstRunReadinessPageTests
{
    [Fact]
    public void The_engine_leads_the_setup_list_and_its_row_starts_the_download_after_showing_its_size_and_the_reference_hardware()
    {
        // About 4.9 MB, a total no page could have typed in.
        var source = new ScriptedModelSource(3, ("recognition.bin", 40_000), ("translation.gguf", 5_100_000));
        using var app = new AppRig(withCable: false, openLocalModels: path => LocalModelsPage.Open(path, source));
        app.PageLoaded();

        var page = Run([.. app.Sent.Select(Deliver), Click("setup-engine")]);

        var order = new[] { "setup-engine", "setup-devices", "setup-profile", "setup-virtual-microphone" }
            .Select(id => page.Dom.IndexOf("id=\"" + id + "\"", StringComparison.Ordinal)).ToArray();
        Assert.DoesNotContain(-1, order);
        Assert.Equal(order.Order(), order);
        var intent = Assert.Single(page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()), message => (string?)message["type"] == "intent");
        Assert.Equal("download-local-models", (string?)intent["name"]);
        var shownThen = page.ShownWhenPosted[page.Posted.ToList().FindIndex(text => text.Contains("\"intent\"", StringComparison.Ordinal))];
        Assert.Contains("Not downloaded · 4.9 MB download", shownThen, StringComparison.Ordinal);
        Assert.Contains("GeForce RTX 4080 (16 GB)", shownThen, StringComparison.Ordinal);

        // While it runs the row shows its progress and that setup can go on; the button then opens Engines.
        app.PageSays(intent.ToJsonString());
        var running = LocalModelsPage.WaitFor(app, state => state["arrivedBytes"] is not null || (bool)state["ready"]!);
        var downloading = Run([.. app.Sent.Select(Deliver),
            Deliver(WindowMessages.LocalModels(new LocalModelsState(false, true, 5_140_000, 1_048_576, null), removing: false))]);
        Assert.StartsWith("Downloading · 1.0 MB of 4.9 MB · 20%", downloading.TextOf("setup-engine-state"), StringComparison.Ordinal);
        Assert.Equal("You can keep setting up meanwhile.", downloading.TextOf("setup-engine-note"));
        Assert.False(downloading.IsHidden("setup-engine-progress"));
        Assert.Equal("Engines", downloading.TextOf("setup-engine"));
        Assert.NotNull(running);

        // A failed download says why and what to do in the row it was started from, which offers the download again.
        var failed = Run([.. app.Sent.Select(Deliver), Deliver(WindowMessages.LocalModels(
            new LocalModelsState(false, true, 5_140_000, null, LocalModelDownloadFailure.Network), removing: false, keptBytes: 0))]);
        Assert.StartsWith(
            "The models could not be downloaded because the network or the download server failed. Check the network connection, then download the models again.",
            failed.TextOf("setup-engine-note"), StringComparison.Ordinal);
        Assert.Equal("Download models", failed.TextOf("setup-engine"));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(384, 384)]
    public void Fresh_session_names_each_requirement_and_opens_the_view_that_fixes_it(int width, int height)
    {
        using var app = new AppRig(withCable: false);
        app.PageLoaded();

        var page = RunInFrame(width, height, [
            .. app.Sent.Select(Deliver),
            // With no VB-CABLE device listed, the row offers VB-CABLE's page itself (FirstRunSetupFlowPageTests).
            Row("setup-virtual-microphone", "Virtual microphone", "Install VB-CABLE from https://vb-audio.com/Cable/", null),
            Row("setup-devices", "Microphone & headphones", "Microphone not chosen · Headphones not chosen", "audio-devices-view"),
            Row("setup-engine", "Engine", "its models are not downloaded", "engines-view"),
            Row("setup-profile", "Profile", "Create a profile", "profiles-view"),
        ], InspectRow);
        Assert.False(page.IsShown("transcript-empty-hint"));
        // The test stays on the page, unavailable, saying what it needs.
        Assert.False(page.IsHidden("start-headphone-test"));
        Assert.True(page.IsDisabled("start-headphone-test"));
        Assert.StartsWith("Test needs: ", page.TextOf("start-headphone-test-reason"));
    }

    [Theory]
    [InlineData(EngineName.Gemini, "no API key is stored")]
    [InlineData(EngineName.Local, "Ready")]
    public void Import_reopens_setup_with_this_PCs_devices_and_the_imported_profile(EngineName engine, string engineState)
    {
        using var storage = new ScratchFolder();
        using var elsewhere = new ScratchFolder();
        var settings = SettingsStore.Open(storage.Path);
        Assert.True(settings.ChooseEngine(engine).IsSaved);
        Assert.True(settings.CreateProfile("Imported conversation", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(settings.ChooseMicrophone(new DeviceChoice("absent-mic", "Desk USB capture")).IsSaved);
        Assert.True(settings.ChooseHeadphones(new DeviceChoice("absent-headphones", "Travel USB headset")).IsSaved);
        var file = elsewhere.File("other-pc.tpsettings");
        Assert.True(settings.Export(file).IsSaved);

        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        var ready = app.View.ToJsonString();
        Assert.True(Run(Deliver(ready)).IsShown("transcript-empty-hint"));

        app.Edge.CableRecording!.Remove();
        app.FileNaming.NamedFileToRead = file;
        Assert.True((bool)app.PageAsks(1, "import-settings")["accepted"]!);
        Assert.True((bool)app.PageAsks(2, "confirm-import")["accepted"]!);
        app.Settle();
        var imported = RunInFrame(800, 580, [
            Deliver(ready), Deliver(app.View.ToJsonString()),
            Row("setup-virtual-microphone", "Virtual microphone", "both of VB-CABLE's devices", "audio-devices-view"),
            Row("setup-devices", "Microphone & headphones", "Desk USB capture is not connected · Headphones: Travel USB headset is not connected", "audio-devices-view"),
            Row("setup-engine", "Engine", engineState, "engines-view"),
            Row("setup-profile", "Profile", "Ready · Imported conversation", "profiles-view"),
        ], InspectRow);
        Assert.False(imported.IsShown("transcript-empty-hint"));
        // The test stays on the page, unavailable, saying what it needs.
        Assert.False(imported.IsHidden("start-headphone-test"));
        Assert.True(imported.IsDisabled("start-headphone-test"));
        Assert.StartsWith("Test needs: ", imported.TextOf("start-headphone-test-reason"));
    }

    [Fact]
    public void An_empty_session_reacts_to_each_missing_requirement_on_its_own()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        app.PageLoaded();
        List<PageStep> steps = [];
        void Check(string id, string label, string state, string destination)
        {
            app.Settle();
            steps.Add(Deliver(app.View.ToJsonString()));
            steps.Add(Row(id, label, state, destination));
        }

        Check("setup-devices", "Microphone & headphones", "Headphones not chosen", "audio-devices-view");
        app.MakeHeadphonesPresent();
        microphone.Remove();
        Check("setup-devices", "Microphone & headphones", AppRig.MicrophoneName + " is not connected", "audio-devices-view");
        microphone.Return();
        app.Local.SetReady(false);
        Check("setup-engine", "Engine", "its models are not downloaded", "engines-view");
        app.Local.SetReady(true);
        Assert.True(app.Settings.DeleteProfile(app.Settings.Current.SelectedProfileId!).IsSaved);
        Check("setup-profile", "Profile", "Create a profile", "profiles-view");
        var page = RunInFrame(800, 580, [.. steps], InspectRow);
        // The test stays on the page, unavailable, saying what it needs.
        Assert.False(page.IsHidden("start-headphone-test"));
        Assert.True(page.IsDisabled("start-headphone-test"));
        Assert.StartsWith("Test needs: ", page.TextOf("start-headphone-test-reason"));
    }

    [Fact]
    public void An_incompatible_profile_language_leads_to_the_engine_offering_it_and_withholds_the_spoken_test()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetLanguages(Language.English, Language.MandarinChinese);
        app.PageLoaded();

        var page = RunInFrame(800, 580, [
            Deliver(app.View.ToJsonString()),
            Row("setup-engine", "Engine", "Local engine lacks Japanese · Gemini offers it", "engines-view"),
        ], InspectRow);
        // The test stays on the page, unavailable, saying what it needs.
        Assert.False(page.IsHidden("start-headphone-test"));
        Assert.True(page.IsDisabled("start-headphone-test"));
        Assert.StartsWith("Test needs: ", page.TextOf("start-headphone-test-reason"));
    }

    [Fact]
    public void Only_a_missing_cable_leaves_the_test_available_and_reconnecting_it_restores_the_hotkey_hint()
    {
        using var app = new AppRig(withCable: false);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        var missingCable = app.View.ToJsonString();
        var setup = Run(Deliver(missingCable));
        Assert.True(setup.IsShown("session-readiness"));
        Assert.False(setup.IsShown("transcript-empty-hint"));
        Assert.True(setup.IsShown("start-headphone-test"));

        app.Edge.AddVirtualCable();
        app.WaitForView(view => (bool)view["virtualMicrophone"]!["present"]!);
        var ready = Run(Deliver(missingCable), Deliver(app.View.ToJsonString()));
        Assert.False(ready.IsShown("session-readiness"));
        Assert.True(ready.IsShown("transcript-empty-hint"));
        Assert.True(ready.IsShown("start-headphone-test"));
    }

    private static PageStep Row(string id, string label, string detail, string? destination) =>
        Inspect(new { id, label, detail, destination });

    private const string InspectRow = """
        function inspectPage({ id, label, detail, destination }) {
          const list = document.getElementById('session-readiness');
          const button = document.getElementById(id);
          if (list?.children.length !== 4 || !list.contains(button)) throw Error('Missing setup row: ' + label);
          const row = button.closest('li');
          if (!row.innerText.includes(label) || !row.innerText.includes(detail)) throw Error(row.innerText);
          button.scrollIntoView({ block: 'nearest' });
          const box = button.getBoundingClientRect();
          const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
          if (!button.contains(hit)) {
            const boxes = [button, list, document.getElementById('transcript-empty'), document.getElementById('session-view')];
            throw Error('Unreachable ' + label + ', hit ' + hit?.id + ': ' +
              boxes.map(el => el.id + ' ' + JSON.stringify(el.getBoundingClientRect().toJSON())).join('; '));
          }
          if (destination === null) {
            if (button.textContent !== 'Get VB-CABLE') throw Error('Expected Get VB-CABLE, not ' + button.textContent);
            return;
          }
          button.click();
          if (!document.getElementById(destination).getClientRects().length) throw Error('Expected ' + destination);
          document.getElementById('nav-session').click();
        }
        """;
}
