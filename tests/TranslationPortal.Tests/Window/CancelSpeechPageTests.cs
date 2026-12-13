using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Cancel speech is offered exactly while the host says a cancel can act (G12): on Session it stays in place, disabled
/// at rest and tinted while it can act; docked it keeps its slot and shows only while it can act, so the dock's other
/// controls never move. Focus left on it moves to a control still shown. Conversation memory's Clear likewise waits for
/// something remembered (G24).
/// </summary>
public sealed class CancelSpeechPageTests
{
    private static readonly TimeSpan Held = TimeSpan.FromMilliseconds(200);

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Cancel_speech_shows_while_a_hold_can_be_cancelled_and_the_docks_other_controls_never_move(int width, int height)
    {
        using var rig = Translating();
        var idle = rig.Sent.Count;
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(Held);
        Assert.True((bool)rig.View["outgoing"]!["cancelCanAct"]!);

        var docked = RunAtCssViewport(width, height, [
            .. rig.Sent.Take(idle).Select(Deliver), Click("nav-profiles"), Inspect(new { phase = "idle" }),
            .. rig.Sent.Skip(idle).Select(Deliver), Inspect(new { phase = "held" }),
        ], """
            let idleBoxes;
            // Measured in the dock's header row: the dock itself can grow as entries arrive.
            function boxes() {
              const head = document.querySelector('#live-transcript-dock .pane-head').getBoundingClientRect();
              return ['copy-transcript', 'dock-open-session', 'headphone-test-switch']
                .filter(id => document.getElementById(id).getClientRects().length > 0).map(id => {
                const box = document.getElementById(id).getBoundingClientRect();
                return [id, box.x - head.x, box.y - head.y, box.width, box.height];
              });
            }
            function inspectPage({ phase }) {
              const cancel = document.getElementById('cancel');
              if (!cancel.closest('#live-transcript-dock')) throw new Error(phase + ': Cancel speech is not in the dock');
              const seen = getComputedStyle(cancel).visibility === 'visible' && cancel.getClientRects().length > 0;
              if (seen !== (phase === 'held')) throw new Error(phase + ': Cancel speech seen is ' + seen);
              if (cancel.hidden || cancel.getBoundingClientRect().width === 0) throw new Error(phase + ': Cancel speech gave up its slot');
              const now = JSON.stringify(boxes());
              if (boxes().length < 2) throw new Error(phase + ': the dock shows too few controls to compare');
              idleBoxes ??= now;
              if (now !== idleBoxes) throw new Error(phase + ': the dock moved from ' + idleBoxes + ' to ' + now);
            }
            """);
        Assert.Equal("Cancel speech", docked.TextOf("cancel"));
        // Its text stays "Open Session"; the narrow dock shows its last word (a span), its full name kept as its aria-label.
        Assert.Equal("Open Session", Regex.Replace(docked.TextOf("dock-open-session"), "<[^>]+>", ""));
        Assert.False(docked.IsDisabled("cancel"));
    }

    [Fact]
    public void On_Session_Cancel_speech_is_disabled_at_rest_tinted_during_a_hold_and_its_click_ends_the_hold()
    {
        using var rig = Translating();
        var rest = Run([.. rig.Sent.Select(Deliver), ReadStyle("#cancel", "background-color")]);
        Assert.Equal("Cancel speech", rest.TextOf("cancel"));
        Assert.True(rest.IsDisabled("cancel"));

        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(Held);
        var held = Run([.. rig.Sent.Select(Deliver), ReadStyle("#cancel", "background-color"), Click("cancel")]);
        Assert.False(held.IsDisabled("cancel"));
        Assert.NotEqual(rest.Styles["#cancel background-color"], held.Styles["#cancel background-color"]);

        rig.PageSays(Assert.Single(Intents(held), intent => (string?)JsonNode.Parse(intent)!["name"] == "cancel"));
        // "An utterance it discards before any words were recognized for it leaves no entry" (G12, G18).
        Assert.Equal([1], rig.WithdrawnSent);
        Assert.False((bool)rig.View["microphoneMeter"]!["capturing"]!);
        Assert.True(Run([.. rig.Sent.Select(Deliver)]).IsDisabled("cancel"));
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
    }

