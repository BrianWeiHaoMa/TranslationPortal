using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's key chips (G11): each shows its whole key in the host's words and names its hotkey as its Hotkeys &amp;
/// sounds row does, wrapping rather than cutting a key, with what the side column cannot hold reached by its own scroll;
/// an assigned chip is a control that opens its row waiting for a new key, as an unassigned one does. On Hotkeys &amp;
/// sounds beside the docked transcript, a short key keeps Change and Clear on its line and a long chord shows whole.
/// </summary>
public sealed class SessionKeyChipsPageTests
{
    // Ctrl + Alt + Shift chords on every key Session shows, and a mouse's side button on one.
    private static readonly Dictionary<string, string> Chords = new()
    {
        ["pass-through"] = "Ctrl + Alt + Shift + F9",
        ["off"] = "Ctrl + Alt + Shift + F10",
        ["cancel"] = "Ctrl + Alt + Shift + F11",
        ["incoming"] = "Ctrl + Alt + Shift + Mouse 4",
    };

    [Theory]
    [InlineData(800, 580, TextSize.Standard)]
    [InlineData(819, 512, TextSize.Larger)]
    [InlineData(1280, 800, TextSize.Standard)]
    public void Every_chip_shows_its_whole_key_and_its_rows_name_and_the_column_reaches_what_does_not_fit(int width, int height, TextSize size)
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.ChooseTextSize(size).IsSaved);
        var state = SessionFitStates.Fullest(rig);
        RunAtCssViewport(width, height, [.. state.Shown(), Deliver(WithChords(rig)), Inspect(new { chords = Chords })], """
            function inspectPage({ chords }) {
              const side = document.querySelector('.side');
              const shown = element => element.getClientRects().length > 0;
              const chips = [...side.querySelectorAll('.keys-line > *')].filter(shown);
              const expected = innerWidth >= 1280 ? 4 : 3;
              if (chips.length !== expected) throw new Error(chips.length + ' chips show at ' + innerWidth + ' x ' + innerHeight);
              for (const chip of chips) {
                const hotkey = chip.dataset.assignHotkey;
                const kbd = chip.querySelector('.kbd');
                const label = chip.querySelector('.key-label');
                if (!kbd || kbd.textContent !== chords[hotkey]) throw new Error('The ' + hotkey + ' chip shows ' + (kbd && kbd.textContent));
                const row = document.querySelector('[data-hotkey-row="' + hotkey + '"] .title').textContent;
                if (label.textContent !== row) throw new Error('The ' + hotkey + ' chip says "' + label.textContent + '", its row "' + row + '"');
                for (const part of [chip, kbd, label]) {
                  if (part.scrollWidth > part.clientWidth + 0.5 || part.scrollHeight > part.clientHeight + 0.5) {
                    throw new Error('"' + part.textContent + '" is cut at ' + innerWidth + ' x ' + innerHeight);
                  }
                }
                const card = chip.closest('.side-card').getBoundingClientRect();
                const box = chip.getBoundingClientRect();
                if (box.left < card.left - 0.5 || box.right > card.right + 0.5) throw new Error('"' + chip.textContent + '" leaves its card');
              }
              if (side.scrollWidth > side.clientWidth + 0.5) throw new Error('The side column overflows sideways');
              const column = side.getBoundingClientRect();
              if (column.bottom > innerHeight + 0.5 || column.right > innerWidth + 0.5) throw new Error('The window cuts the side column');
              side.scrollTop = side.scrollHeight;
              const last = [...side.children].filter(shown).at(-1).getBoundingClientRect();
              if (last.bottom > column.bottom + 0.5) throw new Error('The column\'s scroll does not reach its last card');
              side.scrollTop = 0;
            }
            """);
    }

    [Theory]
    [InlineData("pass-through")]
    [InlineData("off")]
    [InlineData("cancel")]
    [InlineData("incoming")]
    public void An_assigned_chip_answers_the_pointer_and_opens_its_row_waiting_where_Escape_leaves_the_key(string hotkey)
    {
        using var app = new AppRig();
        AssignShortKeys(app);
        app.PageLoaded();
        var words = Words(Latest(app), hotkey);
        Assert.NotNull(words);

        var (looks, height, asked, waiting, posted) = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ReduceMotion();
            var box = page.Evaluate<double[]>(Chip(hotkey) + ".getBoundingClientRect(); return [box.left, box.top, box.width, box.height]; })()");
            var look = Chip(hotkey) + "; return getComputedStyle(chip).backgroundImage; })()";
            var idle = page.Evaluate<string>(look);
            page.Move(box[0] + 4, box[1] + (box[3] / 2));
            var hovered = page.Evaluate<string>(look);
            page.Press(box[0] + 4, box[1] + (box[3] / 2));
            page.Release(box[0] + 4, box[1] + (box[3] / 2));
            return ((idle, hovered), box[3], Asked(page, hotkey), Waiting(page, hotkey), page.Intents());
        });

        Assert.NotEqual(looks.idle, looks.hovered);
        Assert.True(height >= 24, $"The {hotkey} chip is {height} px tall");
        Assert.True(asked, "Hotkeys & sounds is not open");
        Assert.True(waiting, $"The {hotkey} row is not waiting");

        // The host takes the page's own ask; Escape then backs out and the row shows the key it had.
        var at = app.Sent.Count;
        app.PageSays(Assert.Single(posted));
        app.Settle();
        Assert.Equal(hotkey, (string?)Latest(app)["waiting"]);
        var state = PressForAssignment(app, KeyboardKey.Escape);
        Assert.Equal(words, Words(state, hotkey));
        var after = Run([.. app.Sent.Take(at).Select(Deliver), Click("nav-hotkeys"), .. app.Sent.Skip(at).Select(Deliver)]);
        Assert.Equal(words, after.TextOf($"{hotkey}-hotkey-words"));
        Assert.Empty(Confirmations(app));
    }

    [Fact]
    public void An_assigned_chip_is_reached_by_Tab_and_opens_its_row_waiting_on_Enter()
    {
        using var app = new AppRig();
        AssignShortKeys(app);
        app.PageLoaded();

        var (reached, asked, waiting) = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var reached = false;
            for (var tab = 0; tab < 80 && !reached; tab++)
            {
                page.Key("Tab", 0x09);
                reached = page.Evaluate<bool>("document.activeElement?.dataset?.assignHotkey === 'off'");
            }

            page.KeyWithText("Enter", 0x0D, "\r");
            return (reached, Asked(page, "off"), Waiting(page, "off"));
        });

        Assert.True(reached, "Tab never reaches the off chip");
        Assert.True(asked, "Enter on the chip asks nothing");
        Assert.True(waiting, "The off row is not waiting");
    }

    [Fact]
    public void With_a_changed_profile_draft_an_assigned_chip_waits_behind_the_discard_question()
    {
        using var app = new AppRig();
        AssignLongHotkeys(app);
        var first = app.Settings.CreateProfile("First", Language.Japanese, Language.English, "").ProfileId!;
        Assert.True(app.Settings.SelectProfile(first).IsSaved);
        app.PageLoaded();
        PageStep[] asked = [.. app.Sent.Select(Deliver), Click("profile-chip"), Click("profile-menu-edit"), FocusId("profile-context"),
            TypeIn("profile-context", "Changed"), PointerClick("[data-assign-hotkey=\"cancel\"]")];

        var held = Run(asked);
        Assert.True(held.IsShown("discard-profile-draft"));
        Assert.True(held.IsHidden("hotkeys-view"));
        Assert.DoesNotContain(held.Posted, message => message.Contains("assign-hotkey", StringComparison.Ordinal));

        var discarded = Run([.. asked, Click("discard-profile-draft")]);
        Assert.True(discarded.IsShown("hotkeys-view"));
        var intent = JsonNode.Parse(Assert.Single(OutgoingControlsPage.Intents(discarded)))!;
        Assert.Equal("assign-hotkey", (string?)intent["name"]);
        Assert.Equal("cancel", (string?)intent["arguments"]!["hotkey"]);
    }

    [Fact]
    public void Beside_the_docked_transcript_a_short_key_keeps_Change_and_Clear_on_its_line_and_a_long_chord_shows_whole()
    {
        using var app = new AppRig();
        AssignLongHotkeys(app);
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 1)["accepted"]!);
        var hotkeys = Latest(app);
        hotkeys["rows"]!.AsArray().Single(row => (string?)row!["hotkey"] == "off")!["words"] = "F10";

        var page = RunAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Deliver(hotkeys.ToJsonString()), Click("nav-hotkeys"), Inspect(true)], """
            function inspectPage() {
              if (document.getElementById('live-transcript-dock').hidden) throw new Error('The transcript is not docked');
              const middle = element => { const box = element.getBoundingClientRect(); return box.top + box.height / 2; };
              const key = document.getElementById('off-hotkey-words');
              const change = document.getElementById('assign-off-hotkey');
              const clear = document.getElementById('clear-off-hotkey');
              if (key.textContent !== 'F10' || change.textContent !== 'Change' || clear.hidden) throw new Error('The off row is not F10 with Change and Clear');
              for (const control of [change, clear]) {
                if (Math.abs(middle(control) - middle(key)) > 1) throw new Error(control.id + ' is not on the line of F10');
              }
              for (const hotkey of ['cancel', 'incoming', 'push-to-talk', 'pass-through']) {
                const words = document.getElementById(hotkey + '-hotkey-words');
                const box = document.getElementById(hotkey + '-hotkey-box').getBoundingClientRect();
                const shown = words.getBoundingClientRect();
                if (words.scrollWidth > words.clientWidth + 0.5 || words.scrollHeight > words.clientHeight + 0.5) throw new Error(hotkey + "'s key is cut");
                if (shown.left < box.left || shown.right > box.right + 0.5 || shown.bottom > box.bottom + 0.5) throw new Error(hotkey + "'s key leaves its box");
                for (const button of document.getElementById(hotkey + '-hotkey-box').querySelectorAll('.hotkey-idle button:not([hidden])')) {
                  const control = button.getBoundingClientRect();
                  if (control.right > box.right + 0.5 || control.bottom > box.bottom + 0.5) throw new Error(button.id + ' leaves its box');
                }
              }
            }
            """);
        Assert.False(page.IsHidden("hotkeys-view"));
    }

    // Keys short enough that Session shows its full form, Translate on/off's chip among them, at 1280 x 800.
    private static void AssignShortKeys(AppRig app)
    {
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.A, HotkeyModifiers.Ctrl)).IsSaved);
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Incoming, HotkeysRig.Button(MouseButton.X1)).IsSaved);
    }

    private static string WithChords(AppRig rig)
    {
        var hotkeys = Latest(rig);
        foreach (var (hotkey, words) in Chords)
        {
            hotkeys["rows"]!.AsArray().Single(row => (string?)row!["hotkey"] == hotkey)!["words"] = words;
        }

        return hotkeys.ToJsonString();
    }

    private static string Chip(string hotkey) =>
        "(() => { const chip = document.querySelector('.keys-line [data-assign-hotkey=" + JsonSerializer.Serialize(hotkey) + "]');"
        + " chip.scrollIntoView({ block: 'nearest' }); const box = chip";

    private static bool Asked(PointerSession page, string hotkey) =>
        !page.Evaluate<bool>("document.getElementById('hotkeys-view').hidden")
        && page.Intents().Any(intent => (string?)JsonNode.Parse(intent)!["name"] == "assign-hotkey"
            && (string?)JsonNode.Parse(intent)!["arguments"]!["hotkey"] == hotkey);

    private static bool Waiting(PointerSession page, string hotkey) =>
        page.Evaluate<bool>($"document.getElementById('{hotkey}-hotkey-box').classList.contains('is-recording')");
}
