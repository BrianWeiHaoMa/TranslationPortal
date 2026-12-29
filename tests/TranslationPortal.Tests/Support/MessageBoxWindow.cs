using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// A message box another process shows, read and answered through the box's own window: no key or click is made that
/// could land in another window, and nothing here brings the box forward.
/// </summary>
internal sealed class MessageBoxWindow
{
    public const int Yes = 6;
    public const int No = 7;

    private const int WordsId = 0xFFFF;
    private const int ExtendedStyle = -20;
    private const long TopmostStyle = 0x8;
    private const uint Previous = 3;
    private const uint GetText = 0x000D;
    private const uint KeyDown = 0x0100;
    private const uint Command = 0x0111;
    private const uint GetDefaultButton = 0x0400;
    private const uint AbortIfHung = 0x2;
    private const int EnterKey = 0x0D;

    private readonly IntPtr window;

    private MessageBoxWindow(IntPtr window) => this.window = window;

    /// <summary>The words the box shows.</summary>
    public string Words
    {
        get
        {
            var words = new StringBuilder(2048);
            Assert.NotEqual(IntPtr.Zero, SendMessageTimeout(
                GetDlgItem(window, WordsId), GetText, words.Capacity, words, AbortIfHung, (uint)EventWait.Limit.TotalMilliseconds, out _));
            return words.ToString();
        }
    }

    /// <summary>The box's own window is topmost, whatever the window that owns it says.</summary>
    public bool IsTopmost => IsTopmostWindow(window);

    /// <summary>How many visible windows that are not topmost, as the installer's is not, lie above the box.</summary>
    public int OrdinaryWindowsAbove
    {
        get
        {
            var count = 0;
            for (var above = GetWindow(window, Previous); above != IntPtr.Zero; above = GetWindow(above, Previous))
            {
                count += IsWindowVisible(above) && !IsTopmostWindow(above) ? 1 : 0;
            }

            return count;
        }
    }

    /// <summary>The button Enter chooses, by its number.</summary>
    public int DefaultButton
    {
        get
        {
            Assert.NotEqual(IntPtr.Zero, SendMessageTimeout(
                window, GetDefaultButton, 0, null, AbortIfHung, (uint)EventWait.Limit.TotalMilliseconds, out var answer));
            return (int)(answer & 0xFFFF);
        }
    }

    /// <summary>Waits for the visible message box of <paramref name="process"/>, which must not end instead.</summary>
    public static MessageBoxWindow ShownBy(Process process)
    {
        var shown = IntPtr.Zero;
        Assert.True(
            SpinWait.SpinUntil(() => (shown = VisibleBoxOf(process.Id)) != IntPtr.Zero || process.HasExited, EventWait.Limit),
            "No message box was shown.");
        Assert.True(shown != IntPtr.Zero, "The process ended without showing a message box.");
        return new MessageBoxWindow(shown);
    }

    /// <summary>Chooses <paramref name="button"/>, and waits for the box to close.</summary>
    public void Choose(int button) => PostAndClose(Command, button, GetDlgItem(window, button));

    /// <summary>Gives the box an Enter, as one a person was already pressing reaches it, and waits for it to close.</summary>
    public void PressEnter() => PostAndClose(KeyDown, EnterKey, 1);

    private void PostAndClose(uint message, IntPtr first, IntPtr second)
    {
        Assert.True(PostMessage(window, message, first, second), "The message box took no message.");
        Assert.True(SpinWait.SpinUntil(() => !IsWindow(window), EventWait.Limit), "The message box did not close.");
    }

    private static IntPtr VisibleBoxOf(int processId)
    {
        var found = IntPtr.Zero;
        // Every message box is a window of the system's dialog class.
        for (var box = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "#32770", null); box != IntPtr.Zero && found == IntPtr.Zero;
            box = FindWindowEx(IntPtr.Zero, box, "#32770", null))
        {
            _ = GetWindowThreadProcessId(box, out var owner);
            found = owner == processId && IsWindowVisible(box) ? box : IntPtr.Zero;
        }

        return found;
    }

    private static bool IsTopmostWindow(IntPtr window) => (GetWindowLongPtr(window, ExtendedStyle) & TopmostStyle) != 0;

    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern long GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr window, uint relation);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDlgItem(IntPtr dialog, int id);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr first, IntPtr second);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr window, uint message, IntPtr first, StringBuilder? second, uint flags, uint milliseconds, out nint answer);
}
