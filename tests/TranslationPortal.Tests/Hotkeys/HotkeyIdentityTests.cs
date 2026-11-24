using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HotkeyReport;

namespace TranslationPortal.Tests.Hotkeys;

/// <summary>
/// A hotkey's key is its scan code and extended-key flag, or its virtual-key code when the keyboard gives no scan code;
/// either side's modifier key counts as that modifier (Composition Hotkeys).
/// </summary>
public sealed class HotkeyIdentityTests : IDisposable
{
    private readonly HotkeysRig rig = new();

    public void Dispose() => rig.Dispose();

    [Fact]
    public void The_keypad_Enter_does_not_answer_for_Enter()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.Enter));

        rig.Down(KeyboardKey.KeypadEnter);
        rig.Up(KeyboardKey.KeypadEnter);
        var down = rig.Down(KeyboardKey.Enter);
        var up = rig.Up(KeyboardKey.Enter);

        Assert.Equal([Press(HotkeyAction.Off, down), Release(HotkeyAction.Off, up)], rig.Reports);
    }

    [Fact]
    public void A_key_with_another_scan_code_but_the_same_virtual_key_does_not_answer()
    {
        // F8's virtual-key code with another key's scan code: identity is the scan code.
        var impostor = new KeyboardKey(0x58, false, KeyboardKey.F8.VirtualKey);

        rig.Down(impostor);
        rig.Up(impostor);

        Assert.Empty(rig.Reports);
    }

    [Fact]
    public void A_key_without_a_scan_code_matches_a_hotkey_stored_by_virtual_key()
    {
        const int browserBack = 0xA6;
        rig.Assign(HotkeyAction.Cancel, Hotkey.FromVirtualKey(browserBack, HotkeyModifiers.None));

        var down = rig.Down(KeyboardKey.WithoutScanCode(browserBack));
        var up = rig.Up(KeyboardKey.WithoutScanCode(browserBack));
        rig.Down(KeyboardKey.WithoutScanCode(0xA7));
        rig.Up(KeyboardKey.WithoutScanCode(0xA7));

        Assert.Equal([Press(HotkeyAction.Cancel, down), Release(HotkeyAction.Cancel, up)], rig.Reports);
    }

    [Fact]
    public void A_key_without_a_scan_code_counts_as_its_modifier()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Ctrl));
        const int rightControl = 0xA3;

        rig.Down(KeyboardKey.WithoutScanCode(rightControl));
        var down = rig.Down(KeyboardKey.F7);
        var up = rig.Up(KeyboardKey.WithoutScanCode(rightControl));

        Assert.Equal([Press(HotkeyAction.Off, down), Release(HotkeyAction.Off, up)], rig.Reports);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Either_ctrl_key_counts_as_ctrl(bool right)
    {
        var ctrl = right ? KeyboardKey.RightCtrl : KeyboardKey.LeftCtrl;
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Ctrl));

        rig.Down(ctrl);
        var down = rig.Down(KeyboardKey.F7);
        var up = rig.Up(ctrl);

        Assert.Equal([Press(HotkeyAction.Off, down), Release(HotkeyAction.Off, up)], rig.Reports);
    }

    [Fact]
    public void Either_shift_key_counts_as_shift_and_letting_go_of_one_while_the_other_is_down_keeps_it_held()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Shift));

        rig.Down(KeyboardKey.RightShift);
        var down = rig.Down(KeyboardKey.F7);
        rig.Down(KeyboardKey.LeftShift);
        rig.Up(KeyboardKey.RightShift);
        var up = rig.Up(KeyboardKey.LeftShift);

        Assert.Equal([Press(HotkeyAction.Off, down), Release(HotkeyAction.Off, up)], rig.Reports);
    }

    [Fact]
    public void A_modifier_keys_own_modifier_does_not_count_toward_its_own_hotkey()
    {
        rig.Assign(HotkeyAction.PassThrough, HotkeysRig.Key(KeyboardKey.LeftCtrl));
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.LeftCtrl, HotkeyModifiers.Ctrl));

        var alone = rig.Down(KeyboardKey.LeftCtrl);
        var aloneUp = rig.Up(KeyboardKey.LeftCtrl);
        rig.Down(KeyboardKey.RightCtrl);
        var withRight = rig.Down(KeyboardKey.LeftCtrl);
        var withRightUp = rig.Up(KeyboardKey.RightCtrl);
        rig.Up(KeyboardKey.LeftCtrl);

        Assert.Equal(
            [
                Press(HotkeyAction.PassThrough, alone),
                Release(HotkeyAction.PassThrough, aloneUp),
                Press(HotkeyAction.Off, withRight),
                Release(HotkeyAction.Off, withRightUp),
            ],
            rig.Reports);
    }

    [Fact]
    public void A_modifier_key_can_be_a_hotkeys_own_key()
    {
        rig.Assign(HotkeyAction.PushToTalk, HotkeysRig.Key(KeyboardKey.RightCtrl));

        rig.Down(KeyboardKey.LeftCtrl);
        rig.Up(KeyboardKey.LeftCtrl);
        var down = rig.Down(KeyboardKey.RightCtrl);
        var up = rig.Up(KeyboardKey.RightCtrl);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, up)], rig.Reports);
    }
}
