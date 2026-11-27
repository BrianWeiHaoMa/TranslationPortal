using System.Runtime.InteropServices;

namespace TranslationPortal.Hotkeys.Edge;

/// <summary>The names the keyboard layout of the calling thread gives its keys (winuser.h <c>GetKeyNameTextW</c>).</summary>
internal static class KeyboardLayout
{
    private const uint MAPVK_VK_TO_VSC_EX = 4;

    // Pause is the one key sent with the E1 prefix (E1 1D 45); layouts name it by 45.
    private const int PauseScanCode = 0x45;

    public static string? KeyName(int scanCode, bool extended, int virtualKey)
    {
        if (scanCode == 0)
        {
            // The layout's scan code for the virtual key, with E0 or E1 in the high byte for a prefixed key.
            var mapped = MapVirtualKeyW((uint)virtualKey, MAPVK_VK_TO_VSC_EX);
            if (mapped == 0)
            {
                return null;
            }

            var prefix = mapped & 0xFF00;
            scanCode = prefix == 0xE100 ? PauseScanCode : (int)(mapped & 0xFF);
            extended = prefix == 0xE000;
        }

        var name = Name(scanCode, extended);
        // Layouts name the extended keys they know apart from their unextended twins (Right Ctrl, Num Enter, Up); one
        // named the same as its twin, such as a media key's E0 30 named B, has no name of its own.
        return extended && name is not null && name == Name(scanCode, false) ? null : name;
    }

    private static string? Name(int scanCode, bool extended)
    {
        // The keystroke message's lParam: the scan code in bits 16 to 23, the extended-key flag in bit 24.
        var lParam = (scanCode << 16) | (extended ? 1 << 24 : 0);
        var buffer = new char[64];
        var length = GetKeyNameTextW(lParam, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetKeyNameTextW(int lParam, [Out] char[] buffer, int size);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKeyW(uint code, uint mapType);
}
