using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HotkeyReport;

namespace TranslationPortal.Tests.Hotkeys;

/// <summary>
/// Asked to assign a hotkey, Hotkeys reports the next combination pressed instead of acting on it, and a hotkey held
/// when it is asked is released (Composition Hotkeys, G8, G26).
/// </summary>
public sealed class HotkeyAssignmentTests : IDisposable
{
    private readonly HotkeysRig rig = new();

    public void Dispose() => rig.Dispose();

    [Fact]
    public void The_next_combination_is_reported_and_nothing_acts_until_its_keys_come_up()
    {
        var asked = rig.Hotkeys.AskForCombination(CancellationToken.None);

        rig.Down(KeyboardKey.LeftCtrl);
        Assert.False(asked.IsCompleted);
        rig.Down(KeyboardKey.F8);
        Assert.True(asked.IsCompletedSuccessfully);
        rig.Edge.Down(KeyboardKey.F8);
        rig.Up(KeyboardKey.F8);
        rig.Up(KeyboardKey.LeftCtrl);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.F8, HotkeyModifiers.Ctrl), Reported(asked));
        Assert.Empty(rig.Reports);
    }

    [Fact]
    public void The_key_pressed_to_reassign_a_hotkey_does_not_act_and_hotkeys_act_again_afterwards()
    {
        var asked = rig.Hotkeys.AskForCombination(CancellationToken.None);

        rig.Down(KeyboardKey.F9);
        rig.Up(KeyboardKey.F9);
        var down = rig.Down(KeyboardKey.F9);
        var up = rig.Up(KeyboardKey.F9);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), Reported(asked));
        Assert.Equal([Press(HotkeyAction.PassThrough, down), Release(HotkeyAction.PassThrough, up)], rig.Reports);
    }

    [Fact]
    public void A_modifier_alone_on_its_way_to_a_combination_is_not_reported()
    {
        var asked = rig.Hotkeys.AskForCombination(CancellationToken.None);

        rig.Down(KeyboardKey.LeftShift);
        rig.Down(KeyboardKey.LeftCtrl);
        rig.Up(KeyboardKey.LeftShift);
        Assert.False(asked.IsCompleted);
        rig.Down(KeyboardKey.F7);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Ctrl), Reported(asked));
    }

    [Fact]
    public void A_modifier_pressed_and_let_go_alone_is_the_combination()
    {
        var asked = rig.Hotkeys.AskForCombination(CancellationToken.None);

        rig.Down(KeyboardKey.LeftShift);
        rig.Down(KeyboardKey.RightCtrl);
        Assert.False(asked.IsCompleted);
        rig.Up(KeyboardKey.RightCtrl);
        rig.Up(KeyboardKey.LeftShift);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.RightCtrl, HotkeyModifiers.Shift), Reported(asked));
        Assert.Empty(rig.Reports);
    }

    [Fact]
    public void A_modifier_let_go_alone_is_the_combination_whichever_modifier_comes_up_first()
    {
        var asked = rig.Hotkeys.AskForCombination(CancellationToken.None);

        rig.Down(KeyboardKey.LeftShift);
        rig.Down(KeyboardKey.RightCtrl);
        rig.Up(KeyboardKey.LeftShift);
        Assert.False(asked.IsCompleted);
        rig.Up(KeyboardKey.RightCtrl);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.RightCtrl, HotkeyModifiers.Shift), Reported(asked));
    }

    [Fact]
    public void A_key_without_a_scan_code_is_reported_by_its_virtual_key()
    {
        var asked = rig.Hotkeys.AskForCombination(CancellationToken.None);

        rig.Down(KeyboardKey.LeftAlt);
        rig.Down(KeyboardKey.WithoutScanCode(0xA6));

        Assert.Equal(Hotkey.FromVirtualKey(0xA6, HotkeyModifiers.Alt), Reported(asked));
    }

    [Fact]
    public void Asking_while_a_hotkey_is_held_releases_it_once()
    {
        var down = rig.Down(KeyboardKey.F8);
        var askedAt = rig.Tick();

        var asked = rig.Hotkeys.AskForCombination(CancellationToken.None);
        rig.Up(KeyboardKey.F8);
        rig.Down(KeyboardKey.F7);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, askedAt)], rig.Reports);
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F7), Reported(asked));
    }

    [Fact]
    public void A_key_held_across_the_ask_does_not_act_until_pressed_again()
    {
        rig.Down(KeyboardKey.F8);
        var asked = rig.Hotkeys.AskForCombination(CancellationToken.None);
        rig.Down(KeyboardKey.F7);
        rig.Up(KeyboardKey.F7);
        rig.Down(KeyboardKey.LeftCtrl);
        rig.Up(KeyboardKey.LeftCtrl);
        rig.Up(KeyboardKey.F8);

        Assert.Single(rig.Reports, report => report.Motion == KeyMotion.Press);
        Assert.Single(rig.Reports, report => report.Motion == KeyMotion.Release);
        Assert.True(asked.IsCompletedSuccessfully);
    }

    [Fact]
    public void A_cancelled_ask_reports_nothing_and_hotkeys_act_again()
    {
        using var cancel = new CancellationTokenSource();
        var asked = rig.Hotkeys.AskForCombination(cancel.Token);

        cancel.Cancel();
        var down = rig.Down(KeyboardKey.F8);

        Assert.True(asked.IsCanceled);
        Assert.Equal([Press(HotkeyAction.PushToTalk, down)], rig.Reports);
    }

    [Fact]
    public void A_second_ask_replaces_the_first()
    {
        var first = rig.Hotkeys.AskForCombination(CancellationToken.None);
        var second = rig.Hotkeys.AskForCombination(CancellationToken.None);

        rig.Down(KeyboardKey.F7);

        Assert.True(first.IsCanceled);
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F7), Reported(second));
        Assert.Empty(rig.Reports);
    }

    private static Hotkey Reported(Task<Hotkey> asked)
    {
        Assert.True(asked.IsCompletedSuccessfully, "No combination was reported.");
        return asked.Result;
    }
}
