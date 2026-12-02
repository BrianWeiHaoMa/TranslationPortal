using System.Runtime.InteropServices;

namespace TranslationPortal.Window;

/// <summary>
/// Native window chrome for <see cref="MainWindow"/>: DWM dark title-bar attribute, theme-matched startup/resize
/// background colours matching <c>page.css</c>'s <c>--bg</c> tokens (G32), and the embedded multi-size application icon.
/// </summary>
internal static class WindowChrome
{
    private const int DwmwaUseImmersiveDarkMode = 20;

    internal const string IconResourceName = "TranslationPortal.Window.TranslationPortal.ico";

    /// <summary>Matches <c>page.css</c> dark <c>--bg</c> (<c>#0f1318</c>).</summary>
    public static readonly Color DarkBackground = Color.FromArgb(0x0F, 0x13, 0x18);

    /// <summary>Matches <c>page.css</c> light <c>--bg</c> (<c>#f3f5f8</c>).</summary>
    public static readonly Color LightBackground = Color.FromArgb(0xF3, 0xF5, 0xF8);

    public static Color BackgroundColor(bool dark) => dark ? DarkBackground : LightBackground;

    /// <summary>
    /// Sets <c>DWMWA_USE_IMMERSIVE_DARK_MODE</c> (Windows 11, F2) on <paramref name="hwnd"/>. Returns <see langword="false"/>
    /// if the handle is zero or DWM is unavailable (for example, in a headless session).
    /// </summary>
    public static bool TrySetTitleBarDarkMode(nint hwnd, bool dark)
    {
        if (hwnd == 0)
        {
            return false;
        }

        var enabled = dark ? 1 : 0;
        return DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int)) == 0;
    }

    /// <summary>Loads the multi-size application icon from the assembly's embedded resources.</summary>
    public static Icon LoadAppIcon()
    {
        using var stream = typeof(WindowChrome).Assembly.GetManifestResourceStream(IconResourceName)
            ?? throw new InvalidOperationException($"Embedded icon resource '{IconResourceName}' was not found.");
        return new Icon(stream);
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