    [Theory]
    [InlineData(false, "session-capture-push-to-talk")]
    [InlineData(true, "dock-open-session")]
    public void Enter_on_Cancel_speech_leaves_focus_on_the_next_control_still_shown(bool dock, string next)
    {
        using var rig = Translating();
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(Held);
        PageStep[] place = dock ? [Click("nav-profiles")] : [];
        PageStep[] press = [.. rig.Sent.Select(Deliver), .. place, FocusId("cancel"), PressKey("cancel", "Enter")];
        var pressed = Run(press);
        var before = rig.Sent.Count;
        rig.PageSays(Assert.Single(Intents(pressed), intent => (string?)JsonNode.Parse(intent)!["name"] == "cancel"));

        var answered = Run([.. press, .. rig.Sent.Skip(before).Select(Deliver)]);

        Assert.True(answered.IsDisabled("cancel"));
        Assert.Equal(next, answered.FocusedId);
        Assert.True(answered.IsShown(next));
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
    }

    [Fact]
    public void A_standing_detector_failure_names_Cancel_speech_which_is_then_offered()
    {
        using var rig = Translating();
        var view = rig.View.DeepClone();
        view["outgoing"]!["speechDetectionFailure"] = "The speech detector failed.";
        view["outgoing"]!["cancelCanAct"] = true;

        var page = Run([.. rig.Sent.Select(Deliver), Deliver(view.ToJsonString())]);

        Assert.Contains("Use Cancel speech to retry capture.", page.TextOf("speech-detection-failure"), StringComparison.Ordinal);
        Assert.False(page.IsDisabled("cancel"));
    }

    [Fact]
    public void Clear_is_offered_only_while_conversation_memory_holds_something()
    {
        using var rig = Translating();
        Assert.Equal(0, (int)rig.View["recentConversation"]!["count"]!);
        var remembered = rig.View.DeepClone();
        remembered["recentConversation"]!["count"] = 2;
        remembered["recentConversation"]!["canEmpty"] = true;

        Assert.True(Run([.. rig.Sent.Select(Deliver)]).IsDisabled("empty-conversation"));
        Assert.False(Run([.. rig.Sent.Select(Deliver), Deliver(remembered.ToJsonString())]).IsDisabled("empty-conversation"));
    }

    [Fact]
    public void Enter_on_Clear_empties_memory_and_leaves_focus_on_a_control_still_shown()
    {
        using var rig = Translating();
        rig.Hold();
        rig.Steps.EndRecognize("右に敵がいる");
        rig.Steps.EndTranslate("Enemy on the right");
        rig.Steps.EndSynthesize();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, (int)rig.View["recentConversation"]!["count"]!);
        PageStep[] press = [.. rig.Sent.Select(Deliver), FocusId("empty-conversation"), PressKey("empty-conversation", "Enter")];
        var pressed = Run(press);
        var before = rig.Sent.Count;
        rig.PageSays(Assert.Single(Intents(pressed), intent => (string?)JsonNode.Parse(intent)!["name"] == "empty-conversation"));

        var answered = Run([.. press, .. rig.Sent.Skip(before).Select(Deliver)]);

        Assert.True(answered.IsDisabled("empty-conversation"));
        Assert.NotEqual("", answered.FocusedId);
        Assert.NotEqual("empty-conversation", answered.FocusedId);
        Assert.True(answered.IsShown(answered.FocusedId));
    }

    private static AppRig Translating()
    {
        var rig = new AppRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating", 1)["accepted"]!);
        return rig;
    }

    private static List<string> Intents(PageRun page) =>
        [.. page.Posted.Where(message => (string?)JsonNode.Parse(message)!["type"] == "intent")];
}
