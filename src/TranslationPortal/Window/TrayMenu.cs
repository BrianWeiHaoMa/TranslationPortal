using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>What a tray menu item does when chosen.</summary>
internal enum TrayMenuAct
{
    None,
    Open,
    Ask,
    Quit,
}

/// <summary>One line of the tray menu: a separator when <see cref="Text"/> is empty; a heading when it does nothing.</summary>
internal sealed record TrayMenuItem(string Text, TrayMenuAct Act, Intent? Intent = null, bool Checked = false, bool IsDefault = false)
{
    public IReadOnlyList<TrayMenuItem> Children { get; init; } = [];

    public static readonly TrayMenuItem Separator = new("", TrayMenuAct.None);
}

/// <summary>
/// The tray icon's right-click menu (A-20): open the window, the outgoing mode, Incoming on, the profiles governing each
/// direction as the header's chip selects them, Start with Windows as Windows' startup entry reads, and quit. Mode
/// switches go to Directions and profile selections to Settings as the page's own intents do (G16, G24, G30, R1); a
/// refused one brings the window forward to say why (G21). Built from the latest view each time it opens. Runs on the
/// window's thread.
/// </summary>
internal sealed class TrayMenu : IDisposable
{
    public const string OpenText = "Open TranslationPortal";
    public const string QuitText = "Quit TranslationPortal";
    public const string StartWithWindowsText = "Start with Windows";

    private readonly WindowHost host;
    private readonly Action bringForward;
    private readonly Font defaultFont;
    private readonly TrayRequestWatch requests;
    private DirectionsView? view;

    /// <param name="bringForward">Shows the window in front, restored from hidden or minimized (G22).</param>
    public TrayMenu(WindowHost windowHost, Action bringForward)
    {
        host = windowHost;
        this.bringForward = bringForward;
        requests = new TrayRequestWatch(bringForward);
        Strip = new ContextMenuStrip();
        defaultFont = new Font(Strip.Font, FontStyle.Bold);
        Strip.Opening += (_, _) => Fill(Strip.Items, ItemsFor(view, host.WindowsStartup?.Read()));
        Fill(Strip.Items, ItemsFor(view, startWithWindows: null));
    }

    public ContextMenuStrip Strip { get; }

    /// <summary>A view reached the window: the menu opens on it, and the latest request is judged by it.</summary>
    public void Show(DirectionsView shown)
    {
        view = shown;
        requests.Seen(shown);
    }

    /// <summary>
    /// The menu for <paramref name="shown"/> and the startup entry as <paramref name="startWithWindows"/> reads; before
    /// Directions sends a view, only opening and quitting. Start with Windows is left out where there is no entry to read.
    /// </summary>
    public static IReadOnlyList<TrayMenuItem> ItemsFor(DirectionsView? shown, WindowsStartupStatus? startWithWindows)
    {
        var open = new TrayMenuItem(OpenText, TrayMenuAct.Open, IsDefault: true);
        var quitItem = new TrayMenuItem(QuitText, TrayMenuAct.Quit);
        if (shown is null)
        {
            return [open, TrayMenuItem.Separator, quitItem];
        }

        return
        [
            open,
            TrayMenuItem.Separator,
            new TrayMenuItem("Outgoing", TrayMenuAct.None)
            {
                Children =
                [
                    ModeItem("Off", OutgoingMode.Off, shown),
                    ModeItem("Pass-through", OutgoingMode.PassThrough, shown),
                    ModeItem("Translating", OutgoingMode.Translating, shown),
                ],
            },
            new TrayMenuItem("Incoming on", TrayMenuAct.Ask, Intent.SwitchIncoming(!shown.Incoming.On), shown.Incoming.On),
            new TrayMenuItem("Profile", TrayMenuAct.None) { Children = ProfileItems(shown.Profiles) },
            TrayMenuItem.Separator,
            .. StartWithWindowsItems(startWithWindows),
            quitItem,
        ];
    }

    private static IEnumerable<TrayMenuItem> StartWithWindowsItems(WindowsStartupStatus? status)
    {
        if (status is null)
        {
            yield break;
        }

        // An entry that cannot be read is shown, not offered: the card says why.
        yield return status.State == WindowsStartupState.Unreadable
            ? new TrayMenuItem(StartWithWindowsText, TrayMenuAct.None)
            : new TrayMenuItem(StartWithWindowsText, TrayMenuAct.Ask, StartupIntents.StartWithWindows(!status.On), status.On);
        yield return TrayMenuItem.Separator;
    }

    /// <summary>Does what <paramref name="item"/> says, as a click on it would.</summary>
    public void Choose(TrayMenuItem item)
    {
        switch (item.Act)
        {
            case TrayMenuAct.Open:
                bringForward();
                break;
            case TrayMenuAct.Ask when item.Intent is not null:
                var request = requests.Asked(item.Intent, host.LatestView);
                host.AskFromTray(item.Intent, answer => requests.Answered(request, answer, host.LatestView));
                break;
            case TrayMenuAct.Quit:
                host.QuitFromTray();
                break;
        }
    }

    public void Dispose()
    {
        Strip.Dispose();
        defaultFont.Dispose();
    }

    private static TrayMenuItem ModeItem(string text, OutgoingMode mode, DirectionsView shown) =>
        new(text, TrayMenuAct.Ask, Intent.SwitchOutgoing(mode), shown.Mode == mode);

