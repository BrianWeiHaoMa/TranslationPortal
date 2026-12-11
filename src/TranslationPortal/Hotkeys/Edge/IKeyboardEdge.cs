using TranslationPortal.Settings;

namespace TranslationPortal.Hotkeys.Edge;

/// <summary>
/// One key going down or up, as the keyboard reported it: its scan code and extended-key flag, or, when the keyboard
/// gave no scan code, its virtual-key code alone. A key held down repeats its down. Or one of the mouse's middle and
/// side buttons going down or up, with no key code: the left and right buttons are never reported.
/// </summary>
/// <param name="ScanCode">The scan code, from 1 to 255, or 0 when the keyboard gave none.</param>
/// <param name="Extended">The extended-key flag (the E0 prefix); false when there is no scan code.</param>
/// <param name="VirtualKey">The virtual-key code the keyboard reported, from 1 to 254, or 0.</param>
/// <param name="IsDown">True for a make (down or a repeat), false for a break (up).</param>
/// <param name="Button">The mouse button, or <see cref="MouseButton.None"/> for a key.</param>
public readonly record struct KeyStroke(int ScanCode, bool Extended, int VirtualKey, bool IsDown, MouseButton Button = MouseButton.None)
{
    public static KeyStroke OfButton(MouseButton button, bool isDown) => new(0, false, 0, isDown, button);
}

/// <summary>
/// Hotkeys' Windows edge (R8): the keyboard and the mouse's middle and side buttons, seen whichever program has focus,
/// without taking any key or button from it. Only Hotkeys names it; the app's edge is Windows' Raw Input, a check's a
/// stand-in.
/// </summary>
public interface IKeyboardEdge : IDisposable
{
    /// <summary>
    /// Starts handing every key's make and break, and every middle or side button's change to down and to up, to
    /// <paramref name="strokes"/>, one at a time, in the order they were reported, on a thread of the edge's own that does
    /// nothing else, so the receiver can read each stroke's instant as it arrives. Nothing else the mouse reports (its
    /// movement, its wheel, its left and right buttons) is handed over. Called once. Throws
    /// <see cref="KeyboardEdgeException"/> when the keyboard or the mouse cannot be registered.
    /// </summary>
    void Start(Action<KeyStroke> strokes);

    /// <summary>
    /// The name the user's keyboard layout gives the key with <paramref name="scanCode"/> and <paramref name="extended"/>,
    /// or, when <paramref name="scanCode"/> is 0, the key with <paramref name="virtualKey"/>; null when the layout names
    /// none. Callable from any thread, before <see cref="Start"/> and after disposal.
    /// </summary>
    string? KeyName(int scanCode, bool extended, int virtualKey);

    // Dispose: ends the registration and the thread, returning once a stroke being handed over has returned; nothing
    // is handed over after. Never called from inside the strokes callback.
}

/// <summary>The keyboard could not be registered, or its thread failed.</summary>
public sealed class KeyboardEdgeException(string message) : Exception(message);
