using System.Threading.Channels;
using TranslationPortal.Clock;
using TranslationPortal.Hotkeys.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Hotkeys;

/// <summary>Where Hotkeys reports: shaped as Directions' key intake. It must return at once and call back into neither Hotkeys nor Settings.</summary>
public delegate void HotkeyReceiver(HotkeyAction hotkey, KeyMotion motion, Instant at);

/// <summary>
/// The Hotkeys part (Composition Hotkeys): owns the keyboard and mouse registration and reports to its receiver one press
/// when an assigned hotkey becomes held and one release when any of its keys or its button is let go, each with its
/// instant on the one clock (R7), whichever program has keyboard focus (G11). The assignments are those of the settings
/// document current at the start and of each one saved after. Asked to assign a hotkey, it reports each combination
/// pressed instead, until the ask ends.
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
    private ChannelWriter<Hotkey>? ask;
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
    /// Reports each combination pressed, in the order pressed, instead of acting on it, until <paramref name="cancel"/>
    /// is cancelled, a later ask begins, or the shutdown: then the reader completes and hotkeys act again. A hotkey held
    /// now is released first, and keys down when the ask ends start nothing until pressed again. Every combination is
    /// reported, Escape's included: what to make of one is the asker's. The reader's continuations never run on the
    /// keyboard's thread.
    /// </summary>
    public ChannelReader<Hotkey> AskForCombinations(CancellationToken cancel)
    {
        // Kept asking across combinations, so one the asker declines is followed by the next with no hotkey acting between.
        var asked = Channel.CreateUnbounded<Hotkey>(new UnboundedChannelOptions { SingleWriter = true });
        lock (gate)
        {
            if (shutDown || cancel.IsCancellationRequested)
            {
                asked.Writer.Complete();
                return asked.Reader;
            }

            EndAsk();
            var at = clock.Now;
            keys.BeginAsking((hotkey, motion) => receiver(hotkey, motion, at));
            ask = asked.Writer;
        }

        // Outside the lock: a token already cancelled runs the callback at once, which takes the lock.
        var registration = cancel.Register(() => Withdraw(asked.Writer));
        lock (gate)
        {
            if (ask == asked.Writer)
            {
                askCancellation = registration;
                return asked.Reader;
            }
        }

        registration.Dispose();
        return asked.Reader;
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
                // Unbounded, so this never waits on the keyboard's thread.
                ask!.TryWrite(combination);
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

    private void Withdraw(ChannelWriter<Hotkey> asked)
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

        ask.TryComplete();
        ask = null;
        // Not disposed: Dispose waits for a callback in progress, which may be waiting for this lock.
        askCancellation.Unregister();
        askCancellation = default;
        keys.EndAsking();
    }
}
