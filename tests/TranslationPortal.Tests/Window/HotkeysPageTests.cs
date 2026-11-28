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

        var page = Run([.. app.Sent.Select(Deliver), Click(OpenHotkeys)]);

        Assert.True(page.IsShown("hotkeys-view"));
        Assert.Equal("F8", page.TextOf("push-to-talk-hotkey-words"));
        Assert.Equal("Key 43", page.TextOf("pass-through-hotkey-words"));
        Assert.Equal("Not assigned", page.TextOf("off-hotkey-words"));
        // The stand-in layout's names for Ctrl and Shift, which no page could have typed in.
        Assert.Equal("Strg + Umschalt + Num Enter", page.TextOf("cancel-hotkey-words"));
        Assert.True(page.IsHidden("clear-off-hotkey"));
        Assert.False(page.IsHidden("clear-cancel-hotkey"));
        Assert.False(page.Has("clear-push-to-talk-hotkey"));
        Assert.Equal("true", page.FieldValues["mode-sounds-silenced"]);
        Assert.False(page.IsDisabled("assign-off-hotkey"));
        Assert.True(page.IsHidden("hotkey-waiting"));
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
            PressKey("assign-off-hotkey", " "), PressKey("assign-off-hotkey", "Enter"), PressKey("stop-assigning-hotkey", "Escape"),
            Click("assign-cancel-hotkey"), Click(OpenHotkeys), Click("nav-general"),
        ]);

        Assert.DoesNotContain(page.Posted, text => text.Contains("stand-in-key-passed", StringComparison.Ordinal));
        var shownWhileWaiting = page.ShownWhenPosted[page.Posted.ToList().FindLastIndex(text => text.Contains("stop-assigning-hotkey", StringComparison.Ordinal))];
        Assert.Contains("Press the key or combination for Off.", shownWhileWaiting, StringComparison.Ordinal);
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

        Assert.Equal("Key 43 is already the pass-through hotkey. Off stays unassigned.", page.TextOf("hotkey-feedback"));
        Assert.False(page.IsHidden("hotkey-feedback"));
        Assert.Equal("Not assigned", page.TextOf("off-hotkey-words"));
        Assert.Equal("Key 43", page.TextOf("pass-through-hotkey-words"));
        Assert.True(page.IsHidden("hotkey-waiting"));
    }

    [Fact]
    public void Clearing_and_silencing_through_the_page_send_their_intents_and_show_the_saved_result()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        app.PageLoaded();
        var loaded = app.Sent.Count;

        var asking = Run([.. app.Sent.Select(Deliver), Click(OpenHotkeys), Click("clear-off-hotkey"), Click("mode-sounds-silenced")]);
        var intents = Intents(asking);
        Assert.Equal(["clear-hotkey", "set-mode-sounds-silenced"], intents.Select(intent => (string?)intent["name"]));
        Assert.Equal("true", (string?)intents[1]["arguments"]!["value"]);
        foreach (var intent in intents)
        {
            app.PageSays(intent.ToJsonString());
        }

        var page = Run([
            .. app.Sent.Take(loaded).Select(Deliver), Click(OpenHotkeys), Click("clear-off-hotkey"), Click("mode-sounds-silenced"),
            .. app.Sent.Skip(loaded).Select(Deliver),
        ]);

        Assert.Equal("Not assigned", page.TextOf("off-hotkey-words"));
        Assert.True(page.IsHidden("clear-off-hotkey"));
        Assert.Equal("true", page.FieldValues["mode-sounds-silenced"]);
        Assert.False(page.IsDisabled("mode-sounds-silenced"));
    }

    [Fact]
    public void Incoming_hotkey_intents_remain_refused_while_its_label_is_known_for_comparison()
    {
        using var app = new AppRig();
        app.PageLoaded();

        Assert.Equal("incoming", TranslationPortal.Window.HotkeyMessages.Label(HotkeyAction.Incoming));
        Assert.Equal("Incoming", TranslationPortal.Window.HotkeyMessages.Capitalized(HotkeyAction.Incoming));
        Assert.DoesNotContain(Latest(app)["rows"]!.AsArray(), row => (string?)row!["hotkey"] == "incoming");

        var assign = Ask(app, "assign-hotkey", 1, new() { ["hotkey"] = "incoming" });
        var clear = Ask(app, "clear-hotkey", 2, new() { ["hotkey"] = "incoming" });
        Assert.False((bool)assign["accepted"]!);
        Assert.False((bool)clear["accepted"]!);
        Assert.Null(Latest(app)["waiting"]);
    }
}
