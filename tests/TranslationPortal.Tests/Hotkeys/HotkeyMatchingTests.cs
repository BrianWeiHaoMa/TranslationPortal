using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HotkeyReport;

namespace TranslationPortal.Tests.Hotkeys;

/// <summary>
/// One press when an assigned combination becomes held and one release when any of its keys is let go, each with its
/// instant; auto-repeat reports nothing; other keys held never stop a hotkey (Composition Hotkeys, G8, G11, R7).
/// </summary>
public sealed class HotkeyMatchingTests : IDisposable
{
    private readonly HotkeysRig rig = new();

    public void Dispose() => rig.Dispose();

    [Fact]
    public void Auto_repeat_reports_nothing_more()
    {
        var down = rig.Down(KeyboardKey.F8);
        rig.Tick();
        rig.Edge.Down(KeyboardKey.F8);
        rig.Tick();
        rig.Edge.Down(KeyboardKey.F8);
        rig.Edge.Down(KeyboardKey.F8);
        var up = rig.Up(KeyboardKey.F8);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, up)], rig.Reports);
    }

    [Fact]
    public void A_combination_becomes_held_whichever_key_goes_down_last()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Ctrl));

        rig.Down(KeyboardKey.LeftCtrl);
        var keyLast = rig.Down(KeyboardKey.F7);
        var keyUp = rig.Up(KeyboardKey.F7);
        rig.Up(KeyboardKey.LeftCtrl);
        rig.Down(KeyboardKey.F7);
        var ctrlLast = rig.Down(KeyboardKey.LeftCtrl);
        var ctrlUp = rig.Up(KeyboardKey.LeftCtrl);
        rig.Up(KeyboardKey.F7);

        Assert.Equal(
            [Press(HotkeyAction.Off, keyLast), Release(HotkeyAction.Off, keyUp), Press(HotkeyAction.Off, ctrlLast), Release(HotkeyAction.Off, ctrlUp)],
            rig.Reports);
    }

    [Fact]
    public void A_combination_is_not_held_while_one_of_its_modifiers_is_missing()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift));

        rig.Down(KeyboardKey.LeftCtrl);
        rig.Down(KeyboardKey.F7);
        rig.Up(KeyboardKey.F7);
        rig.Up(KeyboardKey.LeftCtrl);

        Assert.Empty(rig.Reports);
    }

    [Theory]
    [MemberData(nameof(OtherKeys))]
    public void Other_keys_held_do_not_stop_a_hotkey(string name)
    {
        var other = Other(name);
        rig.Down(other);
        var down = rig.Down(KeyboardKey.F8);
        rig.Up(other);
        var up = rig.Up(KeyboardKey.F8);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, up)], rig.Reports);
    }

    [Theory]
    [MemberData(nameof(OtherKeys))]
    public void A_key_going_down_and_up_during_a_hold_reports_nothing(string name)
    {
        var down = rig.Down(KeyboardKey.F8);
        rig.Down(Other(name));
        rig.Up(Other(name));
        var up = rig.Up(KeyboardKey.F8);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down), Release(HotkeyAction.PushToTalk, up)], rig.Reports);
    }

    [Fact]
    public void Two_hotkeys_held_at_once_are_each_pressed_and_released()
    {
        var pushToTalk = rig.Down(KeyboardKey.F8);
        var passThrough = rig.Down(KeyboardKey.F9);
        var passThroughUp = rig.Up(KeyboardKey.F9);
        var pushToTalkUp = rig.Up(KeyboardKey.F8);

        Assert.Equal(
            [
                Press(HotkeyAction.PushToTalk, pushToTalk),
                Press(HotkeyAction.PassThrough, passThrough),
                Release(HotkeyAction.PassThrough, passThroughUp),
                Release(HotkeyAction.PushToTalk, pushToTalkUp),
            ],
            rig.Reports);
    }

    [Fact]
    public void Of_two_hotkeys_on_one_key_the_one_with_the_held_modifiers_is_meant()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F8, HotkeyModifiers.Ctrl));

        rig.Down(KeyboardKey.LeftCtrl);
        var withCtrl = rig.Down(KeyboardKey.F8);
        var withCtrlUp = rig.Up(KeyboardKey.F8);
        rig.Up(KeyboardKey.LeftCtrl);
        var alone = rig.Down(KeyboardKey.F8);
        var aloneUp = rig.Up(KeyboardKey.F8);

        Assert.Equal(
            [Press(HotkeyAction.Off, withCtrl), Release(HotkeyAction.Off, withCtrlUp), Press(HotkeyAction.PushToTalk, alone), Release(HotkeyAction.PushToTalk, aloneUp)],
            rig.Reports);
    }

    [Fact]
    public void A_combination_on_a_held_key_becomes_held_too_when_its_modifier_goes_down()
    {
        rig.Assign(HotkeyAction.Cancel, HotkeysRig.Key(KeyboardKey.F8, HotkeyModifiers.Ctrl));

        var down = rig.Down(KeyboardKey.F8);
        var ctrl = rig.Down(KeyboardKey.LeftCtrl);
        var ctrlUp = rig.Up(KeyboardKey.LeftCtrl);
        var up = rig.Up(KeyboardKey.F8);

        Assert.Equal(
            [
                Press(HotkeyAction.PushToTalk, down),
                Press(HotkeyAction.Cancel, ctrl),
                Release(HotkeyAction.Cancel, ctrlUp),
                Release(HotkeyAction.PushToTalk, up),
            ],
            rig.Reports);
    }

    [Fact]
    public void A_save_of_something_else_leaves_a_key_down_able_to_become_held()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Ctrl));

        rig.Down(KeyboardKey.F7);
        Assert.True(rig.Settings.SetOutgoingVoiceVolume(0.5).IsSaved);
        var ctrl = rig.Down(KeyboardKey.LeftCtrl);

        Assert.Equal([Press(HotkeyAction.Off, ctrl)], rig.Reports);
    }

    [Fact]
    public void Letting_go_of_a_modifier_releases_and_the_key_after_reports_nothing()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Ctrl));

        rig.Down(KeyboardKey.LeftCtrl);
        var down = rig.Down(KeyboardKey.F7);
        var ctrlUp = rig.Up(KeyboardKey.LeftCtrl);
        rig.Tick();
        rig.Edge.Down(KeyboardKey.F7);
        rig.Up(KeyboardKey.F7);

        Assert.Equal([Press(HotkeyAction.Off, down), Release(HotkeyAction.Off, ctrlUp)], rig.Reports);
    }

    [Fact]
    public void The_modifier_going_down_again_while_the_key_is_still_down_holds_the_combination_again()
    {
        rig.Assign(HotkeyAction.Off, HotkeysRig.Key(KeyboardKey.F7, HotkeyModifiers.Ctrl));

        rig.Down(KeyboardKey.LeftCtrl);
        var first = rig.Down(KeyboardKey.F7);
        var firstUp = rig.Up(KeyboardKey.LeftCtrl);
        var again = rig.Down(KeyboardKey.LeftCtrl);
        var againUp = rig.Up(KeyboardKey.F7);
        rig.Up(KeyboardKey.LeftCtrl);

        Assert.Equal(
            [Press(HotkeyAction.Off, first), Release(HotkeyAction.Off, firstUp), Press(HotkeyAction.Off, again), Release(HotkeyAction.Off, againUp)],
            rig.Reports);
    }

    [Fact]
    public void A_key_let_go_that_was_down_before_the_start_reports_nothing()
    {
        rig.Up(KeyboardKey.F8);
        rig.Up(KeyboardKey.LeftCtrl);
        var down = rig.Down(KeyboardKey.F8);

        Assert.Equal([Press(HotkeyAction.PushToTalk, down)], rig.Reports);
    }

    public static TheoryData<string> OtherKeys() => new() { "W", "LeftShift", "LeftCtrl" };

    private static KeyboardKey Other(string name) => name switch
    {
        "W" => KeyboardKey.W,
        "LeftShift" => KeyboardKey.LeftShift,
        "LeftCtrl" => KeyboardKey.LeftCtrl,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
}
