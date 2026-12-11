using System.Threading.Channels;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HotkeyReport;

namespace TranslationPortal.Tests.Hotkeys;

/// <summary>
/// Asked to assign a hotkey, Hotkeys reports each combination pressed instead of acting on it until the ask ends, and a
/// hotkey held when it is asked is released (Composition Hotkeys, G8, G26).
/// </summary>
public sealed class HotkeyAssignmentTests : IDisposable
{
    private readonly HotkeysRig rig = new();

    public void Dispose() => rig.Dispose();

    [Fact]
    public void The_next_combination_is_reported_and_nothing_acts_until_its_keys_come_up()
    {
        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);

        rig.Down(KeyboardKey.LeftCtrl);
        Assert.False(asked.TryPeek(out _));
        rig.Down(KeyboardKey.F8);
        Assert.True(asked.TryPeek(out _));
        rig.Edge.Down(KeyboardKey.F8);
        rig.Up(KeyboardKey.F8);
        rig.Up(KeyboardKey.LeftCtrl);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.F8, HotkeyModifiers.Ctrl), Reported(asked));
        Assert.Empty(rig.Reports);
    }

    [Fact]
    public void The_key_pressed_to_reassign_a_hotkey_does_not_act_and_hotkeys_act_again_once_the_ask_ends()
    {
        using var cancel = new CancellationTokenSource();
        var asked = rig.Hotkeys.AskForCombinations(cancel.Token);

        rig.Down(KeyboardKey.F9);
        rig.Up(KeyboardKey.F9);
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), Reported(asked));
        cancel.Cancel();
        var down = rig.Down(KeyboardKey.F9);
        var up = rig.Up(KeyboardKey.F9);

        Assert.Equal([Press(HotkeyAction.PassThrough, down), Release(HotkeyAction.PassThrough, up)], rig.Reports);
    }

    [Fact]
    public void Each_combination_is_reported_in_order_until_the_ask_ends_and_none_acts_meanwhile()
    {
        using var cancel = new CancellationTokenSource();
        var asked = rig.Hotkeys.AskForCombinations(cancel.Token);

        // F9 is the pass-through hotkey; held through the keyboard's auto-repeat, it is one combination.
        rig.Edge.Tap(KeyboardKey.F9, repeats: 3);
        rig.Edge.Down(KeyboardKey.LeftCtrl);
        rig.Edge.Tap(KeyboardKey.F8);
        rig.Edge.Up(KeyboardKey.LeftCtrl);
        rig.Edge.Tap(KeyboardKey.F9);
        rig.Edge.Down(KeyboardKey.F7);
        cancel.Cancel();
        rig.Edge.Up(KeyboardKey.F7);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), Reported(asked));
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F8, HotkeyModifiers.Ctrl), Reported(asked));
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F9), Reported(asked));
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F7), Reported(asked));
        Assert.False(asked.TryPeek(out _));
        Assert.True(asked.Completion.IsCompleted);
        Assert.Empty(rig.Reports);
    }

    [Fact]
    public void Escape_is_reported_as_a_combination_alone_and_with_a_modifier()
    {
        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);

        rig.Edge.Tap(KeyboardKey.Escape);
        rig.Edge.Down(KeyboardKey.LeftCtrl);
        rig.Edge.Tap(KeyboardKey.Escape);
        rig.Edge.Up(KeyboardKey.LeftCtrl);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.Escape), Reported(asked));
        Assert.Equal(HotkeysRig.Key(KeyboardKey.Escape, HotkeyModifiers.Ctrl), Reported(asked));
        Assert.Empty(rig.Reports);
    }

    [Fact]
    public void A_modifier_alone_on_its_way_to_a_combination_is_not_reported()
    {
        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);

        rig.Down(KeyboardKey.LeftShift);
        rig.Down(KeyboardKey.LeftCtrl);
        rig.Up(KeyboardKey.LeftShift);
        Assert.False(asked.TryPeek(out _));
        rig.Down(KeyboardKey.F7);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Ctrl), Reported(asked));
    }

    [Fact]
    public void A_modifier_pressed_and_let_go_alone_is_the_combination()
    {
        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);

        rig.Down(KeyboardKey.LeftShift);
        rig.Down(KeyboardKey.RightCtrl);
        Assert.False(asked.TryPeek(out _));
        rig.Up(KeyboardKey.RightCtrl);
        rig.Up(KeyboardKey.LeftShift);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.RightCtrl, HotkeyModifiers.Shift), Reported(asked));
        Assert.Empty(rig.Reports);
    }

    [Fact]
    public void A_modifier_let_go_alone_is_the_combination_whichever_modifier_comes_up_first()
    {
        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);

        rig.Down(KeyboardKey.LeftShift);
        rig.Down(KeyboardKey.RightCtrl);
        rig.Up(KeyboardKey.LeftShift);
        Assert.False(asked.TryPeek(out _));
        rig.Up(KeyboardKey.RightCtrl);

        Assert.Equal(HotkeysRig.Key(KeyboardKey.RightCtrl, HotkeyModifiers.Shift), Reported(asked));
    }

    [Fact]
    public void A_key_without_a_scan_code_is_reported_by_its_virtual_key()
    {
        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);

        rig.Down(KeyboardKey.LeftAlt);
        rig.Down(KeyboardKey.WithoutScanCode(0xA6));

        Assert.Equal(Hotkey.FromVirtualKey(0xA6, HotkeyModifiers.Alt), Reported(asked));
    }

    [Fact]
    public void Asking_while_a_hotkey_is_held_releases_it_once()
    {
        var down = rig.Down(KeyboardKey.F8);
        var askedAt = rig.Tick();

        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);
        rig.Up(KeyboardKey.F8);
        rig.Down(KeyboardKey.F7);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, askedAt)], rig.Reports);
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F7), Reported(asked));
    }

    [Fact]
    public void A_key_held_across_the_ask_does_not_act_until_pressed_again()
    {
        rig.Down(KeyboardKey.F8);
        var asked = rig.Hotkeys.AskForCombinations(CancellationToken.None);
        rig.Down(KeyboardKey.F7);
        rig.Up(KeyboardKey.F7);
        rig.Down(KeyboardKey.LeftCtrl);
        rig.Up(KeyboardKey.LeftCtrl);
        rig.Up(KeyboardKey.F8);

        Assert.Single(rig.Reports, report => report.Motion == KeyMotion.Press);
        Assert.Single(rig.Reports, report => report.Motion == KeyMotion.Release);
        Assert.True(asked.TryPeek(out _));
    }

    [Fact]
    public void A_cancelled_ask_reports_nothing_and_hotkeys_act_again()
    {
        using var cancel = new CancellationTokenSource();
        var asked = rig.Hotkeys.AskForCombinations(cancel.Token);

        cancel.Cancel();
        var down = rig.Down(KeyboardKey.F8);

        Assert.True(asked.Completion.IsCompleted);
        Assert.Equal([Press(HotkeyAction.PushToTalk, down)], rig.Reports);
    }

    [Fact]
    public void A_second_ask_replaces_the_first()
    {
        var first = rig.Hotkeys.AskForCombinations(CancellationToken.None);
        var second = rig.Hotkeys.AskForCombinations(CancellationToken.None);

        rig.Down(KeyboardKey.F7);

        Assert.True(first.Completion.IsCompleted);
        Assert.Equal(HotkeysRig.Key(KeyboardKey.F7), Reported(second));
        Assert.Empty(rig.Reports);
    }

    private static Hotkey Reported(ChannelReader<Hotkey> asked)
    {
        Assert.True(asked.TryRead(out var combination), "No combination was reported.");
        return combination;
    }
}
