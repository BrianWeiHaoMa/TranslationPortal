using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// One sitting on the shipped page and the composed app, with what else can go wrong on the way to a matched volume: a
/// capture style changed twice, a microphone that will not open, and a saved Gemini key Windows cannot read.
/// </summary>
public sealed class VolumeMatchAssemblyTests
{
    private const string Desk = "mic-desk";

    [Fact]
    public void A_volume_is_matched_after_a_capture_reversal_a_microphone_swap_and_an_unreadable_key()
    {
        using var folder = new ScratchFolder();
        File.WriteAllBytes(folder.File("gemini.key"), [0xA5, 1]);
        var requests = 0;
        using var app = new AppRig(storage: folder, local: new ScriptedEngine(EngineName.Local), openProductionKeys: root =>
            CloudKeys.Open(root, GeminiProvider.Keys, (_, _) =>
            {
                Interlocked.Increment(ref requests);
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
            }, new KeyProtection()));
        var devices = VolumeMatchPage.Ready(app);
        var desk = app.Edge.AddMicrophone(Desk, "Desk Microphone", new(16_000, 1));
        app.Settle();
        VolumeMatchPage.Operate(app, devices, page =>
        {
            // Chosen on Session and reversed in Settings before the first save is shown: the last choice stands in both.
            page.Page.ClickId("session-capture-open-mic");
            page.Page.ClickId("nav-outgoing");
            page.Page.ClickId("outgoing-capture-push-to-talk");
            page.Relay();
            Assert.Equal(OutgoingCaptureStyle.PushToTalk, app.Settings.Current.OutgoingCaptureStyle);
            Assert.Equal("true", Attribute(page, "outgoing-capture-push-to-talk", "aria-checked"));
            Assert.Equal("true", Attribute(page, "session-capture-push-to-talk", "aria-pressed"));

            // The microphone will not open, which the test says once; another one is chosen on Audio.
            page.OpenPanel();
            page.Microphone.RefusesToOpen = true;
            page.Press(VolumeMatchPage.Start);
            Assert.Null((string?)app.View["volumeMatch"]!["activeToken"]);
            Assert.Equal(1, page.Showing("Headset Microphone is not connected"));
            Assert.Equal("Test needs: Microphone: Headset Microphone is not connected", page.Text("volume-match-blocked"));
            page.Press("volume-match-fix");
            Choose(page, "microphone-choice", Desk);
            page.Relay();
            Assert.Equal(Desk, app.Settings.Current.Microphone!.Id);
            page.Microphone = desk;

            // Gemini is chosen with a key Windows cannot read, while the panel still shows Local.
            page.Page.ClickId("nav-outgoing");
            Assert.Equal(0, page.Showing("is not connected"));
            Assert.True(page.Shows(VolumeMatchPage.Start), page.Panel());
            var steps = app.Local.Steps.Count;
            Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
            app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
            page.Click(VolumeMatchPage.Start);
            page.Relay();
            Assert.Null((string?)app.View["volumeMatch"]!["activeToken"]);
            Assert.False(page.Shows(VolumeMatchPage.Start));
            Assert.Equal(1, page.Showing("The test or its settings changed."));
            // The refused press is told once; the engine's own standing state, with its remedy, is what blocks the next.
            Assert.Equal("Windows can't read the saved Gemini key. In Engines, choose Retry under Gemini, or replace or remove the key.", page.Text("volume-match-blocked"));
            page.Press("volume-match-fix");
            Assert.True(page.Shows("retry-gemini-key"));
            Assert.Equal(0, requests);
            Assert.Equal(steps, app.Local.Steps.Count);

            Assert.True(app.Settings.ChooseEngine(EngineName.Local).IsSaved);
            app.WaitForView(view => (string?)view["engine"]!["name"] == "local");
            page.Relay();
            page.Page.ClickId("nav-outgoing");
            page.StartTest();
            page.Speak();
            page.Voice();
            Assert.Equal("Match your mic at 50% · Translated voice 40% → 25%", page.Text(VolumeMatchPage.Status));
            Assert.NotEmpty(desk.Streams);
            var heard = page.Headphones!.HandedToEveryStream.Length;
            page.Press(VolumeMatchPage.Preview);
            app.Advance(TimeSpan.FromSeconds(1));
            page.Relay();
            Assert.Contains(page.Headphones.HandedToEveryStream[heard..], sample => Math.Abs(sample) > 0.03f);

            page.Press(VolumeMatchPage.Apply);
            Assert.Equal(0.25, app.Settings.Current.OutgoingVoiceVolume, 0.01);
            page.Press(VolumeMatchPage.Undo);
            Assert.Equal(0.4, app.Settings.Current.OutgoingVoiceVolume);
            // An undone level is offered again by another sentence.
            page.StartTest();
            page.Speak();
            page.Voice();
            page.Press(VolumeMatchPage.Apply);
            Assert.Equal(0.25, app.Settings.Current.OutgoingVoiceVolume, 0.01);
            Assert.Equal(25, page.Slider(), 0.5);
            Assert.Equal(0, requests);
            Assert.Empty(app.ClipFrames());
        });
    }

    private static string Attribute(VolumeMatchPage page, string id, string name) =>
        page.Page.Evaluate<string>($"document.getElementById('{id}').getAttribute('{name}')");

    private static void Choose(VolumeMatchPage page, string id, string value) => Assert.True(page.Page.Evaluate<bool>($$"""
        (() => {
          const select = document.getElementById('{{id}}');
          if (select.disabled) return false;
          select.value = {{JsonSerializer.Serialize(value)}};
          if (select.value !== {{JsonSerializer.Serialize(value)}}) return false;
          select.dispatchEvent(new Event('change', { bubbles: true }));
          return true;
        })()
        """));
}
