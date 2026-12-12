using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Non-Session views centre their capped column in the room they have, with and without the docked transcript beside
/// them: equal margins on both sides once the room is wider than the cap, controls pressed while dock presence is
/// unchanged staying under the pointer, growing a scrollbar never shifting the column sideways, and turning Listening
/// on in Incoming (which brings the dock) keeping the switch inside the window and focused (G18, G25).
/// </summary>
public sealed class CentredViewsLayoutPageTests
{
    private static readonly CallAppChoice CallApp = new(@"C:\Apps\ExampleCall\ExampleCall.exe", "Example Call", "Example");

    private static readonly string[] NonSessionNavs =
    [
        "nav-profiles", "nav-engines", "nav-audio-devices",
        "nav-outgoing", "nav-incoming", "nav-hotkeys", "nav-voices", "nav-general",
    ];

    [Theory]
    [InlineData(1920, 1009, false)]
    [InlineData(1920, 1009, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    [InlineData(800, 580, false)]
    [InlineData(800, 580, true)]
    public void Every_non_Session_view_centres_its_capped_column_and_keeps_pressed_controls_under_the_pointer(
        int width, int height, bool docked)
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.CreateProfile("Work calls – Mandarin", Language.MandarinChinese, Language.English, "").IsSaved);
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-CTR1"));
        if (docked)
        {
            Assert.True((bool)rig.PageAsks("translating", 901)["accepted"]!);
        }

        rig.Settle();
        var models = WindowMessages.LocalModels(new LocalModelsState(true, true, 1024 * 1024, null, null), removing: false);
        PageStep[] initial = [.. rig.Sent.Select(Deliver), Deliver(models)];

        var faults = OperateAtCssViewport(width, height, initial, "", page =>
        {
            var found = new List<string>();
            foreach (var nav in NonSessionNavs)
            {
                page.ClickId(nav);
                var check = page.Evaluate<string[]>("""
                    (() => {
                      const problems = [];
                      const panel = [...document.querySelectorAll('[data-panel]')].find((el) => !el.hidden && el.getClientRects().length);
                      const pageEl = panel.matches('.page') ? panel : panel.querySelector('.page');
                      const room = panel.getBoundingClientRect();
                      const children = [...pageEl.children].filter((el) => !el.hidden && el.getClientRects().length);
                      if (children.length === 0) return [panel.id + ' has no visible content'];
                      for (const child of children) {
                        const box = child.getBoundingClientRect();
                        if (box.width > 1120.5) problems.push(panel.id + ' child wider than 1120 px: ' + box.width);
                        if (box.left < room.left - 0.5 || box.right > room.right + 0.5) problems.push(panel.id + ' child leaves its room');
                        const leftRoom = box.left - room.left;
                        const rightRoom = room.right - box.right;
                        if (room.width > 1144 && Math.abs(leftRoom - rightRoom) > 1.5) {
                          problems.push(panel.id + ' is not centred in its room (' + room.width.toFixed(1) + ' px): left ' + leftRoom.toFixed(1) + ', right ' + rightRoom.toFixed(1));
                        }
                      }
                      return problems;
                    })()
                    """);
                found.AddRange(check);
            }

            // Pressing a control while dock presence is unchanged keeps that control under the pointer (zero sideways shift).
            (string Nav, string Control)[] presses =
            [
                ("nav-profiles", "separate-incoming-toggle"),
                ("nav-engines", "local-engine-row"),
                ("nav-outgoing", "outgoing-capture-open-mic"),
                ("nav-general", "theme-option-light"),
            ];
            foreach (var (nav, control) in presses)
            {
                page.ClickId(nav);
                var before = page.Evaluate<double[]>($$"""
                    (() => {
                      const el = document.getElementById({{JsonSerializer.Serialize(control)}});
                      el.scrollIntoView({ block: 'nearest' });
                      const b = el.getBoundingClientRect();
                      return [b.left + b.width / 2, b.top + b.height / 2, b.left, b.top];
                    })()
                    """);
                page.Move(before[0], before[1]);
                page.Press(before[0], before[1]);
                page.Release(before[0], before[1]);
                var after = page.Evaluate<JsonObject>($$"""
                    (() => {
                      const el = document.getElementById({{JsonSerializer.Serialize(control)}});
                      const b = el.getBoundingClientRect();
                      const hit = document.elementFromPoint({{before[0]}}, {{before[1]}});
                      return { left: b.left, top: b.top, under: Boolean(hit && (hit === el || el.contains(hit))) };
                    })()
                    """);
                if (Math.Abs((double)after["left"]! - before[2]) > 0.5 || !(bool)after["under"]!)
                {
                    found.Add($"{control} in {nav} moved off the pointer: left {before[2]:0.0} -> {(double)after["left"]!:0.0}, under={(bool)after["under"]!}");
                }
            }

            return found;
        });

        Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
    }

    [Theory]
    [InlineData(1920, 1009)]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Growing_a_scrollbar_does_not_shift_a_centred_view_sideways(int width, int height)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Settle();

