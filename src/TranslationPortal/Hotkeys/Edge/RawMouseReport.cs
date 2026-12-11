using System.Buffers.Binary;
using TranslationPortal.Settings;

namespace TranslationPortal.Hotkeys.Edge;

/// <summary>
/// Reads one Raw Input report from a mouse (RAWINPUT: RAWINPUTHEADER, then RAWMOUSE) as the changes of its middle and
/// side buttons it describes (S3). Its movement, its wheels and its left and right buttons are read as nothing, and a
/// report holding only them ends here, so a mouse's many movement reports cost the edge's thread no more than this read.
/// </summary>
public static class RawMouseReport
{
    /// <summary>The most changes one report can describe: each of the three buttons going down and up.</summary>
    public const int MostChanges = 6;

    private const uint MouseType = 0; // RIM_TYPEMOUSE

    // RAWMOUSE: USHORT usFlags, then, aligned to four bytes for its ULONG ulButtons, USHORT usButtonFlags.
    private const int ButtonFlagsOffset = 4;

    // usButtonFlags, winuser.h: each button's change to down and its change to up are separate flags, and one report can
    // carry several buttons' changes.
    private static readonly (MouseButton Button, ushort Down, ushort Up)[] Buttons =
    [
        (MouseButton.Middle, 0x0010, 0x0020), // RI_MOUSE_MIDDLE_BUTTON_DOWN, _UP
        (MouseButton.X1, 0x0040, 0x0080), // RI_MOUSE_BUTTON_4_DOWN, _UP
        (MouseButton.X2, 0x0100, 0x0200), // RI_MOUSE_BUTTON_5_DOWN, _UP
    ];

    /// <summary>
    /// Writes into <paramref name="changes"/> (at least <see cref="MostChanges"/> long) each middle or side button
    /// change <paramref name="rawInput"/> reports, and returns how many; 0 for a report from another kind of device or one
    /// changing none of those buttons. The order is fixed: buttons let go first, then buttons going down, then buttons
    /// that went down and up within the report, each in the order middle, Mouse 4, Mouse 5, so a report moving from one
    /// button to another releases before it presses, and a click held in one report still ends up.
    /// </summary>
    public static int Read(ReadOnlySpan<byte> rawInput, Span<KeyStroke> changes)
    {
        var header = RawKeyboardReport.HeaderSize;
        if (rawInput.Length < header + ButtonFlagsOffset + 2 || BinaryPrimitives.ReadUInt32LittleEndian(rawInput) != MouseType)
        {
            return 0;
        }

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(rawInput[(header + ButtonFlagsOffset)..]);
        var count = 0;
        foreach (var (button, down, up) in Buttons)
        {
            if ((flags & up) != 0 && (flags & down) == 0)
            {
                changes[count++] = KeyStroke.OfButton(button, isDown: false);
            }
        }

        foreach (var (button, down, _) in Buttons)
        {
            if ((flags & down) != 0)
            {
                changes[count++] = KeyStroke.OfButton(button, isDown: true);
            }
        }

        foreach (var (button, down, up) in Buttons)
        {
            if ((flags & up) != 0 && (flags & down) != 0)
            {
                changes[count++] = KeyStroke.OfButton(button, isDown: false);
            }
        }

        return count;
    }
}
