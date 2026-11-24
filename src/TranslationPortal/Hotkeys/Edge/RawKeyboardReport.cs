using System.Buffers.Binary;

namespace TranslationPortal.Hotkeys.Edge;

/// <summary>
/// Reads one Raw Input report (RAWINPUT: RAWINPUTHEADER, then RAWKEYBOARD) as the key stroke it describes.
/// </summary>
public static class RawKeyboardReport
{
    private const uint KeyboardType = 1; // RIM_TYPEKEYBOARD
    private const ushort BreakFlag = 0x01; // RI_KEY_BREAK
    private const ushort E0Flag = 0x02; // RI_KEY_E0
    private const ushort E1Flag = 0x04; // RI_KEY_E1
    private const ushort NoKey = 0xFF; // KEYBOARD_OVERRUN_MAKE_CODE, and the virtual key of a report naming no key

    /// <summary>The size of RAWINPUTHEADER: two 32-bit fields and two pointer-sized ones.</summary>
    public static int HeaderSize { get; } = 8 + (2 * IntPtr.Size);

    /// <summary>
    /// The stroke <paramref name="rawInput"/> reports; false for a report from another kind of device or one naming no
    /// key, such as the shift Windows adds around some keys or the keyboard's overrun.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> rawInput, out KeyStroke stroke)
    {
        stroke = default;
        if (rawInput.Length < HeaderSize + 8 || BinaryPrimitives.ReadUInt32LittleEndian(rawInput) != KeyboardType)
        {
            return false;
        }

        var keyboard = rawInput[HeaderSize..];
        var makeCode = BinaryPrimitives.ReadUInt16LittleEndian(keyboard);
        var flags = BinaryPrimitives.ReadUInt16LittleEndian(keyboard[2..]);
        var virtualKey = BinaryPrimitives.ReadUInt16LittleEndian(keyboard[6..]);
        if (makeCode == NoKey || virtualKey == NoKey)
        {
            return false;
        }

        var isDown = (flags & BreakFlag) == 0;
        // Pause sends E1 1D 45, whose 1D is Ctrl's code: it is told apart by its virtual key alone.
        if ((flags & E1Flag) != 0 || makeCode is 0 or > 0xFF)
        {
            stroke = new KeyStroke(0, false, virtualKey, isDown);
            return virtualKey != 0;
        }

        stroke = new KeyStroke(makeCode, (flags & E0Flag) != 0, virtualKey, isDown);
        return true;
    }
}
