using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// While a hotkey waits for its combination, through the composed app on the stand-in keyboard: Escape alone backs out
/// and binds nothing, a combination another hotkey has is refused while the wait goes on with no hotkey acting, and a
/// key that types in other programs is bound with the line its row carries (G11, G23, Composition Hotkeys, State).
/// </summary>
public sealed class HotkeyAssignmentEscapeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Escape_ends_the_wait_saving_nothing_and_every_hotkey_acts_again_while_escape_begins_nothing(bool refusalStanding)
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
        var saved = File.ReadAllBytes(storage.File("settings.json"));

        Assert.True(Assign(app, "push-to-talk", id: 1));
        if (refusalStanding)
        {
            PressForRefusal(app, KeyboardKey.F9);
        }

        var state = PressForAssignment(app, KeyboardKey.Escape);

        Assert.Equal("F8", Words(state, "push-to-talk"));
        Assert.Empty(Confirmations(app));
        Assert.Equal(saved, File.ReadAllBytes(storage.File("settings.json")));
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F8), app.Settings.Current.Hotkeys[HotkeyAction.PushToTalk]);
        Assert.DoesNotContain(app.Settings.Current.Hotkeys.Values, hotkey => hotkey == HotkeysRig.Key(KeyboardKey.Escape));
        Assert.Equal("translating", app.Mode);

        // Escape now is no hotkey: held, it begins no hold.
        HoldFor(app, KeyboardKey.Escape, capturing => Assert.False(capturing));
        Assert.Equal("translating", app.Mode);
        // F8 still begins one.
        HoldFor(app, KeyboardKey.F8, capturing => Assert.True(capturing));
    }

    [Fact]
    public void Escape_with_a_modifier_is_bound_as_any_combination_and_said_in_words()
    {
        using var app = new AppRig();
        app.Keyboard.KeyNames[(0x01, false, 0)] = "Esc";
        app.PageLoaded();

        Assert.True(Assign(app, "cancel", id: 1));
        app.Keyboard.Down(KeyboardKey.LeftCtrl);
        app.Keyboard.Down(KeyboardKey.Escape);
        var state = WaitFor(app, latest => latest["waiting"] is null);
        app.Keyboard.Up(KeyboardKey.Escape);
        app.Keyboard.Up(KeyboardKey.LeftCtrl);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.Escape, HotkeyModifiers.Ctrl), app.Settings.Current.Hotkeys[HotkeyAction.Cancel]);
        Assert.Equal("Strg + Esc", Words(state, "cancel"));
        Assert.Equal(["Strg + Esc is now the cancel hotkey."], Confirmations(app));
    }

    [Fact]
    public void A_refused_combination_held_through_its_repeats_then_another_at_once_is_refused_once_switches_nothing_and_the_other_binds()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.Equal("off", app.Mode);
        Assert.True(Assign(app, "push-to-talk", id: 1));

        // No time passes and nothing settles between the strokes: the second key falls where a gap would be.
        app.Keyboard.Down(KeyboardKey.F9);
        app.Keyboard.Down(KeyboardKey.F9);
        app.Keyboard.Down(KeyboardKey.F9);
        app.Keyboard.Down(KeyboardKey.F9);
        app.Keyboard.Up(KeyboardKey.F9);
        app.Keyboard.Down(KeyboardKey.F7);
        var state = WaitFor(app, latest => latest["waiting"] is null);
        app.Keyboard.Up(KeyboardKey.F7);
        app.Settle();

        Assert.Equal(HotkeysRig.Key(KeyboardKey.F7), app.Settings.Current.Hotkeys[HotkeyAction.PushToTalk]);
        Assert.Equal("Key 41", Words(state, "push-to-talk"));
        Assert.Null(Refusal(state));
        Assert.Single(RefusalsShown(app));
        Assert.All(app.ViewsSent, view => Assert.Equal("off", (string?)view["outgoing"]!["mode"]));
        Assert.Equal(["Key 41 is now the push-to-talk hotkey."], Confirmations(app));
    }

    [Fact]
    public void With_a_combination_refused_and_the_row_waiting_that_combination_pressed_again_switches_nothing()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True(Assign(app, "push-to-talk", id: 1));

        var first = PressForRefusal(app, KeyboardKey.F9);
        Assert.Equal(("push-to-talk", "Key 43 is already the Translate on/off hotkey. Push-to-talk still uses F8."), Refusal(first));
        Assert.Equal("push-to-talk", (string?)first["waiting"]);
        var again = PressForRefusal(app, KeyboardKey.F9);

        Assert.Equal("push-to-talk", (string?)again["waiting"]);
        Assert.Equal("off", app.Mode);
        Assert.All(app.ViewsSent, view => Assert.Equal("off", (string?)view["outgoing"]!["mode"]));
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F8), app.Settings.Current.Hotkeys[HotkeyAction.PushToTalk]);
    }

    [Fact]
    public void A_save_failing_for_another_reason_ends_the_wait_with_its_refusal()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True(Assign(app, "push-to-talk", id: 1));
        JsonObject state;
        using (app.DenyCreatingSettingsFiles())
        {
            state = PressForAssignment(app, KeyboardKey.F7);
        }

        Assert.Equal("push-to-talk", Refusal(state)?.Hotkey);
        Assert.StartsWith("The push-to-talk hotkey was not changed. ", Refusal(state)?.Text, StringComparison.Ordinal);
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F8), app.Settings.Current.Hotkeys[HotkeyAction.PushToTalk]);
        // The wait is over: the pass-through hotkey acts.
        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
    }

    public static TheoryData<string, KeyboardKey, HotkeyModifiers, bool> Keys => new()
    {
        { "A", KeyboardKey.A, HotkeyModifiers.None, true },
        { "5", KeyboardKey.Five, HotkeyModifiers.None, true },
        { "Space", KeyboardKey.Space, HotkeyModifiers.None, true },
        { "Enter", KeyboardKey.Enter, HotkeyModifiers.None, true },
        { "keypad Enter", KeyboardKey.KeypadEnter, HotkeyModifiers.None, true },
        { "Shift + A", KeyboardKey.A, HotkeyModifiers.Shift, true },
        { "Ctrl + A", KeyboardKey.A, HotkeyModifiers.Ctrl, false },
        { "F7", KeyboardKey.F7, HotkeyModifiers.None, false },
        { "Escape with Ctrl", KeyboardKey.Escape, HotkeyModifiers.Ctrl, false },
    };

    [Theory]
    [MemberData(nameof(Keys))]
    public void The_host_says_which_rows_carry_the_line_that_their_key_still_types_in_other_programs(string named, KeyboardKey key, HotkeyModifiers modifiers, bool types)
    {
        using var app = new AppRig();
        // A layout that names the key otherwise must not change the line: it comes from the key's place.
        app.Keyboard.KeyNames[(key.ScanCode, key.Extended, 0)] = "F" + named.Length;
        app.PageLoaded();

        Assert.True(Assign(app, "cancel", id: 1));
        var modifierKeys = new List<KeyboardKey>();
        if (modifiers.HasFlag(HotkeyModifiers.Ctrl))
        {
            modifierKeys.Add(KeyboardKey.LeftCtrl);
        }

        if (modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            modifierKeys.Add(KeyboardKey.LeftShift);
        }

        modifierKeys.ForEach(app.Keyboard.Down);
        app.Keyboard.Down(key);
        var state = WaitFor(app, latest => latest["waiting"] is null);
        app.Keyboard.Up(key);
        modifierKeys.ForEach(app.Keyboard.Up);

        Assert.Equal(HotkeysRig.Key(key, modifiers), app.Settings.Current.Hotkeys[HotkeyAction.Cancel]);
        Assert.Equal(types ? HotkeyMessages.TypingNote : null, Note(state, "cancel"));
        // F8, push-to-talk's, types nothing.
        Assert.Null(Note(state, "push-to-talk"));
    }

    /// <summary>Holds <paramref name="key"/> at the keyboard edge, judging whether a capture shows while it is down.</summary>
    private static void HoldFor(AppRig app, KeyboardKey key, Action<bool> whileDown)
    {
        app.Keyboard.Down(key);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(300));
        whileDown((bool)app.View["microphoneMeter"]!["capturing"]!);
        app.Keyboard.Up(key);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(50));
    }

    private static HashSet<long> RefusalsShown(AppRig app) =>
        [.. Messages(app).Select(state => (long?)state["refusal"]?["occurrence"]).OfType<long>()];

    private static string? Note(JsonObject state, string hotkey) =>
        (string?)state["rows"]!.AsArray().Single(row => (string?)row!["hotkey"] == hotkey)!["note"];
}
