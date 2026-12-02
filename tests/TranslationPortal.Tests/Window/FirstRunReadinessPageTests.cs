using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

public sealed class FirstRunReadinessPageTests
{
    [Theory]
    [InlineData(800, 580)]
    [InlineData(384, 384)]
    public void Fresh_session_names_each_requirement_and_opens_the_view_that_fixes_it(int width, int height)
    {
        using var app = new AppRig(withCable: false);
        app.PageLoaded();

        var page = RunInFrame(width, height, [
            .. app.Sent.Select(Deliver),
            Row("setup-virtual-microphone", "Virtual microphone", "Install VB-CABLE from https://vb-audio.com/Cable/", "audio-devices-view"),
            Row("setup-devices", "Microphone & headphones", "Microphone not chosen · Headphones not chosen", "audio-devices-view"),
            Row("setup-engine", "Engine", "its models are not downloaded", "engines-view"),
            Row("setup-profile", "Profile", "Create a profile", "profiles-view"),
        ], InspectRow);
        Assert.False(page.IsShown("transcript-empty-hint"));
        Assert.False(page.IsShown("start-headphone-test"));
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
        Assert.False(imported.IsShown("start-headphone-test"));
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
        Assert.False(page.IsShown("start-headphone-test"));
    }

    [Fact]
    public void An_incompatible_profile_language_leads_to_profiles_and_withholds_the_spoken_test()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Local.SetLanguages(Language.English, Language.MandarinChinese);
        app.PageLoaded();

        var page = RunInFrame(800, 580, [
            Deliver(app.View.ToJsonString()),
            Row("setup-engine", "Engine", "Profile language not supported", "profiles-view"),
        ], InspectRow);
        Assert.False(page.IsShown("start-headphone-test"));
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

    private static PageStep Row(string id, string label, string detail, string destination) =>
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
          button.click();
          if (!document.getElementById(destination).getClientRects().length) throw Error('Expected ' + destination);
          document.getElementById('nav-session').click();
        }
        """;
}
