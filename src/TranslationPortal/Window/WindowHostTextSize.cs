using System.Text.Json.Nodes;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

public sealed partial class WindowHost
{
    private readonly WindowTextSize? textSize;

    /// <summary>
    /// The saved text size, given before the window is made so its startup layout is at that size; without it the window
    /// and the page stay at the standard size and the view carries none.
    /// </summary>
    internal WindowTextSize? TextSize
    {
        get => textSize;
        init
        {
            textSize = value;
            if (value is not null)
            {
                // A saved size: the window zooms and resizes, and the page is sent the view showing it as chosen.
                value.Changed += () => toWindowThread(OnTextSizeChanged);
            }
        }
    }

    /// <summary>On the window's thread: raised with the new factor when the saved text size changes.</summary>
    internal event Action<double>? TextSizeChanged;

    /// <summary>The factor the page is zoomed by and the window's sizes are multiplied by.</summary>
    internal double TextSizeFactor => textSize?.Current.Factor() ?? 1.0;

    private void OnTextSizeChanged()
    {
        TextSizeChanged?.Invoke(TextSizeFactor);
        SendViewAgain();
    }

    private void AddTextSize(JsonObject message)
    {
        if (textSize is not null)
        {
            message["textSize"] = textSize.Current.Percent();
        }
    }
}