        var delta = OperateAtCssViewport(width, height, [.. rig.Sent.Select(Deliver), Click("nav-profiles")], "", page =>
        {
            var before = page.Evaluate<JsonObject>("""
                (() => {
                  const pane = document.querySelector('#profiles-view > .page');
                  const head = pane.querySelector('.page-head').getBoundingClientRect();
                  return { scrolls: pane.scrollHeight > pane.clientHeight, left: head.left, width: head.width };
                })()
                """);
            Assert.False((bool)before["scrolls"]!, "Profiles already scrolled before extra rows were added.");

            for (var i = 0; i < 18; i++)
            {
                Assert.True(rig.Settings.CreateProfile($"Extra profile {i + 1}", Language.Japanese, Language.English, "Context line").IsSaved);
            }

            rig.Settle();
            page.Deliver(rig.View.ToJsonString());

            var after = page.Evaluate<JsonObject>("""
                (() => {
                  const pane = document.querySelector('#profiles-view > .page');
                  const head = pane.querySelector('.page-head').getBoundingClientRect();
                  return { scrolls: pane.scrollHeight > pane.clientHeight, left: head.left, width: head.width };
                })()
                """);
            Assert.True((bool)after["scrolls"]!, "Profiles did not grow a scrollbar after adding rows.");
            return (Math.Abs((double)after["left"]! - (double)before["left"]!), Math.Abs((double)after["width"]! - (double)before["width"]!));
        });

        Assert.True(delta.Item1 <= 0.1, $"Growing a scrollbar shifted the column left edge by {delta.Item1:0.##} px.");
        Assert.True(delta.Item2 <= 0.1, $"Growing a scrollbar changed the column width by {delta.Item2:0.##} px.");
    }

    [Theory]
    [InlineData(1920, 1009)]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Turning_Listening_on_in_Incoming_brings_the_dock_and_keeps_the_switch_inside_the_window_and_focused(
        int width, int height)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.ChooseCallApp(CallApp).IsSaved);
        rig.Edge.AddProcess(100, 0, 300, CallApp.Path, CallApp.ProductName, CallApp.CompanyName,
            format: new AudioFormat(CapturedBlock.SampleRate, 1));
        rig.PageLoaded();
        // Unlock listening with a switch, then leave both directions off so Listening's toggle is what brings the dock.
        Assert.True((bool)rig.PageAsks("pass-through", 900)["accepted"]!);
        Assert.True((bool)rig.PageAsks("off", 901)["accepted"]!);
        rig.Settle();

        var result = OperateAtCssViewport(width, height, [.. rig.Sent.Select(Deliver), Click("nav-incoming")], "", page =>
        {
            Assert.True(page.Evaluate<bool>("document.getElementById('live-transcript-dock').hidden"), "Dock was already shown before Listening was toggled.");
            var before = page.Evaluate<double[]>("""
                (() => {
                  const el = document.getElementById('listening');
                  el.scrollIntoView({ block: 'nearest' });
                  const b = el.getBoundingClientRect();
                  return [b.left, b.top, b.right, b.bottom];
                })()
                """);
            page.ClickId("listening");
            var intent = JsonNode.Parse(Assert.Single(page.Intents()))!.AsObject();
            Assert.Equal("set-listening", (string?)intent["name"]);
            var pageId = (long)intent["id"]!;
            var at = rig.Sent.Count;
            intent["id"] = 950L;
            rig.PageSays(intent.ToJsonString());
            rig.Settle();
            foreach (var message in rig.Sent.Skip(at))
            {
                var node = JsonNode.Parse(message)!.AsObject();
                if ((string?)node["type"] == WindowMessages.AnswerType && (long)node["id"]! == 950L)
                {
                    node["id"] = pageId;
                }

                page.Deliver(node.ToJsonString());
            }

            var after = page.Evaluate<JsonObject>("""
                (() => {
                  const el = document.getElementById('listening');
                  const b = el.getBoundingClientRect();
                  const dock = document.getElementById('live-transcript-dock');
                  return {
                    dockShown: !dock.hidden && dock.getClientRects().length > 0,
                    checked: el.checked,
                    focused: document.activeElement === el,
                    left: b.left,
                    top: b.top,
                    right: b.right,
                    bottom: b.bottom,
                    inside: b.left >= 0 && b.top >= 0 && b.right <= innerWidth + 0.5 && b.bottom <= innerHeight + 0.5,
                  };
                })()
                """);
            return (BeforeLeft: before[0], After: after);
        });

        Assert.True((bool)result.After["dockShown"]!, "Turning Listening on did not bring the dock.");
        Assert.True((bool)result.After["checked"]!, "Listening switch did not save on.");
        Assert.True((bool)result.After["focused"]!, "Listening switch lost focus after bringing the dock.");
        Assert.True((bool)result.After["inside"]!, $"Listening switch moved outside the window at {width}x{height}.");
    }
}
