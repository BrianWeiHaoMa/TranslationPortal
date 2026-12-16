using System.Text.Json.Nodes;
using System.Windows.Forms;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HotkeysPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Operated page checks (real pointer and key input) for ending a waiting hotkey assignment when a profile dialog or a
/// close question opens over the view: typing W in the profile editor types into the field without assigning W, and Off
/// immediately silences Pass-through (G6, G11, G16).
/// </summary>
public sealed class HotkeyWaitPageTests
{
    [Fact]
    public void Opening_the_profile_editor_over_a_waiting_hotkey_row_stops_waiting_lets_W_type_and_lets_Off_silence_pass_through()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("pass-through", 900)["accepted"]!);
        Assert.Equal("pass-through", app.Mode);

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var relayed = 0;
            page.ClickId("nav-hotkeys");
            page.ClickId("assign-pass-through-hotkey");
            relayed = page.Relay(app, relayed);
            Assert.Equal("pass-through", (string?)Latest(app)["waiting"]);
            Assert.True(page.Evaluate<bool>("document.getElementById('pass-through-hotkey-box').classList.contains('is-recording')"));

            // Open the profile editor over Hotkeys & sounds via the header's Profile chip with real pointer clicks.
            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");

            // The page immediately requested stop-assigning-hotkey before the user types, and stops swallowing keys.
            Assert.Contains(page.Intents(), text => (string?)JsonNode.Parse(text)?["name"] == HotkeyIntents.StopName);
            Assert.False(page.Evaluate<bool>("document.getElementById('profile-editor').hidden"));
            Assert.Equal("profile-name", page.Evaluate<string>("document.activeElement?.id ?? ''"));

            // Relay the stop to the composed host so Hotkeys ends its wait, then type W with real key input.
            relayed = page.Relay(app, relayed);
            Assert.Null(Latest(app)["waiting"]);
            Assert.False(page.Evaluate<bool>("document.getElementById('pass-through-hotkey-box').classList.contains('is-recording')"));

            var beforeName = page.Evaluate<string>("document.getElementById('profile-name').value");
            page.KeyWithText("w", 0x57, "w");
            Press(app, KeyboardKey.W);
            app.Settle();

            Assert.Equal(beforeName + "w", page.Evaluate<string>("document.getElementById('profile-name').value"));
            Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), app.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);

            // Off hotkey acts immediately and silences Pass-through.
            app.Tap(KeyboardKey.F7);
            Assert.Equal("off", app.Mode);
            return true;
        });
    }

    [Fact]
    public void Opening_the_profile_editor_keeps_swallowing_until_host_confirms_stop_then_lets_W_type_without_rebinding()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var relayed = 0;
            page.ClickId("nav-hotkeys");
            page.ClickId("assign-off-hotkey");
            relayed = page.Relay(app, relayed);
            Assert.Equal("off", (string?)Latest(app)["waiting"]);

            page.ClickId("profile-chip");
            page.ClickId("profile-menu-edit");

            // While stop-assigning-hotkey is still in flight, the page does not let a key both type and bind a hotkey.
            var beforeName = page.Evaluate<string>("document.getElementById('profile-name').value");
            Assert.Contains(page.Intents(), text => (string?)JsonNode.Parse(text)?["name"] == HotkeyIntents.StopName);
            page.KeyWithText("w", 0x57, "w");
            Assert.Equal(beforeName, page.Evaluate<string>("document.getElementById('profile-name').value"));

            // Once the host confirms the stop, typing W enters #profile-name and Raw Input does not assign W.
            relayed = page.Relay(app, relayed);
            Assert.Null(Latest(app)["waiting"]);
            page.KeyWithText("w", 0x57, "w");
            Press(app, KeyboardKey.W);
            app.Settle();
            Assert.Equal(beforeName + "w", page.Evaluate<string>("document.getElementById('profile-name').value"));
            Assert.False(app.Settings.Current.Hotkeys.ContainsKey(HotkeyAction.Off));
            return true;
        });
    }

    [Fact]
    public void Opening_the_profile_delete_dialog_stops_a_waiting_hotkey_row_and_keeps_W_unassigned()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.AssignHotkey(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7)).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("pass-through", 900)["accepted"]!);

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var relayed = 0;
            page.ClickId("nav-hotkeys");
            page.ClickId("assign-pass-through-hotkey");
            relayed = page.Relay(app, relayed);
            Assert.Equal("pass-through", (string?)Latest(app)["waiting"]);

            // Navigate to Profiles and open the delete dialog with real pointer input.
            page.ClickId("nav-profiles");
            page.ClickId("profile-more-0");
            page.ClickId("delete-profile-0");
            relayed = page.Relay(app, relayed);

            Assert.False(page.Evaluate<bool>("document.getElementById('profile-delete').hidden"));
            Assert.Null(Latest(app)["waiting"]);
            Assert.Contains(page.Intents(), text => (string?)JsonNode.Parse(text)?["name"] == HotkeyIntents.StopName);

            Press(app, KeyboardKey.W);
            app.Settle();
            Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), app.Settings.Current.Hotkeys[HotkeyAction.PassThrough]);
            app.Tap(KeyboardKey.F7);
            Assert.Equal("off", app.Mode);
            return true;
        });
    }

    [Theory]
    [InlineData(false, "quit-scrim", "quit-minimize")]
    [InlineData(true, "close-to-tray-scrim", "close-to-tray-hide")]
    public void Opening_either_close_question_over_a_waiting_hotkey_row_clears_recording_and_returns_focus_to_the_visible_button_on_Escape(
        bool closeToTray, string scrimId, string initialFocusId)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.SetCloseToTray(closeToTray).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("pass-through", 900)["accepted"]!);

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var relayed = 0;
            page.ClickId("nav-hotkeys");
            page.ClickId("assign-pass-through-hotkey");
            relayed = page.Relay(app, relayed);
            Assert.Equal("stop-assigning-pass-through-hotkey", page.Evaluate<string>("document.activeElement?.id ?? ''"));

            var sentBefore = app.Sent.Count;
            if (closeToTray)
            {
                app.WindowThread.Run(() => Assert.True(app.Host.HoldCloseToTray()));
            }
            else
            {
                app.WindowThread.Run(() => Assert.True(app.Host.HoldClose(CloseReason.UserClosing)));
            }

            app.Settle();
            foreach (var message in app.Sent.Skip(sentBefore))
            {
                page.Deliver(message);
            }

            Assert.False(page.Evaluate<bool>($"document.getElementById('{scrimId}').hidden"));
            Assert.False(page.Evaluate<bool>("document.getElementById('pass-through-hotkey-box').classList.contains('is-recording')"));
            Assert.Equal(initialFocusId, page.Evaluate<string>("document.activeElement?.id ?? ''"));

            // Real Escape cancels the close question and restores focus to the visible Change button, not the hidden Stop button.
            page.Key("Escape", 0x1B);
            Assert.True(page.Evaluate<bool>($"document.getElementById('{scrimId}').hidden"));
            Assert.Equal("assign-pass-through-hotkey", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            return true;
        });
    }

    [Theory]
    [InlineData(false, "quit-scrim")]
    [InlineData(true, "close-to-tray-scrim")]
    public void Escape_restores_focus_to_the_visible_assign_button_even_when_a_completed_assignment_update_arrives_after_the_close_question(
        bool closeToTray, string scrimId)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.SetCloseToTray(closeToTray).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("pass-through", 900)["accepted"]!);

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var relayed = 0;
            page.ClickId("nav-hotkeys");
            page.ClickId("assign-cancel-hotkey");
            relayed = page.Relay(app, relayed);
            Assert.Equal("stop-assigning-cancel-hotkey", page.Evaluate<string>("document.activeElement?.id ?? ''"));

            // Assignment completes right before the close question runs on the window thread: question arrives before the queued hotkeys state.
            var mark = app.Sent.Count;
            app.WindowThread.Run(() =>
            {
                app.Clock.Advance(TimeSpan.FromMilliseconds(10));
                app.Keyboard.Down(KeyboardKey.W);
                app.Clock.Advance(TimeSpan.FromMilliseconds(10));
                app.Keyboard.Up(KeyboardKey.W);
                Assert.True(SpinWait.SpinUntil(() => app.Settings.Current.Hotkeys.ContainsKey(HotkeyAction.Cancel), EventWait.Limit));
                Assert.True(closeToTray ? app.Host.HoldCloseToTray() : app.Host.HoldClose(CloseReason.UserClosing));
            });
            app.Settle();
            foreach (var message in app.Sent.Skip(mark))
            {
                page.Deliver(message);
            }

            page.Key("Escape", 0x1B);
            Assert.True(page.Evaluate<bool>($"document.getElementById('{scrimId}').hidden"));
            Assert.Equal("assign-cancel-hotkey", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            return true;
        });
    }
}
