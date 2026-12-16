namespace TranslationPortal.Window;

/// <summary>
/// Browser shortcuts and context-menu entries disabled in the app window: refresh, print, and developer tools do nothing
/// of the browser's while <c>AreBrowserAcceleratorKeysEnabled</c> stays on so <c>Ctrl+F</c> and editing keys work (F3, S9).
/// </summary>
public sealed partial class MainWindow
{
    private static readonly HashSet<string> SuppressedContextMenuItems = new(StringComparer.Ordinal)
    {
        "reload",
        "print",
        "inspectElement",
    };

    private static void SuppressBrowserKeys(object? sender, KeyEventArgs args)
    {
        if (IsSuppressedBrowserKey(args.KeyData))
        {
            args.Handled = true;
        }
    }

    /// <summary>
    /// True for browser refresh, print, and developer-tools shortcuts that the window's browser control must ignore; keeps
    /// <c>Ctrl+F</c>, clipboard/editing keys, <c>Alt+F4</c>, AltGr combinations, and plain typing keys untouched.
    /// Kept in sync with the page-side fallback in <c>Window/Page/shell-reach.js</c>.
    /// </summary>
    internal static bool IsSuppressedBrowserKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        var modifiers = keyData & Keys.Modifiers;
        if (modifiers.HasFlag(Keys.Alt))
        {
            return false;
        }

        return key switch
        {
            Keys.F5 or Keys.BrowserRefresh or Keys.F12 => true,
            Keys.R or Keys.P => modifiers.HasFlag(Keys.Control),
            Keys.I => modifiers == (Keys.Control | Keys.Shift),
            _ => false,
        };
    }

    /// <summary>
    /// Removes browser Reload, Print, and Inspect items from a context menu list and cleans up any leading, trailing, or
    /// adjacent separators left behind. Kept free of WebView2 types so only <c>MainWindow.cs</c> names the control.
    /// </summary>
    private static void FilterContextMenuItems<TItem>(
        IList<TItem> items,
        Func<TItem, string> nameOf,
        Func<TItem, bool> isSubmenu,
        Func<TItem, bool> isSeparator,
        Func<TItem, IList<TItem>> childrenOf)
    {
        for (var index = items.Count - 1; index >= 0; index--)
        {
            var item = items[index];
            if (SuppressedContextMenuItems.Contains(nameOf(item)))
            {
                items.RemoveAt(index);
                continue;
            }

            if (isSubmenu(item))
            {
                FilterContextMenuItems(childrenOf(item), nameOf, isSubmenu, isSeparator, childrenOf);
            }
        }

        for (var index = items.Count - 1; index >= 0; index--)
        {
            if (!isSeparator(items[index]))
            {
                continue;
            }

            var atEdge = index == 0 || index == items.Count - 1;
            var adjacent = index > 0 && isSeparator(items[index - 1]);
            if (atEdge || adjacent)
            {
                items.RemoveAt(index);
            }
        }
    }
}
