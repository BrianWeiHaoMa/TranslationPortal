using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The headphone test's prompt names the push-to-talk key in the words the <c>hotkeys</c> message carries, follows a
/// reassignment with no new view, and keeps its generic, switching and open-mic words (G11, G29). Through the page's
/// files in headless Edge.
/// </summary>
public sealed class HeadphoneTestPromptPageTests
{
    private const string LongKey = "Ctrl + Alt + Shift + Win + Launch Application 2";
    private const string Plays = " The test plays in your headphones.";

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_prompt_names_the_assigned_key_and_follows_a_reassignment(int width, int height)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        var hotkeys = HotkeysPage.Latest(rig).ToJsonString();
        var longKey = HotkeysPage.WithWords(rig, "push-to-talk", LongKey);
        rig.PageSays("""{"type":"intent","id":900,"name":"start-headphone-test","arguments":{}}""");
        rig.WaitForView(view => (bool?)view["headphoneTest"]!["awaitingHold"] == true);
        var awaitingHold = rig.View;

        var switching = awaitingHold.DeepClone();
        switching["outgoingSettings"]!["captureStyle"] = "open-mic";
        var awaitingSpeech = awaitingHold.DeepClone();
        awaitingSpeech["outgoingSettings"]!["captureStyle"] = "open-mic";
        awaitingSpeech["outgoingSettings"]!["effectiveCaptureStyle"] = "open-mic";
        awaitingSpeech["headphoneTest"]!["awaitingHold"] = false;
        awaitingSpeech["headphoneTest"]!["awaitingSpeech"] = true;
        var ended = awaitingHold.DeepClone();
        ended["headphoneTest"]!["active"] = false;
        ended["headphoneTest"]!["awaitingHold"] = false;

        RunAtCssViewport(width, height, [
            Deliver(awaitingHold.ToJsonString()),
            Inspect(new { prompt = "Hold your push-to-talk key and speak." + Plays }),
            Deliver(hotkeys),
            Inspect(new { prompt = "Hold F8 and speak." + Plays }),
            Deliver(longKey),
            Inspect(new { prompt = "Hold " + LongKey + " and speak." + Plays }),
            NoHorizontalOverflow(),
            Deliver(switching.ToJsonString()),
            Inspect(new { prompt = "Switching to Open mic. Wait for the test prompt." }),
            Deliver(hotkeys),
            Inspect(new { prompt = "Switching to Open mic. Wait for the test prompt." }),
            Deliver(awaitingSpeech.ToJsonString()),
            Inspect(new { prompt = "Speak one utterance." + Plays }),
            Deliver(longKey),
            Inspect(new { prompt = "Speak one utterance." + Plays }),
            Deliver(ended.ToJsonString()),
            Deliver(hotkeys),
            Inspect(new { prompt = "" }),
        ], """
            function inspectPage({ prompt }) {
              const status = document.getElementById('headphone-test-status');
              if (status.textContent !== prompt) throw new Error('The prompt says "' + status.textContent + '"; expected "' + prompt + '"');
              if (!prompt) {
                if (!status.hidden) throw new Error('An ended test still shows its prompt');
                return;
              }
              const pane = document.getElementById('session-view');
              if (!status.closest('.view-content > .transcript-pane')) throw new Error('The prompt is not on Session');
              const box = status.getBoundingClientRect();
              const bounds = pane.getBoundingClientRect();
              if (box.left < bounds.left || box.right > bounds.right || status.scrollWidth > status.clientWidth) {
                throw new Error('The prompt spills out of the transcript pane at ' + JSON.stringify(box));
              }
              if (!window.standInTextVisible(status)) throw new Error('The prompt cannot be read whole');
            }
            """);
    }
}