    // As the header's profile chip: one list while one profile governs both directions, and with two or more profiles an
    // Incoming list that returns to the shared profile or selects its own.
    private static IReadOnlyList<TrayMenuItem> ProfileItems(ProfilesView profiles)
    {
        if (profiles.Items.IsEmpty)
        {
            return [new TrayMenuItem("No profiles yet", TrayMenuAct.None)];
        }

        var items = new List<TrayMenuItem>
        {
            new(profiles.IncomingId is null ? "Both directions" : "Outgoing", TrayMenuAct.None),
        };
        items.AddRange(profiles.Items.Select(profile => new TrayMenuItem(
            profile.Name, TrayMenuAct.Ask, Select("select-profile", profile.Id), profile.Id == profiles.SelectedId)));
        // A separate Incoming profile can outlive the outgoing one it was chosen beside, and still be returned from.
        if (profiles.Items.Count < 2 && profiles.IncomingId is null)
        {
            return items;
        }

        items.Add(TrayMenuItem.Separator);
        items.Add(new TrayMenuItem("Incoming", TrayMenuAct.None));
        items.Add(new TrayMenuItem(
            "Same as outgoing", TrayMenuAct.Ask, new Intent("clear-incoming-profile", new Dictionary<string, string>()), profiles.IncomingId is null));
        items.AddRange(profiles.Items.Select(profile => new TrayMenuItem(
            profile.Name, TrayMenuAct.Ask, Select("select-incoming-profile", profile.Id), profile.Id == profiles.IncomingId)));
        return items;
    }

    private static Intent Select(string name, string id) => new(name, new Dictionary<string, string> { ["id"] = id });

    private void Fill(ToolStripItemCollection into, IReadOnlyList<TrayMenuItem> items)
    {
        var replaced = into.Cast<ToolStripItem>().ToList();
        into.Clear();
        foreach (var old in replaced)
        {
            old.Dispose();
        }

        foreach (var item in items)
        {
            into.Add(Render(item));
        }
    }

    private ToolStripItem Render(TrayMenuItem item)
    {
        if (item.Text.Length == 0)
        {
            return new ToolStripSeparator();
        }

        // A profile's name is the user's: an ampersand in it is shown, never taken as a keyboard mnemonic.
        var rendered = new ToolStripMenuItem(item.Text.Replace("&", "&&", StringComparison.Ordinal)) { Checked = item.Checked };
        if (item.IsDefault)
        {
            rendered.Font = defaultFont;
        }

        if (item.Children.Count > 0)
        {
            foreach (var child in item.Children)
            {
                rendered.DropDownItems.Add(Render(child));
            }
        }
        else if (item.Act == TrayMenuAct.None)
        {
            rendered.Enabled = false;
        }
        else
        {
            rendered.Click += (_, _) => Choose(item);
        }

        return rendered;
    }
}

/// <summary>
/// Follows the latest request the tray made of each direction until Directions has settled it, and brings the window
/// forward once if it was refused: at once, after its engine's or the call app's preparation, or by a need lost meanwhile
/// (G21). A request replaced by a newer one of its direction, or one whose preparation ended without a setback, is let go;
/// any other request is judged by its answer alone. Runs on the window's thread.
/// </summary>
internal sealed class TrayRequestWatch(Action bringForward)
{
    private readonly Dictionary<Watched, Pending> pending = [];
    private long requests;

    private enum Watched
    {
        Outgoing,
        Incoming,
        Answer,
    }

    /// <summary><paramref name="intent"/> is being handed on; <paramref name="latest"/> is the view last shown. Returns its number.</summary>
    public long Asked(Intent intent, DirectionsView? latest)
    {
        var watched = intent.Name switch
        {
            Intent.OutgoingModeName => Watched.Outgoing,
            Intent.IncomingModeName => Watched.Incoming,
            _ => Watched.Answer,
        };
        pending[watched] = new Pending(++requests, Occurrence(watched, latest), Answered: false);
        return requests;
    }

    /// <summary>Request <paramref name="number"/> was answered; <paramref name="latest"/> is the view last shown.</summary>
    public void Answered(long number, IntentAnswer answer, DirectionsView? latest)
    {
        if (pending.FirstOrDefault(entry => entry.Value.Number == number) is not { Value: not null } entry)
        {
            return;
        }

        if (!answer.Accepted)
        {
            Foreground(entry.Key);
            return;
        }

        pending[entry.Key] = entry.Value with { Answered = true };
        if (entry.Key == Watched.Answer)
        {
            pending.Remove(entry.Key);
        }
        else if (latest is not null)
        {
            Seen(latest);
        }
    }

    /// <summary>A view reached the window, after every view Directions published before it.</summary>
    public void Seen(DirectionsView view)
    {
        foreach (var (watched, request) in pending.ToList())
        {
            if (watched == Watched.Answer)
            {
                continue;
            }

            if (Occurrence(watched, view) > request.Occurrence)
            {
                Foreground(watched);
            }
            else if (request.Answered && !(watched == Watched.Outgoing ? view.RoutePreparing : view.Incoming.Pending))
            {
                pending.Remove(watched);
            }
        }
    }

    // Setback occurrences are numbered in the order they happen, a need lost again included, so a higher number than at
    // the request is a setback of that direction since it.
    private static long Occurrence(Watched watched, DirectionsView? view) => watched switch
    {
        Watched.Outgoing when view?.Setback is not null => view.SetbackOccurrence,
        Watched.Incoming when view?.Incoming.Setback is not null => view.Incoming.SetbackOccurrence,
        _ => 0,
    };

    private void Foreground(Watched watched)
    {
        pending.Remove(watched);
        bringForward();
    }

    private sealed record Pending(long Number, long Occurrence, bool Answered);
}
