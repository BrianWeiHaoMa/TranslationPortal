using System.Text.Json.Nodes;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// "Test in headphones" as the transcript head's switch (G29): checked while the test is on, a click turns it off or on,
/// it fits the head and follows the transcript into the dock, saying its whole name there where the dock has room, and
/// it steps aside outside off. Also the sounds hint's
/// words (G30) and the conversation memory dismiss button's name. Through the page's files in headless Edge.
/// </summary>
public sealed class HeadphoneTestSwitchPageTests
{
    private const string Inspection = """
        function inspectPage({ shown, checked, docked, whole }) {
          const toggle = document.getElementById('headphone-test-switch');
          if (toggle.hidden === shown) throw new Error('The switch is ' + (toggle.hidden ? 'hidden' : 'shown'));
          if (!shown) return;
          if (toggle.getAttribute('role') !== 'switch') throw new Error('The test control is not a switch');
          if (toggle.getAttribute('aria-checked') !== String(checked)) throw new Error('The switch reads ' + toggle.getAttribute('aria-checked'));
          if (toggle.disabled) throw new Error('The switch is disabled');
          if (toggle.getAttribute('aria-label') !== 'Test in headphones') throw new Error('The switch is named "' + toggle.getAttribute('aria-label') + '"');
          if (!/^Test( in headphones)?$/.test(toggle.innerText.trim())) throw new Error('The switch says "' + toggle.innerText + '"');
          if (whole && toggle.innerText.trim() !== 'Test in headphones') throw new Error('The switch says "' + toggle.innerText + '" where the head has room');
          const rows = new Set(Array.from(toggle.parentElement.children).filter((item) => !item.hidden).map((item) => Math.round(item.getBoundingClientRect().top)));
          if (!docked && rows.size > 1) throw new Error('The transcript head wraps its controls onto ' + rows.size + ' rows');
          const head = toggle.closest('.pane-head');
          // The head's controls may take a row under its heading, never each other's place.
          const controls = Array.from(head.querySelectorAll('h1, .btn:not([hidden]), #cancel')).map((item) => [item, item.getBoundingClientRect()]).filter(([, box]) => box.width > 0);
          for (const [one, a] of controls) {
            for (const [other, b] of controls) {
              if (one !== other && a.left < b.right - 0.5 && b.left < a.right - 0.5 && a.top < b.bottom - 0.5 && b.top < a.bottom - 0.5) {
                throw new Error((one.id || one.tagName) + ' overlaps ' + (other.id || other.tagName));
              }
            }
          }
          if (!head) throw new Error('The switch is not in the transcript head');
          if (Boolean(toggle.closest('.live-transcript-dock')) !== docked) throw new Error('The switch is not where the transcript is');
          const bounds = head.getBoundingClientRect();
          if (head.scrollWidth > head.clientWidth) throw new Error('The transcript head overflows');
          for (const item of head.querySelectorAll('h1, .btn:not([hidden])')) {
            const box = item.getBoundingClientRect();
            if (box.width === 0) continue;
            if (box.left < bounds.left - 0.5 || box.right > bounds.right + 0.5 || box.bottom > bounds.bottom + 0.5) {
              throw new Error(item.id + ' spills out of the transcript head at ' + JSON.stringify(box));
            }
            if (item.scrollWidth > item.clientWidth + 1) throw new Error(item.id + ' clips its label');
          }
          if (!window.standInTextVisible(toggle)) throw new Error('The switch cannot be read whole');
        }
        """;

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void The_switch_turns_the_test_off_and_on_from_the_transcript_head_and_fits(int width, int height)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        rig.PageSays("""{"type":"intent","id":900,"name":"start-headphone-test","arguments":{}}""");
        rig.WaitForView(view => (bool?)view["headphoneTest"]!["awaitingHold"] == true);
        rig.Hold();
        rig.Steps.EndRecognize("こんにちは");
        rig.Steps.EndTranslate("Hello");
        rig.Steps.EndSynthesize();
        rig.Settle();
        var on = rig.View.ToJsonString();
        var entry = rig.Entry(1).ToJsonString();
        var translating = rig.View.DeepClone();
        translating["outgoing"]!["mode"] = "translating";
        translating["headphoneTest"]!["active"] = false;
        translating["headphoneTest"]!["awaitingHold"] = false;

        var whileOn = RunAtCssViewport(width, height, [
            Deliver(on), Deliver(entry),
            Inspect(new { shown = true, @checked = true, docked = false, whole = false }),
            Click("nav-profiles"),
            Inspect(new { shown = true, @checked = true, docked = true, whole = true }),
            Click("headphone-test-switch"),
            Click("nav-session"),
            Deliver(translating.ToJsonString()),
            Inspect(new { shown = false, @checked = false, docked = false, whole = false }),
        ], Inspection);
        rig.PageSays(IntentPost(whileOn, "stop-headphone-test"));
        rig.Settle();
        Assert.False((bool)rig.View["headphoneTest"]!["active"]!);

        var whileOff = RunAtCssViewport(width, height, [
            Deliver(rig.View.ToJsonString()), Deliver(rig.Entry(1).ToJsonString()),
            Inspect(new { shown = true, @checked = false, docked = false, whole = false }),
            Click("headphone-test-switch"),
        ], Inspection);
        rig.PageSays(IntentPost(whileOff, "start-headphone-test"));
        rig.WaitForView(view => (bool?)view["headphoneTest"]!["awaitingHold"] == true);
    }

    [Fact]
    public void The_sounds_hint_and_the_conversation_memory_dismiss_button_say_what_they_cover()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var page = Run(Deliver(rig.View.ToJsonString()));

        Assert.Contains("Cancel", page.TextOf("mode-sounds-hint"), StringComparison.Ordinal);
        Assert.Equal("Push-to-talk outside Translating", page.TextOf("press-sound-label"));
        Assert.Contains("once per hold", page.TextOf("press-sound-hint"), StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Dismiss conversation memory feedback\"", page.Dom, StringComparison.Ordinal);
        Assert.DoesNotContain("recent conversation feedback", page.Dom, StringComparison.Ordinal);
    }

    private static string IntentPost(PageRun page, string name) =>
        Assert.Single(page.Posted, message => (string?)JsonNode.Parse(message)!["name"] == name);
}
