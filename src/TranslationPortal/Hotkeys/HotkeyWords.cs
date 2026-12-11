using TranslationPortal.Hotkeys.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Hotkeys;

/// <summary>
/// The one place a hotkey is said in words: its modifiers, then its key, each as the user's keyboard layout names it,
/// joined by " + ". A key the layout names nothing is said by the name <see cref="KeyNamesLayoutsOmit"/> gives it, and
/// failing that by its code, so every stored hotkey has words and keys in no list still differ in them. A mouse button
/// is said by the words of <see cref="ButtonWords"/>, which no keyboard layout gives.
/// </summary>
internal static class HotkeyWords
{
    // Ctrl, Alt and Shift are named by their left keys' scan codes, so a layout's own words for them are used.
    private static readonly (HotkeyModifiers Modifier, int ScanCode, bool Extended, string Fallback)[] Modifiers =
    [
        (HotkeyModifiers.Ctrl, 0x1D, false, "Ctrl"),
        (HotkeyModifiers.Alt, 0x38, false, "Alt"),
        (HotkeyModifiers.Shift, 0x2A, false, "Shift"),
    ];

    public static string Say(Hotkey hotkey, IKeyboardEdge edge)
    {
        if (!hotkey.NamesAKey)
        {
            throw new ArgumentException("The hotkey names no key.", nameof(hotkey));
        }

        var words = new List<string>();
        foreach (var (modifier, scanCode, extended, fallback) in Modifiers)
        {
            if (hotkey.Modifiers.HasFlag(modifier))
            {
                words.Add(Named(edge.KeyName(scanCode, extended, 0)) ?? fallback);
            }
        }

        // Keyboards print the Windows logo on this key rather than a word, and layouts call it "Left Windows".
        if (hotkey.Modifiers.HasFlag(HotkeyModifiers.Win))
        {
            words.Add("Win");
        }

        if (hotkey.IsButton)
        {
            words.Add(ButtonWords(hotkey.Button));
            return string.Join(" + ", words);
        }

        // The layout's own name comes first: a user whose layout names a media key reads it as everywhere else on their PC.
        words.Add(Named(edge.KeyName(hotkey.ScanCode, hotkey.Extended, hotkey.VirtualKey)) ?? KeyNamesLayoutsOmit.Find(hotkey) ?? ByCode(hotkey));
        return string.Join(" + ", words);
    }

    /// <summary>The words for a mouse button: the side buttons by the numbers mice and games give them.</summary>
    public static string ButtonWords(MouseButton button) => button switch
    {
        MouseButton.Middle => "Middle button",
        MouseButton.X1 => "Mouse 4",
        MouseButton.X2 => "Mouse 5",
        _ => throw new ArgumentOutOfRangeException(nameof(button), button, "Not a hotkey's button."),
    };

    private static string? Named(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private static string ByCode(Hotkey hotkey) => hotkey.HasScanCode
        ? $"Key {hotkey.ScanCode:X2}{(hotkey.Extended ? " (extended)" : "")}"
        : $"Virtual key {hotkey.VirtualKey:X2}";
}
