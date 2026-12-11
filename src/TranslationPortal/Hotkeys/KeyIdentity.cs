using TranslationPortal.Hotkeys.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Hotkeys;

/// <summary>
/// A physical key as Composition Hotkeys identifies it: by its scan code and extended-key flag, or by its virtual-key
/// code when the keyboard gives no scan code; or a mouse button, as that button. The same identity a stored
/// <see cref="Hotkey"/>'s key or button has.
/// </summary>
internal readonly record struct KeyIdentity(int ScanCode, bool Extended, int VirtualKey, MouseButton Button = MouseButton.None)
{
    public static KeyIdentity Of(KeyStroke stroke) =>
        stroke.Button != MouseButton.None ? new(0, false, 0, stroke.Button)
        : stroke.ScanCode != 0 ? new(stroke.ScanCode, stroke.Extended, 0) : new(0, false, stroke.VirtualKey);

    public static KeyIdentity Of(Hotkey hotkey) =>
        hotkey.IsButton ? new(0, false, 0, hotkey.Button)
        : hotkey.HasScanCode ? new(hotkey.ScanCode, hotkey.Extended, 0) : new(0, false, hotkey.VirtualKey);

    /// <summary>False only for a stroke that named neither a key nor a button.</summary>
    public bool Names => ScanCode != 0 || VirtualKey != 0 || Button != MouseButton.None;

    /// <summary>The modifier this key is, either side's key counting as its modifier; <see cref="HotkeyModifiers.None"/> for any other key and every button.</summary>
    public HotkeyModifiers Modifier => Button != MouseButton.None ? HotkeyModifiers.None
        : ScanCode != 0 ? ByScanCode(ScanCode, Extended) : ByVirtualKey(VirtualKey);

    public Hotkey With(HotkeyModifiers modifiers) =>
        Button != MouseButton.None ? Hotkey.FromButton(Button, modifiers)
        : ScanCode != 0 ? Hotkey.FromScanCode(ScanCode, Extended, modifiers) : Hotkey.FromVirtualKey(VirtualKey, modifiers);

    private static HotkeyModifiers ByScanCode(int scanCode, bool extended) => (scanCode, extended) switch
    {
        (0x1D, _) => HotkeyModifiers.Ctrl, // left Ctrl, and right Ctrl with E0
        (0x2A or 0x36, false) => HotkeyModifiers.Shift, // left and right Shift; with E0 it is the shift Windows adds around some keys
        (0x38, _) => HotkeyModifiers.Alt, // left Alt, and right Alt with E0
        (0x5B or 0x5C, true) => HotkeyModifiers.Win,
        _ => HotkeyModifiers.None,
    };

    private static HotkeyModifiers ByVirtualKey(int virtualKey) => virtualKey switch
    {
        0x11 or 0xA2 or 0xA3 => HotkeyModifiers.Ctrl,
        0x10 or 0xA0 or 0xA1 => HotkeyModifiers.Shift,
        0x12 or 0xA4 or 0xA5 => HotkeyModifiers.Alt,
        0x5B or 0x5C => HotkeyModifiers.Win,
        _ => HotkeyModifiers.None,
    };
}
