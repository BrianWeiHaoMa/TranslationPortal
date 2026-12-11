using TranslationPortal.Settings;

namespace TranslationPortal.Hotkeys;

/// <summary>
/// Which hotkeys type in other programs: Hotkeys takes no key from the focused program (S3), so a hotkey that is a key
/// typing a character, Space or Enter there, alone or with Shift, still types it. Known by the key's place on the
/// keyboard, never by its words, which the user's layout writes.
/// </summary>
internal static class TypingKeys
{
    public static bool Types(Hotkey hotkey) =>
        (hotkey.Modifiers & ~HotkeyModifiers.Shift) == HotkeyModifiers.None
        && (hotkey.HasScanCode ? ByScanCode(hotkey.ScanCode, hotkey.Extended) : ByVirtualKey(hotkey.VirtualKey));

    // Scan code set 1, which every layout shares: the layout decides only which character each place types.
    private static bool ByScanCode(int scanCode, bool extended) => (scanCode, extended) switch
    {
        ( >= 0x02 and <= 0x0D, false) => true, // the digit row, through = on US layouts
        ( >= 0x10 and <= 0x1B, false) => true, // Q to ]
        ( >= 0x1E and <= 0x29, false) => true, // A to `
        ( >= 0x2B and <= 0x35, false) => true, // \ to /
        (0x56 or 0x73 or 0x7D, false) => true, // the ISO key beside left Shift, and the Japanese ro and yen keys
        (0x39, false) => true, // Space
        (0x1C, _) => true, // Enter, and the keypad's with E0
        (0x37 or 0x4A or 0x4E, false) => true, // keypad *, - and +
        ( >= 0x47 and <= 0x53, false) => true, // keypad digits and point, which type while Num Lock is on, as it starts
        (0x35, true) => true, // keypad /
        _ => false,
    };

    private static bool ByVirtualKey(int virtualKey) => virtualKey switch
    {
        0x0D or 0x20 => true, // Enter, Space
        >= 0x30 and <= 0x39 => true, // digits
        >= 0x41 and <= 0x5A => true, // letters
        >= 0x60 and <= 0x6F and not 0x6C => true, // keypad digits and operators, not its separator
        >= 0xBA and <= 0xC0 => true, // punctuation
        >= 0xDB and <= 0xDF => true,
        0xE2 => true, // the ISO key beside left Shift
        _ => false,
    };
}
