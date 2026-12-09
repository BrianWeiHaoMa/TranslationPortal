namespace TranslationPortal.Settings;

/// <summary>
/// How large the interface is drawn, as a percent of its standard size: the window zooms its page by this much and grows
/// its minimum and startup sizes to match, so the page never has less room than at the standard size.
/// </summary>
public enum TextSize
{
    Standard = 100,
    Larger = 125,
    Largest = 150,
}

public static class TextSizes
{
    /// <summary>The percent saved in <c>settings.json</c> and exports, and said on the page.</summary>
    public static int Percent(this TextSize size) =>
        Enum.IsDefined(size) ? (int)size : throw new ArgumentOutOfRangeException(nameof(size), size, "Not a known text size.");

    /// <summary>The factor the page is zoomed by and the window's sizes are multiplied by.</summary>
    public static double Factor(this TextSize size) => size.Percent() / 100.0;

    /// <summary>Only the three sizes offered: any other percent is no text size.</summary>
    public static bool TryParse(int percent, out TextSize size)
    {
        size = (TextSize)percent;
        if (Enum.IsDefined(size))
        {
            return true;
        }

        size = TextSize.Standard;
        return false;
    }
}
