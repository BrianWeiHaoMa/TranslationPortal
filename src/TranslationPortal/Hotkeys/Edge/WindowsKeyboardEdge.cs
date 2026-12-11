using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TranslationPortal.Hotkeys.Edge;

/// <summary>
/// The keyboard and the mouse's buttons through Windows' Raw Input (S3): a message-only window on a thread of its own,
/// registered for the keyboard and the mouse with <c>RIDEV_INPUTSINK</c> so it receives every make and break and every
/// button change while another program has focus, and without <c>RIDEV_NOLEGACY</c>, so the focused program still gets
/// every key and click. Windows' hotkey registration reports no release, and Windows can remove a low-level keyboard
/// hook without notice, so neither is used (the G8, G11 entry).
/// Raw Input keeps one registration per process: the app makes one edge.
/// </summary>
public sealed class WindowsKeyboardEdge : IKeyboardEdge
{
    /// <summary>The window class of the edge's message-only window.</summary>
    public const string WindowClassName = "TranslationPortal.Hotkeys.Keyboard";

    private readonly object gate = new();
    private Thread? thread;
    private uint nativeThreadId;
    private IntPtr window;
    private RawInputInterop.WindowProcedure? procedure;
    private Action<KeyStroke>? strokes;
    private byte[] report = new byte[64];

    // One report's strokes, kept so a mouse's many movement reports allocate nothing.
    private readonly KeyStroke[] changes = new KeyStroke[RawMouseReport.MostChanges];
    private bool disposed;

    public void Start(Action<KeyStroke> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        Exception? failure = null;
        // Never disposed: the thread may still set it after Start has returned.
        var started = new ManualResetEventSlim();
        Thread running;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (thread is not null)
            {
                throw new InvalidOperationException("The keyboard edge was already started.");
            }

            this.strokes = strokes;
            running = thread = new Thread(() => Run(started, error => failure = error))
            {
                IsBackground = true,
                Name = "Hotkeys keyboard",
            };
            running.Start();
        }

