using TranslationPortal.Settings;

namespace TranslationPortal.Hotkeys;

/// <summary>
/// Names for keys Windows' keyboard layouts give no name of their own: the media, volume, browser and launch keys, and
/// F13 to F24. Each key is listed by both forms a hotkey can be stored in, its scan code with the extended-key flag and its
/// virtual-key code, so it reads alike in either. Only <see cref="HotkeyWords"/> asks, and only after the layout named nothing.
/// </summary>
internal static class KeyNamesLayoutsOmit
{
    // Scan codes as Windows reports them, checked against MapVirtualKeyW(MAPVK_VK_TO_VSC_EX) on Windows 11 build 26300.
    private static readonly (int ScanCode, bool Extended, int VirtualKey, string Name)[] Keys =
    [
        (0x20, true, 0xAD, "Mute"),
        (0x2E, true, 0xAE, "Volume Down"),
        (0x30, true, 0xAF, "Volume Up"),
        (0x19, true, 0xB0, "Next Track"),
        (0x10, true, 0xB1, "Previous Track"),
        (0x24, true, 0xB2, "Stop Media"),
        (0x22, true, 0xB3, "Play/Pause"),
        (0x6C, true, 0xB4, "Mail"),
        (0x6D, true, 0xB5, "Media Select"),
        (0x6B, true, 0xB6, "Launch App 1"),
        (0x21, true, 0xB7, "Launch App 2"),
        (0x6A, true, 0xA6, "Browser Back"),
        (0x69, true, 0xA7, "Browser Forward"),
        (0x67, true, 0xA8, "Browser Refresh"),
        (0x68, true, 0xA9, "Browser Stop"),
        (0x65, true, 0xAA, "Browser Search"),
        (0x66, true, 0xAB, "Browser Favorites"),
        (0x32, true, 0xAC, "Browser Home"),
        (0x64, false, 0x7C, "F13"),
        (0x65, false, 0x7D, "F14"),
        (0x66, false, 0x7E, "F15"),
        (0x67, false, 0x7F, "F16"),
        (0x68, false, 0x80, "F17"),
        (0x69, false, 0x81, "F18"),
        (0x6A, false, 0x82, "F19"),
        (0x6B, false, 0x83, "F20"),
        (0x6C, false, 0x84, "F21"),
        (0x6D, false, 0x85, "F22"),
        (0x6E, false, 0x86, "F23"),
        (0x76, false, 0x87, "F24"),
    ];

    /// <summary>The name of the hotkey's key, by the form it is stored in; null for a key not listed here.</summary>
    public static string? Find(Hotkey hotkey)
    {
        foreach (var (scanCode, extended, virtualKey, name) in Keys)
        {
            if (hotkey.HasScanCode ? hotkey.ScanCode == scanCode && hotkey.Extended == extended : hotkey.VirtualKey == virtualKey)
            {
                return name;
            }
        }

        return null;
    }
}
