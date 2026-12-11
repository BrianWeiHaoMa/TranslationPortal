using TranslationPortal.Clock;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Settings on a scratch folder and the Hotkeys part over the keyboard edge's stand-in on the stand-in clock, reporting
/// to a receiver that records every report.
/// </summary>
public sealed class HotkeysRig : IDisposable
{
    private readonly ScratchFolder folder = new();
    private readonly List<HotkeyReport> reports = [];

    public HotkeysRig()
    {
        Settings = SettingsStore.Open(folder.Path);
        Hotkeys = HotkeysPart.Start(Edge, Clock, Settings, Receive);
    }

    public StandInClock Clock { get; } = new();

    public StandInKeyboardEdge Edge { get; } = new();

    public SettingsStore Settings { get; }

    public HotkeysPart Hotkeys { get; }

    /// <summary>Every report so far, in the order the receiver was handed them.</summary>
    public IReadOnlyList<HotkeyReport> Reports
    {
        get
        {
            lock (reports)
            {
                return reports.ToList();
            }
        }
    }

    public static Hotkey Key(KeyboardKey key, HotkeyModifiers modifiers = HotkeyModifiers.None) =>
        Hotkey.FromScanCode(key.ScanCode, key.Extended, modifiers);

    public static Hotkey Button(MouseButton button, HotkeyModifiers modifiers = HotkeyModifiers.None) =>
        Hotkey.FromButton(button, modifiers);

    public void Assign(HotkeyAction action, Hotkey hotkey) => Assert.True(Settings.AssignHotkey(action, hotkey).IsSaved);

    /// <summary>Moves the clock on, so each stroke after it has an instant of its own.</summary>
    public Instant Tick()
    {
        Clock.Advance(TimeSpan.FromMilliseconds(10));
        return Clock.Now;
    }

    /// <summary>Moves the clock on and presses <paramref name="key"/>, returning the instant it went down at.</summary>
    public Instant Down(KeyboardKey key)
    {
        var at = Tick();
        Edge.Down(key);
        return at;
    }

    public Instant Up(KeyboardKey key)
    {
        var at = Tick();
        Edge.Up(key);
        return at;
    }

    /// <summary>Moves the clock on and presses the mouse's <paramref name="button"/>, returning the instant it went down at.</summary>
    public Instant Down(MouseButton button)
    {
        var at = Tick();
        Edge.ButtonDown(button);
        return at;
    }

    public Instant Up(MouseButton button)
    {
        var at = Tick();
        Edge.ButtonUp(button);
        return at;
    }

    public void Dispose()
    {
        Hotkeys.Shutdown();
        folder.Dispose();
    }

    private void Receive(HotkeyAction hotkey, KeyMotion motion, Instant at)
    {
        lock (reports)
        {
            reports.Add(new HotkeyReport(hotkey, motion, at));
        }
    }
}

/// <summary>One report Hotkeys handed its receiver.</summary>
public readonly record struct HotkeyReport(HotkeyAction Hotkey, KeyMotion Motion, Instant At)
{
    public static HotkeyReport Press(HotkeyAction hotkey, Instant at) => new(hotkey, KeyMotion.Press, at);

    public static HotkeyReport Release(HotkeyAction hotkey, Instant at) => new(hotkey, KeyMotion.Release, at);
}
