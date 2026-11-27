using TranslationPortal.Clock;
using TranslationPortal.Hotkeys.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Hotkeys;

/// <summary>Where Hotkeys reports: shaped as Directions' key intake. It must return at once and call back into neither Hotkeys nor Settings.</summary>
public delegate void HotkeyReceiver(HotkeyAction hotkey, KeyMotion motion, Instant at);

/// <summary>
/// The Hotkeys part (Composition Hotkeys): owns the keyboard registration and reports to its receiver one press when
/// an assigned hotkey becomes held and one release when any of its keys is let go, each with its instant on the one
/// clock (R7), whichever program has keyboard focus (G11). The assignments are those of the settings document current
/// at the start and of each one saved after. Asked to assign a hotkey, it reports the next combination pressed instead.
/// </summary>
public sealed class HotkeysPart
{
    // Serializes the keyboard's strokes with saved documents and asks, so each report's instant is read, and the report
    // handed over, in the order they happened.
    private readonly object gate = new();
    private readonly HeldHotkeys keys = new();
    private readonly IKeyboardEdge edge;
    private readonly IClock clock;
    private readonly HotkeyReceiver receiver;
    private IDisposable? subscription;
    private TaskCompletionSource<Hotkey>? ask;
    private CancellationTokenRegistration askCancellation;
    private bool shutDown;

    private HotkeysPart(IKeyboardEdge edge, IClock clock, HotkeyReceiver receiver)
    {
        this.edge = edge;
        this.clock = clock;
        this.receiver = receiver;
    }

    /// <summary>Starts Hotkeys on the keyboard through Windows' Raw Input. The registration ends at <see cref="Shutdown"/>.</summary>
    public static HotkeysPart StartOnWindows(IClock clock, SettingsStore settings, HotkeyReceiver receiver) =>
        Start(new WindowsKeyboardEdge(), clock, settings, receiver);

    /// <summary>
    /// Starts Hotkeys on <paramref name="edge"/>, which it then owns, reading every instant from <paramref name="clock"/>
    /// and taking its assignments from <paramref name="settings"/>.
    /// </summary>
    public static HotkeysPart Start(IKeyboardEdge edge, IClock clock, SettingsStore settings, HotkeyReceiver receiver)
    {
        ArgumentNullException.ThrowIfNull(edge);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(receiver);
        var part = new HotkeysPart(edge, clock, receiver);
        try
        {
            part.subscription = settings.Subscribe(part.OnDocument);
            edge.Start(part.OnStroke);
            return part;
        }
        catch
        {
            part.Shutdown();
            throw;
        }
    }

    /// <summary>The words for <paramref name="hotkey"/>, as the user's keyboard names its modifiers and key. Callable from any thread.</summary>
    public string Say(Hotkey hotkey) => HotkeyWords.Say(hotkey, edge);

    /// <summary>
    /// Reports the next combination pressed, instead of acting on it: a hotkey held now is released first, and the
    /// keys of the combination start nothing until pressed again. A later ask, a cancellation, or the shutdown cancels
    /// the task. Its continuations never run on the keyboard's thread.
    /// </summary>
    public Task<Hotkey> AskForCombination(CancellationToken cancel)
    {
        var asked = new TaskCompletionSource<Hotkey>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            if (shutDown || cancel.IsCancellationRequested)
            {
                asked.SetCanceled(cancel.IsCancellationRequested ? cancel : CancellationToken.None);
                return asked.Task;
            }

            EndAsk();
            var at = clock.Now;
            keys.BeginAsking((hotkey, motion) => receiver(hotkey, motion, at));
            ask = asked;
        }

        // Outside the lock: a token already cancelled runs the callback at once, which takes the lock.
        var registration = cancel.Register(() => Withdraw(asked));
        lock (gate)
        {
            if (ask == asked)
            {
                askCancellation = registration;
                return asked.Task;
            }
        }

        registration.Dispose();
        return asked.Task;
    }

    /// <summary>
    /// Releases every hotkey held, so no hold stays open, then ends the keyboard registration and its thread and stops
    /// following Settings: nothing more is reported, and a pending ask is cancelled. Never called from the receiver; a
    /// second call does nothing.
    /// </summary>
    public void Shutdown()
    {
        lock (gate)
        {
            if (shutDown)
            {
                return;
            }

            EndAsk();
            var at = clock.Now;
            keys.ReleaseAll((hotkey, motion) => receiver(hotkey, motion, at));
            shutDown = true;
        }

        subscription?.Dispose();
        // Outside the lock: disposing waits for a stroke in progress, which takes it.
        edge.Dispose();
    }

    private void OnStroke(KeyStroke stroke)
    {
        lock (gate)
        {
            if (shutDown)
            {
                return;
            }

            // Read as the stroke arrives, on the keyboard's own thread (R7).
            var at = clock.Now;
            if (keys.Take(stroke, (hotkey, motion) => receiver(hotkey, motion, at)) is { } combination)
            {
                var asked = ask!;
                ask = null;
                askCancellation.Unregister();
                askCancellation = default;
                asked.SetResult(combination);
            }
        }
    }

    private void OnDocument(SettingsDocument document)
    {
        lock (gate)
        {
            if (shutDown)
            {
                return;
            }

            var at = clock.Now;
            keys.Assign(document.Hotkeys, (hotkey, motion) => receiver(hotkey, motion, at));
        }
    }

    private void Withdraw(TaskCompletionSource<Hotkey> asked)
    {
        lock (gate)
        {
            if (ask == asked)
            {
                EndAsk();
            }
        }
    }

    /// <summary>Cancels the pending ask, if any, and lets hotkeys act again. Called under the lock.</summary>
    private void EndAsk()
    {
        if (ask is null)
        {
            return;
        }

        ask.SetCanceled();
        ask = null;
        // Not disposed: Dispose waits for a callback in progress, which may be waiting for this lock.
        askCancellation.Unregister();
        askCancellation = default;
        keys.EndAsking();
    }
}
