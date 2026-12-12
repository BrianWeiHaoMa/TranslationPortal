using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>What the notification-area glyph shows: the outgoing mode's dot, Incoming's dot, and the warning mark.</summary>
internal readonly record struct TrayLook(OutgoingMode Mode, bool IncomingOn, bool Warning);

/// <summary>
/// TranslationPortal's icon in Windows' notification area: the app's glyph with a neutral dot in pass-through, a teal dot
/// while translating, a violet dot while Incoming is on, and an amber <c>!</c> while a refused switch or a direction G21
/// turned off still lacks what it needed; its tooltip names the modes and the governing profiles. Runs on the window's
/// thread. Each glyph it replaces is disposed.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    /// <summary>The most UTF-16 code units Windows' notification-area tooltip holds; <see cref="NotifyIcon.Text"/> refuses more.</summary>
    public const int TextLimit = 127;

    public const string LoadingModels = "Loading local models…";

    private static readonly Color Neutral = Color.FromArgb(0x8A, 0x91, 0x9C);
    private static readonly Color Teal = Color.FromArgb(0x14, 0xB8, 0xA6);
    private static readonly Color Violet = Color.FromArgb(0x8B, 0x5C, 0xF6);
    private static readonly Color Amber = Color.FromArgb(0xF5, 0x9E, 0x0B);
    private static readonly Color Outline = Color.FromArgb(0x1F, 0x23, 0x2B);

    private readonly NotifyIcon notifyIcon;
    private readonly Icon appIcon;
    private readonly Action leftPressed;
    private readonly Action leftClick;
    private readonly Action leftDoubleClick;
    private TrayLook look;
    private Icon shown;

    /// <param name="menu">The right-click menu.</param>
    /// <param name="leftPressed">The left button going down on the icon, before its click.</param>
    /// <param name="leftClick">A left click on the icon.</param>
    /// <param name="leftDoubleClick">A left double-click on the icon; defaults to <paramref name="leftClick"/>.</param>
    public TrayIcon(ContextMenuStrip menu, Action leftPressed, Action leftClick, Action? leftDoubleClick = null)
    {
        this.leftPressed = leftPressed;
        this.leftClick = leftClick;
        this.leftDoubleClick = leftDoubleClick ?? leftClick;
        appIcon = WindowChrome.LoadAppIcon();
        look = new TrayLook(OutgoingMode.Off, false, false);
        shown = Draw(look);
        notifyIcon = new NotifyIcon
        {
            Icon = shown,
            Text = QuitIntents.ProductTitle,
            ContextMenuStrip = menu,
            Visible = true,
        };
        notifyIcon.MouseDown += (_, e) => HandleMouseDown(e.Button);
        notifyIcon.MouseClick += (_, e) => HandleMouseClick(e.Button);
        notifyIcon.MouseDoubleClick += (_, e) => HandleMouseDoubleClick(e.Button);
    }

    internal TrayLook Look => look;

    internal Icon ShownIcon => shown;

    internal string Text => notifyIcon.Text;

    internal void HandleMouseDown(MouseButtons button)
    {
        if (button == MouseButtons.Left)
        {
            leftPressed();
        }
    }

    internal void HandleMouseClick(MouseButtons button)
    {
        if (button == MouseButtons.Left)
        {
            leftClick();
        }
    }

    internal void HandleMouseDoubleClick(MouseButtons button)
    {
        if (button == MouseButtons.Left)
        {
            leftDoubleClick();
        }
    }

    /// <summary>Shows <paramref name="view"/>: a new glyph only when its look changed, the earlier one disposed.</summary>
    public void Show(DirectionsView view)
    {
        var next = LookFor(view);
        if (next != look)
        {
            var replaced = shown;
            shown = Draw(next);
            look = next;
            notifyIcon.Icon = shown;
            replaced.Dispose();
        }

        var text = Tooltip(view);
        if (notifyIcon.Text != text)
        {
            notifyIcon.Text = text;
        }
    }

    public static TrayLook LookFor(DirectionsView view) => new(view.Mode, view.Incoming.On, HasActiveSetback(view));

    /// <summary>
    /// A refusal or a G21 loss of either direction that still stands between the user and switching again, as the main
    /// window says it (G21). A run resting in off that lacks something, with no switch tried, has none.
    /// </summary>
    public static bool HasActiveSetback(DirectionsView view) =>
        (view.Setback is { } outgoing && view.LacksFor(outgoing.Mode) != OutgoingLacks.None)
        || (view.Incoming.Setback is { } incoming && IncomingMessages.StillBlocks(incoming, view));

    /// <summary>The tooltip: the product, both modes, then the governing profiles or that the local models are loading.</summary>
    public static string Tooltip(DirectionsView view)
    {
        var head = $"{QuitIntents.ProductTitle}\nOutgoing: {ModeWords(view.Mode)} · Incoming: {(view.Incoming.On ? "On" : "Off")}";
        return Fit(head, view.LocalModelsPreparing ? LoadingModels : ProfileWords(view.Profiles));
    }

    /// <summary>
    /// <paramref name="head"/>, a line break and <paramref name="tail"/>, within <see cref="TextLimit"/> code units: only the
    /// tail is cut, ending in an ellipsis, and never between the two halves of a surrogate pair.
    /// </summary>
    public static string Fit(string head, string tail)
    {
        var whole = head + "\n" + tail;
        if (whole.Length <= TextLimit)
        {
            return whole;
        }

        // The line break and the ellipsis take one code unit each.
        return head + "\n" + Cut(tail, Math.Max(0, TextLimit - head.Length - 2)) + "…";
    }

    public void Dispose()
    {
        notifyIcon.Visible = false;
        notifyIcon.Dispose();
        shown.Dispose();
        appIcon.Dispose();
    }

    // At most `length` code units of the text, one fewer when that would end on a high surrogate.
    private static string Cut(string text, int length)
    {
        var keep = Math.Min(text.Length, length);
        if (keep > 0 && char.IsHighSurrogate(text[keep - 1]))
        {
            keep--;
        }

        return text[..keep];
    }

    private static string ModeWords(OutgoingMode mode) => mode switch
    {
        OutgoingMode.Translating => "Translating",
        OutgoingMode.PassThrough => "Pass-through",
        _ => "Off",
    };

    private static string ProfileWords(ProfilesView profiles)
    {
        var outgoing = profiles.Items.FirstOrDefault(profile => profile.Id == profiles.SelectedId)?.Name;
        var incoming = profiles.IncomingId is { } id ? profiles.Items.FirstOrDefault(profile => profile.Id == id)?.Name : null;
        if (incoming is null)
        {
            return outgoing is null ? "No profile selected" : $"Profile: {outgoing}";
        }

        return $"Profiles: {outgoing ?? "none"} · Incoming: {incoming}";
    }

    // The app's glyph at the notification area's size, its marks drawn over it, as an icon that owns its image.
    private Icon Draw(TrayLook drawn)
    {
        var size = SystemInformation.SmallIconSize;
        using var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var glyph = new Icon(appIcon, size))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.DrawIcon(glyph, new Rectangle(Point.Empty, size));
            var dot = Math.Max(5, size.Width * 7 / 16);
            if (drawn.Mode != OutgoingMode.Off)
            {
                Mark(graphics, drawn.Mode == OutgoingMode.Translating ? Teal : Neutral, size.Width - dot, size.Height - dot, dot);
            }

            if (drawn.IncomingOn)
            {
                Mark(graphics, Violet, 0, size.Height - dot, dot);
            }

            if (drawn.Warning)
            {
                Mark(graphics, Amber, size.Width - dot, 0, dot);
                using var bang = new SolidBrush(Outline);
                var stroke = Math.Max(1, dot / 5);
                var x = size.Width - dot + (dot - stroke) / 2;
                graphics.FillRectangle(bang, x, dot / 5, stroke, dot * 2 / 5);
                graphics.FillRectangle(bang, x, dot * 3 / 4 - stroke / 2, stroke, stroke);
            }
        }

        return IconOwning(bitmap);
    }

    private static void Mark(Graphics graphics, Color color, int x, int y, int diameter)
    {
        using var fill = new SolidBrush(color);
        using var edge = new Pen(Outline, 1);
        graphics.FillEllipse(fill, x, y, diameter - 1, diameter - 1);
        graphics.DrawEllipse(edge, x, y, diameter - 1, diameter - 1);
    }

    // One PNG image in an icon file: the icon owns its handle and frees it on Dispose, which an icon made from a bitmap's
    // HICON does not.
    private static Icon IconOwning(Bitmap bitmap)
    {
        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        using var file = new MemoryStream();
        using (var writer = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write((byte)(bitmap.Width >= 256 ? 0 : bitmap.Width));
            writer.Write((byte)(bitmap.Height >= 256 ? 0 : bitmap.Height));
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write((int)png.Length);
            writer.Write(22);
            png.Position = 0;
            png.CopyTo(file);
        }

        file.Position = 0;
        return new Icon(file);
    }
}
