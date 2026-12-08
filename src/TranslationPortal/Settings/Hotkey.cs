namespace TranslationPortal.Settings;

public enum HotkeyAction
{
    PushToTalk,
    PassThrough,
    Off,
    Cancel,
    Incoming,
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
/// One key, by scan code and extended-key flag, or by virtual-key code when the keyboard gave no scan code,
/// with a set of modifiers. Equality is this identity, so the order modifiers were given in never matters.
/// </summary>
public readonly record struct Hotkey
{
    internal const string TranslateOnOffLabel = "Translate on/off";

    public const HotkeyModifiers AllModifiers = HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win;

    private Hotkey(int scanCode, bool extended, int virtualKey, HotkeyModifiers modifiers)
    {
        if ((modifiers & ~AllModifiers) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(modifiers), modifiers, "Only Ctrl, Alt, Shift, and Win are modifiers.");
        }

        ScanCode = scanCode;
        Extended = extended;
        VirtualKey = virtualKey;
        Modifiers = modifiers;
    }

    /// <summary>The key's scan code, or 0 when it is identified by its virtual-key code.</summary>
    public int ScanCode { get; }

    public bool Extended { get; }

    /// <summary>The key's virtual-key code when the keyboard gave no scan code; otherwise 0.</summary>
    public int VirtualKey { get; }

    public HotkeyModifiers Modifiers { get; }

    public bool HasScanCode => ScanCode != 0;

    /// <summary>False only for <c>default(Hotkey)</c>, which names no key.</summary>
    public bool NamesAKey => HasScanCode || VirtualKey != 0;

    public static Hotkey FromScanCode(int scanCode, bool extended, HotkeyModifiers modifiers)
    {
        if (scanCode is < 1 or > 0xFF)
        {
            throw new ArgumentOutOfRangeException(nameof(scanCode), scanCode, "A scan code is from 1 to 255.");
        }

        return new Hotkey(scanCode, extended, 0, modifiers);
    }

    public static Hotkey FromVirtualKey(int virtualKey, HotkeyModifiers modifiers)
    {
        if (virtualKey is < 1 or > 0xFE)
        {
            throw new ArgumentOutOfRangeException(nameof(virtualKey), virtualKey, "A virtual-key code is from 1 to 254.");
        }

        return new Hotkey(0, false, virtualKey, modifiers);
    }
}
