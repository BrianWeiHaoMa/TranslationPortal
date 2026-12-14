using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Support;

/// <summary>The Hotkeys &amp; sounds view's intents and state message as the page sends and reads them, through the composed app.</summary>
internal static class HotkeysPage
{
    private static readonly TimeSpan WaitLimit = EventWait.Limit;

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

    /// <summary>The mouse button's change to down and to up at the edge, with no wait for the mode it may switch.</summary>
    public static void Press(AppRig app, MouseButton button)
    {
        app.Settle();
        app.Clock.Advance(TimeSpan.FromMilliseconds(10));
        app.Keyboard.ButtonDown(button);
        app.Clock.Advance(TimeSpan.FromMilliseconds(10));
        app.Keyboard.ButtonUp(button);
        app.Settle();
    }

    /// <summary>A combination pressed for the assignment waiting; returns the state once nothing waits any more.</summary>
    public static JsonObject PressForAssignment(AppRig app, KeyboardKey key)
    {
        Press(app, key);
        return WaitFor(app, state => state["waiting"] is null);
    }

    /// <summary>A mouse button pressed for the assignment waiting; returns the state once nothing waits any more.</summary>
    public static JsonObject PressForAssignment(AppRig app, MouseButton button)
    {
        Press(app, button);
        return WaitFor(app, state => state["waiting"] is null);
    }

    /// <summary>
    /// A combination another hotkey has, pressed for the assignment waiting; returns the state once it holds a refusal
    /// newer than any before, with the assignment still waiting.
    /// </summary>
    public static JsonObject PressForRefusal(AppRig app, KeyboardKey key) => RefusedAfter(app, () => Press(app, key));

    /// <summary>A mouse button another hotkey has, pressed for the assignment waiting, as <see cref="PressForRefusal(AppRig, KeyboardKey)"/>.</summary>
    public static JsonObject PressForRefusal(AppRig app, MouseButton button) => RefusedAfter(app, () => Press(app, button));

    private static JsonObject RefusedAfter(AppRig app, Action press)
    {
        var before = (long?)Latest(app)["refusal"]?["occurrence"];
        press();
        return WaitFor(app, state => state["waiting"] is not null && (long?)state["refusal"]?["occurrence"] is { } occurrence && occurrence != before);
    }

    /// <summary>
    /// A combination another hotkey has, pressed for the assignment waiting, which goes on waiting until it is stopped;
    /// returns the state at rest, holding the refusal.
    /// </summary>
    public static JsonObject RefuseThenStop(AppRig app, KeyboardKey key)
    {
        PressForRefusal(app, key);
        Assert.True((bool)Ask(app, "stop-assigning-hotkey", StopId)["accepted"]!);
        return WaitFor(app, state => state["waiting"] is null);
    }

    // An intent number the page and the checks' own intents never use.
    private const long StopId = 990;

    /// <summary>
    /// The long hotkey fixture: five different combinations, each <c>Ctrl + Alt + Shift + Win +</c> a key the layout names
    /// with at least twenty characters, assigned before the page loads so the host sends their words. With
    /// <paramref name="optionalUnassigned"/>, only push-to-talk and pass-through keep theirs.
    /// </summary>
    public static void AssignLongHotkeys(AppRig app, bool optionalUnassigned = false)
    {
        app.Keyboard.KeyNames[(0x1D, false, 0)] = "Ctrl";
        app.Keyboard.KeyNames[(0x2A, false, 0)] = "Shift";
        foreach (var (action, scanCode, name) in LongHotkeys)
        {
            app.Keyboard.KeyNames[(scanCode, false, 0)] = name;
            if (!optionalUnassigned || action is HotkeyAction.PushToTalk or HotkeyAction.PassThrough)
            {
                Assert.True(app.Settings.AssignHotkey(action, Hotkey.FromScanCode(scanCode, false, Hotkey.AllModifiers)).IsSaved);
            }
        }
    }

    /// <summary>The words each hotkey of the long fixture is shown in, by the row's name.</summary>
    public static IReadOnlyDictionary<string, string> LongHotkeyWords { get; } = LongHotkeys.ToDictionary(
        hotkey => HotkeyMessages.Name(hotkey.Action), hotkey => "Ctrl + Alt + Shift + Win + " + hotkey.Name);

    private static (HotkeyAction Action, int ScanCode, string Name)[] LongHotkeys =>
    [
        (HotkeyAction.PushToTalk, 0x3B, "Media Play and Pause Key"),
        (HotkeyAction.PassThrough, 0x3C, "Previous Media Track Key"),
        (HotkeyAction.Cancel, 0x3D, "Launch Second Application"),
        (HotkeyAction.Incoming, 0x3E, "Browser Favourites Button"),
        (HotkeyAction.Off, 0x3F, "Microphone Mute Toggle Key"),
        (HotkeyAction.ClearConversation, 0x40, "Launch First Application"),
        (HotkeyAction.Replay, 0x52, "Browser Refresh Button"),
    ];

    public static bool IsHotkeys(string text) => (string?)JsonNode.Parse(text)!["type"] == HotkeyMessages.HotkeysType;

    public static List<JsonObject> Messages(AppRig app) =>
        [.. app.Sent.Where(IsHotkeys).Select(text => JsonNode.Parse(text)!.AsObject())];

    public static JsonObject Latest(AppRig app)
    {
        app.Settle();
        return Messages(app)[^1];
    }

    /// <summary>The latest state message with <paramref name="hotkey"/>'s row worded <paramref name="words"/>, as a reassignment sends it.</summary>
    public static string WithWords(AppRig app, string hotkey, string? words)
    {
        var message = Latest(app);
        message["rows"]!.AsArray().Single(row => (string?)row?["hotkey"] == hotkey)!["words"] = words;
        return message.ToJsonString();
    }

    public static JsonObject WaitFor(AppRig app, Func<JsonObject, bool> matches)
    {
        JsonObject? found = null;
        Assert.True(SpinWait.SpinUntil(() => matches(found = Latest(app)), WaitLimit), $"Last sent: {found?.ToJsonString()}");
        return found!;
    }

    /// <summary>Every accepted assignment's words the app has sent the page, in order: each is sent once.</summary>
    public static List<string> Confirmations(AppRig app)
    {
        app.Settle();
        return [.. Messages(app).Select(state => (string?)state["confirmation"]).OfType<string>()];
    }

    /// <summary>The refused assignment the state holds, as the hotkey it concerns and its words, or null.</summary>
    public static (string Hotkey, string Text)? Refusal(JsonObject state) =>
        state["refusal"] is JsonObject refusal ? ((string)refusal["hotkey"]!, (string)refusal["text"]!) : null;

    /// <summary>The words the latest state gives <paramref name="hotkey"/>, or null while it is unassigned.</summary>
    public static string? Words(JsonObject state, string hotkey) =>
        (string?)state["rows"]!.AsArray().Single(row => (string?)row!["hotkey"] == hotkey)!["words"];
}
