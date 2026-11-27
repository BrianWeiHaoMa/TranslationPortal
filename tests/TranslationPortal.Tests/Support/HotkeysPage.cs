using System.Text.Json.Nodes;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Support;

/// <summary>The Hotkeys &amp; sounds view's intents and state message as the page sends and reads them, through the composed app.</summary>
internal static class HotkeysPage
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    /// <summary>The page sends intent <paramref name="name"/> as number <paramref name="id"/>; returns its answer.</summary>
    public static JsonObject Ask(AppRig app, string name, long id, JsonObject? arguments = null)
    {
        app.PageSays(new JsonObject
        {
            ["type"] = WindowMessages.IntentType,
            ["id"] = id,
            ["name"] = name,
            ["arguments"] = arguments ?? [],
        }.ToJsonString());
        app.Settle();
        return app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);
    }

    public static bool Assign(AppRig app, string hotkey, long id) =>
        (bool)Ask(app, "assign-hotkey", id, new JsonObject { ["hotkey"] = hotkey })["accepted"]!;

    public static bool Clear(AppRig app, string hotkey, long id) =>
        (bool)Ask(app, "clear-hotkey", id, new JsonObject { ["hotkey"] = hotkey })["accepted"]!;

    public static bool Silence(AppRig app, bool silenced, long id) =>
        (bool)Ask(app, "set-mode-sounds-silenced", id, new JsonObject { ["value"] = silenced ? "true" : "false" })["accepted"]!;

    /// <summary>The key's make and break at the keyboard edge, with no wait for the mode it may switch.</summary>
    public static void Press(AppRig app, KeyboardKey key)
    {
        app.Settle();
        app.Clock.Advance(TimeSpan.FromMilliseconds(10));
        app.Keyboard.Down(key);
        app.Clock.Advance(TimeSpan.FromMilliseconds(10));
        app.Keyboard.Up(key);
        app.Settle();
    }

    /// <summary>A combination pressed for the assignment waiting; returns the state once nothing waits any more.</summary>
    public static JsonObject PressForAssignment(AppRig app, KeyboardKey key)
    {
        Press(app, key);
        return WaitFor(app, state => state["waiting"] is null);
    }

    public static bool IsHotkeys(string text) => (string?)JsonNode.Parse(text)!["type"] == HotkeyMessages.HotkeysType;

    public static List<JsonObject> Messages(AppRig app) =>
        [.. app.Sent.Where(IsHotkeys).Select(text => JsonNode.Parse(text)!.AsObject())];

    public static JsonObject Latest(AppRig app)
    {
        app.Settle();
        return Messages(app)[^1];
    }

    public static JsonObject WaitFor(AppRig app, Func<JsonObject, bool> matches)
    {
        JsonObject? found = null;
        Assert.True(SpinWait.SpinUntil(() => matches(found = Latest(app)), WaitLimit), $"Last sent: {found?.ToJsonString()}");
        return found!;
    }

    /// <summary>The words the latest state gives <paramref name="hotkey"/>, or null while it is unassigned.</summary>
    public static string? Words(JsonObject state, string hotkey) =>
        (string?)state["rows"]!.AsArray().Single(row => (string?)row!["hotkey"] == hotkey)!["words"];
}
