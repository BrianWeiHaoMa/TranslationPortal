using TranslationPortal.Hotkeys.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Hotkeys;

/// <summary>Every stored hotkey has words: its modifiers and key as the user's keyboard layout names them.</summary>
public sealed class HotkeyWordsTests
{
    [Theory]
    [InlineData(HotkeyModifiers.None, "F8")]
    [InlineData(HotkeyModifiers.Ctrl, "Strg + F8")]
    [InlineData(HotkeyModifiers.Alt, "Alt + F8")]
    [InlineData(HotkeyModifiers.Shift, "Umschalt + F8")]
    [InlineData(HotkeyModifiers.Win, "Win + F8")]
    [InlineData(Hotkey.AllModifiers, "Strg + Alt + Umschalt + Win + F8")]
    [InlineData(HotkeyModifiers.Shift | HotkeyModifiers.Ctrl, "Strg + Umschalt + F8")]
    public void A_key_by_scan_code_is_said_with_each_set_of_modifiers_in_the_layouts_words(HotkeyModifiers modifiers, string words)
    {
        using var rig = new HotkeysRig();

        Assert.Equal(words, rig.Hotkeys.Say(Hotkey.FromScanCode(0x42, false, modifiers)));
    }

    [Fact]
    public void An_extended_key_is_said_by_its_own_name_not_its_unextended_twin()
    {
        using var rig = new HotkeysRig();
        rig.Edge.KeyNames[(0x1C, false, 0)] = "Enter";

        Assert.Equal("Num Enter", rig.Hotkeys.Say(Hotkey.FromScanCode(0x1C, true, HotkeyModifiers.None)));
        Assert.Equal("Enter", rig.Hotkeys.Say(Hotkey.FromScanCode(0x1C, false, HotkeyModifiers.None)));
    }

    [Fact]
    public void A_key_by_virtual_key_code_is_said_by_the_layouts_name_for_that_code()
    {
        using var rig = new HotkeysRig();

        Assert.Equal("Alt + Volume Up", rig.Hotkeys.Say(Hotkey.FromVirtualKey(0xAF, HotkeyModifiers.Alt)));
    }

    [Fact]
    public void A_key_the_layout_names_nothing_is_said_by_its_code()
    {
        using var rig = new HotkeysRig();
        rig.Edge.KeyNames.Remove((0x1D, false, 0));

        Assert.Equal("Ctrl + Key 6F (extended)", rig.Hotkeys.Say(Hotkey.FromScanCode(0x6F, true, HotkeyModifiers.Ctrl)));
        Assert.Equal("Key 6F", rig.Hotkeys.Say(Hotkey.FromScanCode(0x6F, false, HotkeyModifiers.None)));
        Assert.Equal("Virtual key E9", rig.Hotkeys.Say(Hotkey.FromVirtualKey(0xE9, HotkeyModifiers.None)));
    }

    [Fact]
    public void A_hotkey_that_names_no_key_has_no_words()
    {
        using var rig = new HotkeysRig();

        Assert.Throws<ArgumentException>(() => rig.Hotkeys.Say(default));
    }

    [Fact]
    public void Windows_keyboard_layout_names_function_keys_by_scan_code_and_by_virtual_key_code()
    {
        using var edge = new WindowsKeyboardEdge();

        // F8 is labelled F8 on every keyboard layout Windows ships.
        Assert.Equal("F8", edge.KeyName(0x42, false, 0));
        Assert.Equal("F8", edge.KeyName(0, false, 0x77));
        Assert.Null(edge.KeyName(0, false, 0xFF));
    }

    [Fact]
    public void Windows_keyboard_layout_names_pause_by_its_own_name_and_leaves_media_keys_unnamed()
    {
        using var edge = new WindowsKeyboardEdge();

        // Pause maps to E1 1D, whose 1D alone names Right Ctrl.
        Assert.Equal("Pause", edge.KeyName(0, false, 0x13));
        // Volume Up is E0 30: layouts give it no name, and 30 alone names B.
        Assert.Null(edge.KeyName(0x30, true, 0));
        Assert.Null(edge.KeyName(0, false, 0xAF));
        Assert.NotEqual(edge.KeyName(0x1D, false, 0), edge.KeyName(0x1D, true, 0));
    }
}