        started.Wait();
        if (failure is not null)
        {
            running.Join();
            lock (gate)
            {
                thread = null;
                this.strokes = null;
            }

            throw failure;
        }
    }

    public string? KeyName(int scanCode, bool extended, int virtualKey) => KeyboardLayout.KeyName(scanCode, extended, virtualKey);

    /// <summary>Ends the registration and the thread; called once <see cref="Start"/> has returned, never from a stroke.</summary>
    public void Dispose()
    {
        Thread? running;
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            running = thread;
            if (running is not null && running.ManagedThreadId == Environment.CurrentManagedThreadId)
            {
                throw new InvalidOperationException("The keyboard edge must be disposed from outside its strokes.");
            }

            disposed = true;
            if (running is not null && !RawInputInterop.PostMessageW(window, RawInputInterop.WM_CLOSE, IntPtr.Zero, IntPtr.Zero))
            {
                // The window is already gone: end the loop directly.
                RawInputInterop.PostThreadMessageW(nativeThreadId, RawInputInterop.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            }
        }

        running?.Join();
    }

    private void Run(ManualResetEventSlim started, Action<KeyboardEdgeException> fail)
    {
        var instance = RawInputInterop.GetModuleHandleW(null);
        nativeThreadId = RawInputInterop.GetCurrentThreadId();
        procedure = WindowProcedure;
        var windowClass = new RawInputInterop.WindowClass
        {
            Size = (uint)Marshal.SizeOf<RawInputInterop.WindowClass>(),
            Procedure = Marshal.GetFunctionPointerForDelegate(procedure),
            Instance = instance,
            ClassName = WindowClassName,
        };
        if (RawInputInterop.RegisterClassExW(ref windowClass) == 0)
        {
            fail(Failure("Hotkeys could not register its keyboard window (is another open in this process?)"));
            started.Set();
            return;
        }

        try
        {
            if (Open(instance) is { } failure)
            {
                fail(failure);
                started.Set();
                return;
            }

            started.Set();
            while (RawInputInterop.GetMessageW(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                RawInputInterop.DispatchMessageW(ref message);
            }
        }
        finally
        {
            RawInputInterop.UnregisterClassW(WindowClassName, instance);
        }
    }

    /// <summary>Opens the message-only window and registers it for the keyboard and the mouse; on failure leaves neither.</summary>
    private KeyboardEdgeException? Open(IntPtr instance)
    {
        window = RawInputInterop.CreateWindowExW(0, WindowClassName, null, 0, 0, 0, 0, 0, RawInputInterop.HWND_MESSAGE, IntPtr.Zero, instance, IntPtr.Zero);
        if (window == IntPtr.Zero)
        {
            return Failure("Hotkeys could not open its keyboard window");
        }

        // Both in one call, so either both are registered or neither is.
        if (!RawInputInterop.RegisterRawInputDevices(Devices(RawInputInterop.RIDEV_INPUTSINK, window), 2, (uint)Marshal.SizeOf<RawInputInterop.RawInputDevice>()))
        {
            var failure = Failure("Hotkeys could not register for the keyboard's and the mouse's Raw Input");
            RawInputInterop.DestroyWindow(window);
            return failure;
        }

        return null;
    }

    private IntPtr WindowProcedure(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        switch (message)
        {
            case RawInputInterop.WM_INPUT:
                var read = Read(lParam);
                for (var index = 0; index < read; index++)
                {
                    strokes?.Invoke(changes[index]);
                }

                // Windows frees the report only through the default procedure.
                return RawInputInterop.DefWindowProcW(hwnd, message, wParam, lParam);
            case RawInputInterop.WM_CLOSE:
                // Removing names no window.
                RawInputInterop.RegisterRawInputDevices(Devices(RawInputInterop.RIDEV_REMOVE, IntPtr.Zero), 2, (uint)Marshal.SizeOf<RawInputInterop.RawInputDevice>());
                strokes = null;
                RawInputInterop.DestroyWindow(hwnd);
                return IntPtr.Zero;
            case RawInputInterop.WM_DESTROY:
                RawInputInterop.PostQuitMessage(0);
                return IntPtr.Zero;
            default:
                return RawInputInterop.DefWindowProcW(hwnd, message, wParam, lParam);
        }
    }

    /// <summary>Reads the report into <see cref="changes"/>: a key's stroke, or a mouse's button changes; returns how many.</summary>
    private int Read(IntPtr rawInput)
    {
        var headerSize = (uint)RawKeyboardReport.HeaderSize;
        uint size = 0;
        if (RawInputInterop.GetRawInputData(rawInput, RawInputInterop.RID_INPUT, null, ref size, headerSize) != 0 || size == 0)
        {
            return 0;
        }

        if (report.Length < size)
        {
            report = new byte[size];
        }

        // A report Windows could not hand over names no key or button the edge can act on: it is dropped.
        var read = RawInputInterop.GetRawInputData(rawInput, RawInputInterop.RID_INPUT, report, ref size, headerSize);
        if (read == uint.MaxValue)
        {
            return 0;
        }

        var bytes = report.AsSpan(0, (int)read);
        if (RawKeyboardReport.TryRead(bytes, out var stroke))
        {
            changes[0] = stroke;
            return 1;
        }

        return RawMouseReport.Read(bytes, changes);
    }

    private static RawInputInterop.RawInputDevice[] Devices(uint flags, IntPtr target) =>
    [
        new() { UsagePage = RawInputInterop.GenericDesktopPage, Usage = RawInputInterop.KeyboardUsage, Flags = flags, Target = target },
        new() { UsagePage = RawInputInterop.GenericDesktopPage, Usage = RawInputInterop.MouseUsage, Flags = flags, Target = target },
    ];

    private static KeyboardEdgeException Failure(string what) =>
        new($"{what}: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
}
