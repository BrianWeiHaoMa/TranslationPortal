using System.Buffers.Binary;
using TranslationPortal.Hotkeys.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The keyboard edge's stand-in (R8): a check presses and lets go of keys, and each stroke is handed to Hotkeys on the
/// check's own thread before the call returns. A mouse's reports enter as Raw Input gives them, read by the real
/// <see cref="RawMouseReport"/>, so a click, a movement or the wheel reaches Hotkeys only as the app's edge hands it on.
/// </summary>
public sealed class StandInKeyboardEdge : IKeyboardEdge
{
    private Action<KeyStroke>? strokes;

    public bool Disposed { get; private set; }

    /// <summary>How many strokes, keys' and buttons', have been handed to Hotkeys.</summary>
    public int HandedOver { get; private set; }

    public void Start(Action<KeyStroke> strokes)
    {
        if (this.strokes is not null)
        {
            throw new InvalidOperationException("The edge was already started.");
        }

        this.strokes = strokes;
    }

    /// <summary>A make of <paramref name="key"/>: the first one presses it, later ones are the keyboard's auto-repeat.</summary>
    public void Down(KeyboardKey key) => Hand(key.Stroke(isDown: true));

    public void Up(KeyboardKey key) => Hand(key.Stroke(isDown: false));

    /// <summary>The key's make, <paramref name="repeats"/> auto-repeats, and its break.</summary>
    public void Tap(KeyboardKey key, int repeats = 0)
    {
        Down(key);
        for (var repeat = 0; repeat < repeats; repeat++)
        {
            Down(key);
        }

        Up(key);
    }

    /// <summary>A mouse report whose <c>usButtonFlags</c> are <paramref name="buttonFlags"/>, moving the mouse by the given amounts.</summary>
    public void Mouse(ushort buttonFlags, int lastX = 0, int lastY = 0)
    {
        Span<KeyStroke> changes = stackalloc KeyStroke[RawMouseReport.MostChanges];
        var count = RawMouseReport.Read(RawMouseReports.Report(buttonFlags, lastX, lastY), changes);
        foreach (var change in changes[..count])
        {
            Hand(change);
        }
    }

    /// <summary>The mouse's <paramref name="button"/> going down, in a report of its own.</summary>
    public void ButtonDown(MouseButton button) => Mouse(RawMouseReports.Down(button));

    public void ButtonUp(MouseButton button) => Mouse(RawMouseReports.Up(button));

    /// <summary>The names the stand-in's layout gives, by scan code and extended-key flag, or by virtual-key code with no scan code.</summary>
    public Dictionary<(int ScanCode, bool Extended, int VirtualKey), string> KeyNames { get; } = new()
    {
        [(0x1D, false, 0)] = "Strg",
        [(0x38, false, 0)] = "Alt",
        [(0x2A, false, 0)] = "Umschalt",
        [(0x42, false, 0)] = "F8",
        [(0x1C, true, 0)] = "Num Enter",
        [(0, false, 0xAF)] = "Volume Up",
    };

    public string? KeyName(int scanCode, bool extended, int virtualKey) =>
        KeyNames.GetValueOrDefault((scanCode, scanCode == 0 ? false : extended, scanCode == 0 ? virtualKey : 0));

    public void Dispose()
    {
        Disposed = true;
        strokes = null;
    }

    private void Hand(KeyStroke stroke)
    {
        // A disposed edge hands nothing over, as the real one does.
        if (strokes is { } handed)
        {
            HandedOver++;
            handed(stroke);
        }
    }
}

