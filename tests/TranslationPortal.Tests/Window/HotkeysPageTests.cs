using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The Hotkeys &amp; sounds view in the shipped page, given only what the composed app sent it (G11, G30, Composition
/// Hotkeys and Window).
/// </summary>
public sealed class HotkeysPageTests
{
    private const string OpenHotkeys = "nav-hotkeys";

    private static List<JsonObject> Intents(PageRun page) =>
        [.. page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == "intent")];

    [Fact]
    public void The_view_shows_each_hotkey_by_name_an_unassigned_one_and_the_saved_silencing()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.KeypadEnter, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift)).IsSaved);
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        app.PageLoaded();

        var page = RunAtCssViewport(800, 580, [.. app.Sent.Select(Deliver), Click(OpenHotkeys), Inspect(true)], """
            function inspectPage() {
              const row = document.querySelector('[data-hotkey-row="pass-through"]');
              const title = row.querySelector('.title').textContent;
              const hint = row.querySelector('.sub').textContent;
              if (title !== 'Translate on/off') throw Error('Hotkey title: ' + title);
              if (hint !== 'Pass-through if Translating. Otherwise starts Translating.') throw Error('Hotkey hint: ' + hint);
              const assign = document.getElementById('assign-pass-through-hotkey');
              const stop = document.getElementById('stop-assigning-pass-through-hotkey');
              const dismiss = row.querySelector('.message-close');
              if (assign.getAttribute('aria-label') !== 'Assign the Translate on/off hotkey'
                  || stop.getAttribute('aria-label') !== 'Stop assigning the Translate on/off hotkey'
                  || dismiss.getAttribute('aria-label') !== 'Dismiss the refusal of the Translate on/off hotkey')
                throw Error('Assignment controls lack the hotkey name');
            }
            """);

        Assert.True(page.IsShown("hotkeys-view"));
        Assert.Equal("Translate on/off", (string?)Latest(app)["rows"]!.AsArray()
            .Single(row => (string?)row!["hotkey"] == "pass-through")!["label"]);
        Assert.Equal("F8", page.TextOf("push-to-talk-hotkey-words"));
        Assert.Equal("Key 43", page.TextOf("pass-through-hotkey-words"));
        Assert.Equal("Not assigned", page.TextOf("off-hotkey-words"));
        // The stand-in layout's names for Ctrl and Shift, which no page could have typed in.
        Assert.Equal("Strg + Umschalt + Num Enter", page.TextOf("cancel-hotkey-words"));
        Assert.True(page.IsHidden("clear-off-hotkey"));
        Assert.False(page.IsHidden("clear-cancel-hotkey"));
        Assert.False(page.Has("clear-push-to-talk-hotkey"));
        Assert.Matches("id=\"mode-sounds-switch\"[^>]*aria-checked=\"false\"", page.Dom);
        Assert.False(page.IsDisabled("assign-off-hotkey"));
        Assert.DoesNotContain("is-recording", page.Dom, StringComparison.Ordinal);
    }

    [Fact]
    public void While_a_hotkey_waits_the_page_swallows_keys_disables_its_buttons_and_leaving_the_view_stops_the_assignment()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var loaded = app.Sent.Count;
        var asking = Run([.. app.Sent.Select(Deliver), Click(OpenHotkeys), Click("assign-off-hotkey")]);
        var assign = Assert.Single(Intents(asking));
        Assert.Equal("assign-hotkey", (string?)assign["name"]);
        Assert.Equal("off", (string?)assign["arguments"]!["hotkey"]);
        app.PageSays(assign.ToJsonString());
        var answered = app.Sent.Skip(loaded).ToList();

        // The page asks again in a run of its own, receiving what the app sent for its ask.
        var page = Run([
            .. app.Sent.Take(loaded).Select(Deliver), Click(OpenHotkeys), Click("assign-off-hotkey"),
            .. answered.Select(Deliver),
            PressKey("assign-off-hotkey", " "), PressKey("assign-off-hotkey", "Enter"), PressKey("stop-assigning-off-hotkey", "Escape"),
            Click("assign-cancel-hotkey"), Click(OpenHotkeys), Click("nav-general"),
        ]);

        Assert.DoesNotContain(page.Posted, text => text.Contains("stand-in-key-passed", StringComparison.Ordinal));
        var shownWhileWaiting = page.ShownWhenPosted[page.Posted.ToList().FindLastIndex(text => text.Contains("stop-assigning-hotkey", StringComparison.Ordinal))];
        // The prompt is the waiting row's own, in place of its key: "the waiting prompt ... shown on the row itself".
        Assert.Contains("Press a key or combination", shownWhileWaiting, StringComparison.Ordinal);
        var intents = Intents(page);
        Assert.Equal(["assign-hotkey", "stop-assigning-hotkey"], intents.Select(intent => (string?)intent["name"]));
        Assert.True(page.IsDisabled("assign-push-to-talk-hotkey"));
        Assert.True(page.IsDisabled("assign-cancel-hotkey"));

        app.PageSays(new JsonObject
        {
            ["type"] = "intent",
            ["id"] = 2,
            ["name"] = (string?)intents[1]["name"],
            ["arguments"] = new JsonObject(),
        }.ToJsonString());
        Assert.Null(Latest(app)["waiting"]);
    }

    [Fact]
    public void A_key_press_reaches_the_page_while_no_hotkey_waits()
    {
        using var app = new AppRig();
        app.PageLoaded();

        var page = Run([.. app.Sent.Select(Deliver), Click(OpenHotkeys), PressKey("assign-off-hotkey", "Enter")]);

        // The control the press reached starts an assignment, as a click does.
        Assert.Contains(page.Posted, text => text.Contains("stand-in-key-passed", StringComparison.Ordinal));
        Assert.Equal("assign-hotkey", (string?)Assert.Single(Intents(page))["name"]);
    }

    [Fact]
    public void A_refused_combination_is_shown_with_its_reason_and_the_hotkeys_as_they_stay()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.True(Assign(app, "off", id: 1));
        PressForAssignment(app, KeyboardKey.F9);

        var page = Run([.. app.Sent.Select(Deliver), Click(OpenHotkeys)]);

        // On the row that was being assigned, "not at the top of the card".
        Assert.Equal("Key 43 is already the Translate on/off hotkey. Off stays unassigned.", page.TextOf("off-hotkey-refusal-text"));
        Assert.False(page.IsHidden("off-hotkey-refusal"));
        Assert.Equal("Not assigned", page.TextOf("off-hotkey-words"));
        Assert.Equal("Key 43", page.TextOf("pass-through-hotkey-words"));
        Assert.DoesNotContain("is-recording", page.Dom, StringComparison.Ordinal);
    }

    [Fact]
    public void Clearing_and_silencing_through_the_page_send_their_intents_and_show_the_saved_result()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        app.PageLoaded();
        var loaded = app.Sent.Count;

        var asking = Run([.. app.Sent.Select(Deliver), Click(OpenHotkeys), Click("clear-off-hotkey"), Click("mode-sounds-switch")]);
        var intents = Intents(asking);
        Assert.Equal(["clear-hotkey", "set-mode-sounds-silenced"], intents.Select(intent => (string?)intent["name"]));
        Assert.Equal("true", (string?)intents[1]["arguments"]!["value"]);
        foreach (var intent in intents)
        {
            app.PageSays(intent.ToJsonString());
        }

        var page = Run([
            .. app.Sent.Take(loaded).Select(Deliver), Click(OpenHotkeys), Click("clear-off-hotkey"), Click("mode-sounds-switch"),
            .. app.Sent.Skip(loaded).Select(Deliver),
        ]);

        Assert.Equal("Not assigned", page.TextOf("off-hotkey-words"));
        Assert.True(page.IsHidden("clear-off-hotkey"));
        Assert.Matches("id=\"mode-sounds-switch\"[^>]*aria-checked=\"false\"", page.Dom);
        Assert.False(page.IsDisabled("mode-sounds-switch"));
    }

    [Fact]
    public void Incoming_hotkey_is_listed_assigned_refused_on_conflict_cleared_and_five_mode_sounds_are_named()
    {
        using var app = new AppRig();
        app.PageLoaded();

        Assert.Equal("incoming", TranslationPortal.Window.HotkeyMessages.Label(HotkeyAction.Incoming));
        Assert.Equal("Incoming", TranslationPortal.Window.HotkeyMessages.Capitalized(HotkeyAction.Incoming));
        Assert.Contains(Latest(app)["rows"]!.AsArray(), row => (string?)row!["hotkey"] == "incoming" && (bool)row["clearable"]!);

        var initial = Run([.. app.Sent.Select(Deliver), Click(OpenHotkeys)]);
        Assert.Equal("Not assigned", initial.TextOf("incoming-hotkey-words"));
        Assert.True(initial.IsHidden("clear-incoming-hotkey"));
        Assert.False(initial.IsDisabled("assign-incoming-hotkey"));
        var hint = initial.TextOf("mode-sounds-hint");
        foreach (var sound in new[] { "Translating", "Pass-through", "Off", "Incoming on and off", "Cancel" })
        {
            Assert.Contains(sound, hint, StringComparison.Ordinal);
        }

        // Duplicate with pass-through (F9) is refused and leaves Incoming unassigned (G11).
        Assert.True(Assign(app, "incoming", id: 1));
        var conflict = PressForAssignment(app, KeyboardKey.F9);
        Assert.Equal("incoming", Refusal(conflict)?.Hotkey);
        Assert.Null(Words(conflict, "incoming"));

        // Unique key assigns Incoming and reveals Clear.
        Assert.True(Assign(app, "incoming", id: 2));
        var assigned = PressForAssignment(app, KeyboardKey.F7);
        Assert.Null(Refusal(assigned));
        Assert.Equal(["Key 41 is now the incoming hotkey."], Confirmations(app));
        Assert.Equal("Key 41", Words(assigned, "incoming"));
        var shownAssigned = Run([.. app.Sent.Select(Deliver), Click(OpenHotkeys)]);
        Assert.Equal("Key 41", shownAssigned.TextOf("incoming-hotkey-words"));
        Assert.False(shownAssigned.IsHidden("clear-incoming-hotkey"));

        // Clearing returns Incoming to unassigned.
        var clearing = Run([.. app.Sent.Select(Deliver), Click(OpenHotkeys), Click("clear-incoming-hotkey")]);
        var clearIntent = Assert.Single(Intents(clearing));
        Assert.Equal("clear-hotkey", (string?)clearIntent["name"]);
        Assert.Equal("incoming", (string?)clearIntent["arguments"]!["hotkey"]);
        app.PageSays(new JsonObject
        {
            ["type"] = "intent",
            ["id"] = 3,
            ["name"] = "clear-hotkey",
            ["arguments"] = new JsonObject { ["hotkey"] = "incoming" },
        }.ToJsonString());
        Assert.Null(Words(Latest(app), "incoming"));
        var shownCleared = Run([.. app.Sent.Select(Deliver), Click(OpenHotkeys)]);
        Assert.Equal("Not assigned", shownCleared.TextOf("incoming-hotkey-words"));
        Assert.True(shownCleared.IsHidden("clear-incoming-hotkey"));
    }
}
