using System.Text.Json.Nodes;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// A mouse's middle and side buttons assigned through the composed app on the stand-in edge, where Raw Input's reports
/// enter: said in their words with the line their row carries, refused when another hotkey has them, kept over a new
/// start and an export and import, and beginning and ending a push-to-talk capture (G8, G11, G23, G31, Composition
/// Hotkeys).
/// </summary>
public sealed class HotkeyAssignmentButtonTests
{
    [Fact]
    public void A_side_button_assigned_to_push_to_talk_begins_and_ends_a_capture_and_is_kept_over_a_new_start()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.MakeEverythingPresent();
            app.PageLoaded();
            Assert.True(Assign(app, "push-to-talk", id: 1));

            var state = PressForAssignment(app, MouseButton.X1);

            Assert.Equal("Mouse 4", Words(state, "push-to-talk"));
            Assert.Equal(HotkeyMessages.ButtonNote, Note(state, "push-to-talk"));
            Assert.Equal(["Mouse 4 is now the push-to-talk hotkey."], Confirmations(app));
            app.Tap(KeyboardKey.F9);
            Assert.Equal("translating", app.Mode);
            HoldFor(app, MouseButton.X1);
            // F8 is no hotkey any more.
            HoldFor(app, KeyboardKey.F8, expectCapture: false);
        }

        using var again = new AppRig(storage: storage);
        again.MakeEverythingPresent();
        again.PageLoaded();
        Assert.Equal("Mouse 4", Words(Latest(again), "push-to-talk"));
        again.Tap(KeyboardKey.F9);
        HoldFor(again, MouseButton.X1);
    }

    [Fact]
    public void Ctrl_and_shift_then_mouse_4_bind_all_three_and_a_button_another_hotkey_has_is_refused_with_the_row_waiting()
    {
        using var app = new AppRig();
        app.PageLoaded();
        Assert.True(Assign(app, "cancel", id: 1));
        app.Keyboard.Down(KeyboardKey.LeftCtrl);
        app.Keyboard.Down(KeyboardKey.LeftShift);
        app.Keyboard.ButtonDown(MouseButton.X1);
        app.Keyboard.ButtonUp(MouseButton.X1);
        app.Keyboard.Up(KeyboardKey.LeftShift);
        app.Keyboard.Up(KeyboardKey.LeftCtrl);
        var bound = WaitFor(app, state => state["waiting"] is null);
        Assert.Equal("Strg + Umschalt + Mouse 4", Words(bound, "cancel"));
        Assert.Equal(HotkeyMessages.ButtonNote, Note(bound, "cancel"));
        Assert.Equal(HotkeysRig.Button(MouseButton.X1, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift), app.Settings.Current.HotkeyFor(HotkeyAction.Cancel));

        Assert.True(Assign(app, "off", id: 2));
        Assert.True(PressForAssignment(app, MouseButton.Middle)["waiting"] is null);
        Assert.True(Assign(app, "incoming", id: 3));
        var refused = PressForRefusal(app, MouseButton.Middle);

        Assert.Equal("incoming", (string?)refused["waiting"]);
        Assert.Equal(("incoming", "Middle button is already the off hotkey. Incoming stays unassigned."), Refusal(refused));
        var then = PressForAssignment(app, KeyboardKey.F7);
        Assert.Null(Note(then, "incoming"));
        Assert.Equal("Middle button", Words(then, "off"));
    }

    [Fact]
    public void A_left_or_right_click_while_a_row_waits_binds_nothing_and_stop_ends_the_wait()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var before = app.Settings.Current;
        Assert.True(Assign(app, "push-to-talk", id: 1));

        // The click on Stop, and a right click, as Raw Input reports them.
        app.Keyboard.Mouse(RawMouseReports.LeftDown);
        app.Keyboard.Mouse(RawMouseReports.LeftUp);
        app.Keyboard.Mouse(RawMouseReports.RightDown | RawMouseReports.RightUp);
        app.Settle();
        Assert.Equal("push-to-talk", (string?)Latest(app)["waiting"]);
        Assert.True((bool)Ask(app, "stop-assigning-hotkey", 2)["accepted"]!);
        var state = WaitFor(app, state => state["waiting"] is null);

        Assert.Equal("F8", Words(state, "push-to-talk"));
        Assert.Same(before, app.Settings.Current);
        Assert.Empty(Confirmations(app));
    }

    [Fact]
    public void A_side_button_exported_and_imported_on_another_pc_is_shown_in_the_import_and_begins_a_capture_there()
    {
        using var elsewhere = new ScratchFolder();
        var file = elsewhere.File("mouse.tpsettings");
        using (var source = new AppRig())
        {
            source.MakeEverythingPresent();
            source.PageLoaded();
            Assert.True(Assign(source, "push-to-talk", id: 1));
            PressForAssignment(source, MouseButton.X2);
            source.FileNaming.NamedPath = file;
            Assert.True((bool)source.PageAsks(2, SettingsFileIntents.ExportName)["accepted"]!);
            source.Settle();
        }

        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.FileNaming.NamedFileToRead = file;
        Assert.True((bool)app.PageAsks(1, "import-settings")["accepted"]!);
        app.Settle();
        var pending = app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == SettingsImportMessages.ImportType)["pending"]!;
        // Each rig makes its own profile, so the profiles differ too; the hotkeys differ in this one row.
        var row = Assert.Single(pending["differences"]!.AsArray(), row => (string?)row!["group"] == "Hotkeys");
        Assert.Equal(("Push-to-talk hotkey", "F8", "Mouse 5"), ((string?)row!["label"], (string?)row["before"], (string?)row["after"]));
        Assert.True((bool)app.PageAsks(2, "confirm-import")["accepted"]!);
        app.Settle();

        Assert.Equal("Mouse 5", Words(WaitFor(app, state => Words(state, "push-to-talk") == "Mouse 5"), "push-to-talk"));
        app.Tap(KeyboardKey.F9);
        Assert.Equal("translating", app.Mode);
        HoldFor(app, MouseButton.X2);
    }

    private static void HoldFor(AppRig app, MouseButton button)
    {
        app.Keyboard.ButtonDown(button);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(300));
        Assert.True((bool)app.View["microphoneMeter"]!["capturing"]!, "The button's going down began no capture.");
        app.Keyboard.ButtonUp(button);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(50));
        Assert.False((bool)app.View["microphoneMeter"]!["capturing"]!, "The button's going up ended no capture.");
    }

    private static void HoldFor(AppRig app, KeyboardKey key, bool expectCapture)
    {
        app.Keyboard.Down(key);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(expectCapture, (bool)app.View["microphoneMeter"]!["capturing"]!);
        app.Keyboard.Up(key);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(50));
    }

    private static string? Note(JsonObject state, string hotkey) =>
        (string?)state["rows"]!.AsArray().Single(row => (string?)row!["hotkey"] == hotkey)!["note"];
}
