using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using TranslationPortal.Clock;
using TranslationPortal.Hotkeys;
using TranslationPortal.Hotkeys.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using Xunit.Abstractions;

namespace TranslationPortal.Tests.Hotkeys.Edge;

/// <summary>
/// The real keyboard edge on whatever PC runs the checks: it starts and ends without failing, hanging, or leaving its
/// window behind, and, where the session has a desktop to inject a key into, sees the key while another window has
/// the foreground (S3).
/// </summary>
public sealed class WindowsKeyboardEdgeTests(ITestOutputHelper output)
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task It_starts_and_disposes_without_hanging_and_leaves_no_window()
    {
        var edge = new WindowsKeyboardEdge();

        Assert.True(await Finishes(() => edge.Start(_ => { })), "Start hung");
        Assert.NotEqual(IntPtr.Zero, FindMessageWindow());
        Assert.True(await Finishes(edge.Dispose), "Dispose hung");
        edge.Dispose();

        Assert.Equal(IntPtr.Zero, FindMessageWindow());
    }

    [Fact]
    public async Task Hotkeys_started_on_Windows_shuts_down_without_hanging_and_can_start_again()
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);

        for (var round = 0; round < 2; round++)
        {
            var hotkeys = HotkeysPart.StartOnWindows(new SystemClock(), settings, (_, _, _) => { });
            Assert.True(await Finishes(hotkeys.Shutdown), "Shutdown hung");
        }

        Assert.Equal(IntPtr.Zero, FindMessageWindow());
    }

    [Fact]
    public void An_injected_key_arrives_with_its_scan_code_while_another_window_has_the_foreground()
    {
        // F13: no default hotkey uses it, and no program acts on it.
        const ushort f13 = 0x64;
        var strokes = new BlockingCollection<(KeyStroke Stroke, int Thread)>();
        using var edge = new WindowsKeyboardEdge();
        edge.Start(stroke => strokes.Add((stroke, Environment.CurrentManagedThreadId)));

        if (!Environment.UserInteractive || SendScanCode(f13, up: false) == 0 || SendScanCode(f13, up: true) == 0)
        {
            output.WriteLine($"Not run: this session cannot inject a key (interactive: {Environment.UserInteractive}, error {Marshal.GetLastWin32Error()}).");
            return;
        }

        Assert.True(strokes.TryTake(out var down, Bound), "no make arrived");
        Assert.True(strokes.TryTake(out var up, Bound), "no break arrived");
        Assert.Equal(new KeyStroke(f13, false, down.Stroke.VirtualKey, true), down.Stroke);
        Assert.Equal(new KeyStroke(f13, false, up.Stroke.VirtualKey, false), up.Stroke);
        Assert.NotEqual(Environment.CurrentManagedThreadId, down.Thread);
        Assert.Equal(down.Thread, up.Thread);
    }

    /// <summary>Whether <paramref name="act"/> returns within the bound; what it throws is thrown here.</summary>
    private static async Task<bool> Finishes(Action act)
    {
        var run = Task.Run(act);
        if (await Task.WhenAny(run, Task.Delay(Bound)) != run)
        {
            return false;
        }

        await run;
        return true;
    }

    // This process's own: another process running the app's keyboard edge (a check starting the executable) has one too.
    private static IntPtr FindMessageWindow()
    {
        for (var window = FindWindowExW(new IntPtr(-3), IntPtr.Zero, WindowsKeyboardEdge.WindowClassName, null);
            window != IntPtr.Zero;
            window = FindWindowExW(new IntPtr(-3), window, WindowsKeyboardEdge.WindowClassName, null))
        {
            _ = GetWindowThreadProcessId(window, out var process);
            if (process == Environment.ProcessId)
            {
                return window;
            }
        }

        return IntPtr.Zero;
    }

    private static uint SendScanCode(ushort scanCode, bool up)
    {
        const uint keyboardInput = 1;
        const uint scanCodeFlag = 0x0008;
        const uint keyUpFlag = 0x0002;
        var input = new Input
        {
            Type = keyboardInput,
            Keyboard = new KeyboardInput { ScanCode = scanCode, Flags = scanCodeFlag | (up ? keyUpFlag : 0) },
        };
        return SendInput(1, [input], Marshal.SizeOf<Input>());
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string className, string? windowName);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public KeyboardInput Keyboard;
    }

    // Padded to the size of MOUSEINPUT, the largest member of INPUT's union.
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
        public uint Padding1;
        public uint Padding2;
    }
}
