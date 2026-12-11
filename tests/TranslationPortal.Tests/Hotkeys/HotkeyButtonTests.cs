using System.Threading.Channels;
using TranslationPortal.Hotkeys.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HotkeyReport;
using static TranslationPortal.Tests.Support.RawMouseReports;

namespace TranslationPortal.Tests.Hotkeys;

/// <summary>
/// A mouse's middle and side buttons as hotkeys, alone or with modifiers: one press when the combination becomes held,
/// whichever of its button and modifiers went down last, one release when any is let go; asked for a combination, the
/// button completes it with the modifiers down; the left and right buttons are never one (G11, Composition Hotkeys).
/// </summary>
public sealed class HotkeyButtonTests : IDisposable
{
    private readonly HotkeysRig rig = new();

    public void Dispose() => rig.Dispose();

    [Fact]
    public void A_side_button_alone_is_pressed_when_it_goes_down_and_released_when_it_goes_up()
    {
        rig.Assign(HotkeyAction.PushToTalk, HotkeysRig.Button(MouseButton.X1));

        var down = rig.Down(MouseButton.X1);
        var up = rig.Up(MouseButton.X1);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, up)], rig.Reports);
    }

    [Fact]
    public void With_ctrl_down_the_button_presses_its_ctrl_hotkey_and_not_the_bare_button_s()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Button(MouseButton.X1));
        rig.Assign(HotkeyAction.Cancel, HotkeysRig.Button(MouseButton.X1, HotkeyModifiers.Ctrl));

        rig.Down(KeyboardKey.LeftCtrl);
        var down = rig.Down(MouseButton.X1);
        var up = rig.Up(MouseButton.X1);
        rig.Up(KeyboardKey.LeftCtrl);

        Assert.Equal([Press(HotkeyAction.Cancel, down), Release(HotkeyAction.Cancel, up)], rig.Reports);
    }

    [Fact]
    public void The_button_down_first_and_ctrl_second_presses_it_and_ctrl_let_go_first_releases_it()
    {
        rig.Assign(HotkeyAction.Cancel, HotkeysRig.Button(MouseButton.X2, HotkeyModifiers.Ctrl));

        rig.Down(MouseButton.X2);
        var ctrlDown = rig.Down(KeyboardKey.LeftCtrl);
        var ctrlUp = rig.Up(KeyboardKey.LeftCtrl);
        rig.Up(MouseButton.X2);

        Assert.Equal([Press(HotkeyAction.Cancel, ctrlDown), Release(HotkeyAction.Cancel, ctrlUp)], rig.Reports);
    }

    [Fact]
    public void A_button_is_no_key_a_keyboard_reports_by_the_virtual_key_windows_gives_that_button()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Button(MouseButton.X1));

        // VK_XBUTTON1, from a keyboard that gives no scan code.
        rig.Edge.Tap(KeyboardKey.WithoutScanCode(0x05));
        rig.Edge.Tap(KeyboardKey.WithoutScanCode(0x04));

        Assert.Empty(rig.Reports);
        Assert.NotEqual(HotkeysRig.Button(MouseButton.X1), Hotkey.FromVirtualKey(0x05, HotkeyModifiers.None));
        Assert.NotEqual(HotkeysRig.Button(MouseButton.Middle), Hotkey.FromVirtualKey(0x04, HotkeyModifiers.None));
    }

    [Fact]
    public void The_left_and_right_buttons_press_nothing_whatever_is_assigned()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Button(MouseButton.Middle));

        rig.Edge.Mouse(LeftDown);
        rig.Edge.Mouse(RightDown);
        rig.Edge.Mouse(LeftUp | RightUp);

        Assert.Empty(rig.Reports);
        Assert.Equal(0, rig.Edge.HandedOver);
        Assert.Throws<ArgumentOutOfRangeException>(() => Hotkey.FromButton(MouseButton.None, HotkeyModifiers.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => Hotkey.FromButton((MouseButton)4, HotkeyModifiers.None));
    }

    [Fact]
    public void Asked_for_a_combination_ctrl_and_shift_then_mouse_4_is_the_button_with_both()
    {
        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);

        rig.Down(KeyboardKey.LeftCtrl);
        rig.Down(KeyboardKey.LeftShift);
        Assert.False(asked.TryPeek(out _));
        rig.Down(MouseButton.X1);
        rig.Up(KeyboardKey.LeftShift);
        rig.Up(KeyboardKey.LeftCtrl);
        rig.Up(MouseButton.X1);

        Assert.Equal(HotkeysRig.Button(MouseButton.X1, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift), Reported(asked));
        Assert.False(asked.TryPeek(out _));
        Assert.Equal("Strg + Umschalt + Mouse 4", rig.Hotkeys.Say(HotkeysRig.Button(MouseButton.X1, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift)));
    }

    [Fact]
    public void Asked_for_a_combination_a_left_or_right_click_is_none_and_the_middle_button_is()
    {
        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);

        rig.Edge.Mouse(LeftDown);
        rig.Edge.Mouse(LeftUp);
        rig.Edge.Mouse(RightDown);
        rig.Edge.Mouse(RightUp);
        Assert.False(asked.TryPeek(out _));
        rig.Down(MouseButton.Middle);
        rig.Up(MouseButton.Middle);

        Assert.Equal(HotkeysRig.Button(MouseButton.Middle), Reported(asked));
        Assert.Empty(rig.Reports);
    }

    [Fact]
    public void A_button_held_when_it_is_assigned_starts_nothing_until_pressed_again()
    {
        rig.Down(MouseButton.X2);
        rig.Assign(HotkeyAction.Off, HotkeysRig.Button(MouseButton.X2));
        rig.Up(MouseButton.X2);
        Assert.Empty(rig.Reports);

        var down = rig.Down(MouseButton.X2);
        var up = rig.Up(MouseButton.X2);

        Assert.Equal([Press(HotkeyAction.Off, down), Release(HotkeyAction.Off, up)], rig.Reports);
    }

    [Fact]
    public void Each_button_is_said_by_its_own_words_after_any_modifiers()
    {
        Assert.Equal("Middle button", rig.Hotkeys.Say(HotkeysRig.Button(MouseButton.Middle)));
        Assert.Equal("Mouse 4", rig.Hotkeys.Say(HotkeysRig.Button(MouseButton.X1)));
        Assert.Equal("Mouse 5", rig.Hotkeys.Say(HotkeysRig.Button(MouseButton.X2)));
        Assert.Equal("Strg + Alt + Umschalt + Win + Mouse 5", rig.Hotkeys.Say(HotkeysRig.Button(MouseButton.X2, Hotkey.AllModifiers)));
    }

    private static Hotkey Reported(ChannelReader<Hotkey> asked)
    {
        Assert.True(asked.TryRead(out var combination), "No combination was reported.");
        return combination;
    }
}
