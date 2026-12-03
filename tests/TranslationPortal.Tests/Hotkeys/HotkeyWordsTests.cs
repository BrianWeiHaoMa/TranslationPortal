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

    // Keys Windows' layouts leave unnamed, by scan code with the extended-key flag and by virtual-key code (winuser.h VK_*).
    public static TheoryData<int, bool, int, string> KeysLayoutsLeaveUnnamed => new()
    {
        { 0x20, true, 0xAD, "Mute" },
        { 0x2E, true, 0xAE, "Volume Down" },
        { 0x30, true, 0xAF, "Volume Up" },
        { 0x19, true, 0xB0, "Next Track" },
        { 0x10, true, 0xB1, "Previous Track" },
        { 0x24, true, 0xB2, "Stop Media" },
        { 0x22, true, 0xB3, "Play/Pause" },
        { 0x6C, true, 0xB4, "Mail" },
        { 0x6D, true, 0xB5, "Media Select" },
        { 0x6B, true, 0xB6, "Launch App 1" },
        { 0x21, true, 0xB7, "Launch App 2" },
        { 0x6A, true, 0xA6, "Browser Back" },
        { 0x69, true, 0xA7, "Browser Forward" },
        { 0x67, true, 0xA8, "Browser Refresh" },
        { 0x68, true, 0xA9, "Browser Stop" },
        { 0x65, true, 0xAA, "Browser Search" },
        { 0x66, true, 0xAB, "Browser Favorites" },
        { 0x32, true, 0xAC, "Browser Home" },
        { 0x64, false, 0x7C, "F13" },
        { 0x65, false, 0x7D, "F14" },
        { 0x66, false, 0x7E, "F15" },
        { 0x67, false, 0x7F, "F16" },
        { 0x68, false, 0x80, "F17" },
        { 0x69, false, 0x81, "F18" },
        { 0x6A, false, 0x82, "F19" },
        { 0x6B, false, 0x83, "F20" },
        { 0x6C, false, 0x84, "F21" },
        { 0x6D, false, 0x85, "F22" },
        { 0x6E, false, 0x86, "F23" },
        { 0x76, false, 0x87, "F24" },
    };

    [Theory]
    [MemberData(nameof(KeysLayoutsLeaveUnnamed))]
    public void A_key_the_layout_leaves_unnamed_is_said_by_one_name_in_either_form_it_is_stored_in(int scanCode, bool extended, int virtualKey, string name)
    {
        using var rig = LayoutNamingNoneOfThem();

        Assert.Equal(name, rig.Hotkeys.Say(Hotkey.FromScanCode(scanCode, extended, HotkeyModifiers.None)));
        Assert.Equal(name, rig.Hotkeys.Say(Hotkey.FromVirtualKey(virtualKey, HotkeyModifiers.None)));
        Assert.Equal("Alt + " + name, rig.Hotkeys.Say(Hotkey.FromScanCode(scanCode, extended, HotkeyModifiers.Alt)));
    }

    [Fact]
    public void The_added_names_give_no_two_different_keys_one_name()
    {
        using var rig = LayoutNamingNoneOfThem();
        var keys = KeysLayoutsLeaveUnnamed.Select(row => ((int)row[0], (bool)row[1], (int)row[2])).ToList();
        // A key's two stored forms share its name; any two keys, and every key against one in no list, differ.
        var named = keys.SelectMany(key => new[]
        {
            (Key: key, Words: rig.Hotkeys.Say(Hotkey.FromScanCode(key.Item1, key.Item2, HotkeyModifiers.None))),
            (Key: key, Words: rig.Hotkeys.Say(Hotkey.FromVirtualKey(key.Item3, HotkeyModifiers.None))),
        }).ToList();

        Assert.All(named.GroupBy(item => item.Words), group => Assert.Single(group.Select(item => item.Key).Distinct()));
        Assert.Equal(keys.Count, named.Select(item => item.Words).Distinct().Count());
        // The same scan code without the flag, or with it where only the unflagged one is listed, is another key.
        Assert.Equal("Key 30", rig.Hotkeys.Say(Hotkey.FromScanCode(0x30, false, HotkeyModifiers.None)));
        Assert.Equal("Key 64 (extended)", rig.Hotkeys.Say(Hotkey.FromScanCode(0x64, true, HotkeyModifiers.None)));
        Assert.DoesNotContain(named, item => item.Words.StartsWith("Key ", StringComparison.Ordinal) || item.Words.StartsWith("Virtual key ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_name_the_layout_gives_wins_over_the_added_one()
    {
        using var rig = LayoutNamingNoneOfThem();
        rig.Edge.KeyNames[(0x30, true, 0)] = "Lauter";
        rig.Edge.KeyNames[(0, false, 0x7C)] = "Taste F13";

        Assert.Equal("Lauter", rig.Hotkeys.Say(Hotkey.FromScanCode(0x30, true, HotkeyModifiers.None)));
        Assert.Equal("Taste F13", rig.Hotkeys.Say(Hotkey.FromVirtualKey(0x7C, HotkeyModifiers.None)));
        Assert.Equal("Volume Up", rig.Hotkeys.Say(Hotkey.FromVirtualKey(0xAF, HotkeyModifiers.None)));
    }

    // The stand-in layout names Volume Up by its virtual-key code; Windows' layouts name it in neither form.
    private static HotkeysRig LayoutNamingNoneOfThem()
    {
        var rig = new HotkeysRig();
        rig.Edge.KeyNames.Remove((0, false, 0xAF));
        return rig;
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
