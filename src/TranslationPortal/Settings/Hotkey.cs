namespace TranslationPortal.Settings;

public enum HotkeyAction
{
    PushToTalk,
    PassThrough,
    Off,
    Cancel,
    Incoming,

    /// <summary>Empties the recent conversation as the main window's control does (G11, G24).</summary>
    ClearConversation,

    /// <summary>Replays in the headphones the latest voiced entry still held for replay (G11, G18).</summary>
    Replay,
}

/// <summary>A hotkey becoming held, or one of its keys let go.</summary>
public enum KeyMotion
{
    Press,
    Release,
}

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>
/// A mouse button a hotkey can be (G11): the middle one or either side one, never the left or the right, which have no
/// value here.
/// </summary>
public enum MouseButton
{
    None,
    Middle,

    /// <summary>The first side button, Windows' <c>XBUTTON1</c>, said "Mouse 4".</summary>
    X1,

    /// <summary>The second side button, Windows' <c>XBUTTON2</c>, said "Mouse 5".</summary>
    X2,
}

/// <summary>
/// One key, by scan code and extended-key flag, or by virtual-key code when the keyboard gave no scan code, or one
/// mouse button, with a set of modifiers. Equality is this identity, so the order modifiers were given in never matters,
/// and a button never equals a key, even one whose virtual-key code Windows gives that button.
/// </summary>
public readonly record struct Hotkey
{
    internal const string TranslateOnOffLabel = "Translate on/off";

    public const HotkeyModifiers AllModifiers = HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win;

    private Hotkey(int scanCode, bool extended, int virtualKey, MouseButton button, HotkeyModifiers modifiers)
    {
        if ((modifiers & ~AllModifiers) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(modifiers), modifiers, "Only Ctrl, Alt, Shift, and Win are modifiers.");
        }

        ScanCode = scanCode;
        Extended = extended;
        VirtualKey = virtualKey;
        Button = button;
        Modifiers = modifiers;
    }

    /// <summary>The key's scan code, or 0 when it is identified by its virtual-key code.</summary>
    public int ScanCode { get; }

    public bool Extended { get; }

    /// <summary>The key's virtual-key code when the keyboard gave no scan code; otherwise 0.</summary>
    public int VirtualKey { get; }

    /// <summary>The mouse button, or <see cref="MouseButton.None"/> for a key.</summary>
    public MouseButton Button { get; }

    public HotkeyModifiers Modifiers { get; }

    public bool HasScanCode => ScanCode != 0;

    public bool IsButton => Button != MouseButton.None;

    /// <summary>False only for <c>default(Hotkey)</c>, which names no key and no button.</summary>
    public bool NamesAKey => HasScanCode || VirtualKey != 0 || IsButton;

    public static Hotkey FromScanCode(int scanCode, bool extended, HotkeyModifiers modifiers)
    {
        if (scanCode is < 1 or > 0xFF)
        {
            throw new ArgumentOutOfRangeException(nameof(scanCode), scanCode, "A scan code is from 1 to 255.");
        }

        return new Hotkey(scanCode, extended, 0, MouseButton.None, modifiers);
    }

    public static Hotkey FromVirtualKey(int virtualKey, HotkeyModifiers modifiers)
    {
        if (virtualKey is < 1 or > 0xFE)
        {
            throw new ArgumentOutOfRangeException(nameof(virtualKey), virtualKey, "A virtual-key code is from 1 to 254.");
        }

        return new Hotkey(0, false, virtualKey, MouseButton.None, modifiers);
    }

    public static Hotkey FromButton(MouseButton button, HotkeyModifiers modifiers)
    {
        if (button is not (MouseButton.Middle or MouseButton.X1 or MouseButton.X2))
        {
            throw new ArgumentOutOfRangeException(nameof(button), button, "A hotkey's button is the middle or a side button.");
        }

        return new Hotkey(0, false, 0, button, modifiers);
    }
}