/// <summary>A physical key as the keyboard identifies it.</summary>
public readonly record struct KeyboardKey(int ScanCode, bool Extended, int VirtualKey)
{
    public static readonly KeyboardKey F7 = new(0x41, false, 0x76);
    public static readonly KeyboardKey F8 = new(0x42, false, 0x77);
    public static readonly KeyboardKey F9 = new(0x43, false, 0x78);
    public static readonly KeyboardKey W = new(0x11, false, 0x57);
    public static readonly KeyboardKey A = new(0x1E, false, 0x41);
    public static readonly KeyboardKey Five = new(0x06, false, 0x35);
    public static readonly KeyboardKey Space = new(0x39, false, 0x20);
    public static readonly KeyboardKey Escape = new(0x01, false, 0x1B);
    public static readonly KeyboardKey Enter = new(0x1C, false, 0x0D);
    public static readonly KeyboardKey KeypadEnter = new(0x1C, true, 0x0D);
    public static readonly KeyboardKey LeftCtrl = new(0x1D, false, 0x11);
    public static readonly KeyboardKey RightCtrl = new(0x1D, true, 0x11);
    public static readonly KeyboardKey LeftShift = new(0x2A, false, 0x10);
    public static readonly KeyboardKey RightShift = new(0x36, false, 0x10);
    public static readonly KeyboardKey LeftAlt = new(0x38, false, 0x12);

    /// <summary>A media key: Windows' layouts name it in neither form, and the stand-in's only by its virtual-key code.</summary>
    public static readonly KeyboardKey VolumeUp = new(0x30, true, 0xAF);

    /// <summary>A key the keyboard gives no scan code for, only a virtual-key code (as some remapping drivers do).</summary>
    public static KeyboardKey WithoutScanCode(int virtualKey) => new(0, false, virtualKey);

    public KeyStroke Stroke(bool isDown) => new(ScanCode, Extended, VirtualKey, isDown);
}

/// <summary>Raw Input's mouse reports (RAWINPUT: RAWINPUTHEADER, then RAWMOUSE) as winuser.h lays them out.</summary>
public static class RawMouseReports
{
    public const ushort LeftDown = 0x0001; // RI_MOUSE_LEFT_BUTTON_DOWN
    public const ushort LeftUp = 0x0002;
    public const ushort RightDown = 0x0004;
    public const ushort RightUp = 0x0008;
    public const ushort MiddleDown = 0x0010;
    public const ushort MiddleUp = 0x0020;
    public const ushort X1Down = 0x0040; // RI_MOUSE_BUTTON_4_DOWN
    public const ushort X1Up = 0x0080;
    public const ushort X2Down = 0x0100; // RI_MOUSE_BUTTON_5_DOWN
    public const ushort X2Up = 0x0200;
    public const ushort Wheel = 0x0400; // RI_MOUSE_WHEEL
    public const ushort HorizontalWheel = 0x0800; // RI_MOUSE_HWHEEL

    public static ushort Down(MouseButton button) => button switch
    {
        MouseButton.Middle => MiddleDown,
        MouseButton.X1 => X1Down,
        MouseButton.X2 => X2Down,
        _ => throw new ArgumentOutOfRangeException(nameof(button)),
    };

    public static ushort Up(MouseButton button) => (ushort)(Down(button) << 1);

    /// <summary>
    /// The report: RAWINPUTHEADER (dwType RIM_TYPEMOUSE, dwSize, hDevice, wParam), then RAWMOUSE (usFlags, padding to
    /// the union's four-byte alignment, usButtonFlags, usButtonData, ulRawButtons, lLastX, lLastY, ulExtraInformation).
    /// <paramref name="type"/> 1 makes it a keyboard's header instead.
    /// </summary>
    public static byte[] Report(ushort buttonFlags, int lastX = 0, int lastY = 0, ushort buttonData = 0, uint type = 0)
    {
        var header = RawKeyboardReport.HeaderSize;
        var report = new byte[header + 24];
        BinaryPrimitives.WriteUInt32LittleEndian(report, type);
        BinaryPrimitives.WriteUInt32LittleEndian(report.AsSpan(4), (uint)report.Length);
        var mouse = report.AsSpan(header);
        BinaryPrimitives.WriteUInt16LittleEndian(mouse[4..], buttonFlags);
        BinaryPrimitives.WriteUInt16LittleEndian(mouse[6..], buttonData);
        BinaryPrimitives.WriteInt32LittleEndian(mouse[12..], lastX);
        BinaryPrimitives.WriteInt32LittleEndian(mouse[16..], lastY);
        return report;
    }
}
