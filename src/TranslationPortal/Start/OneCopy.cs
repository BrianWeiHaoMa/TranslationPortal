namespace TranslationPortal.Start;

/// <summary>
/// One copy of TranslationPortal per Windows sign-in (G22, Approach). The place is a named mutex in the sign-in
/// session's own namespace (<c>Local\</c>), so another user signed in on the same PC runs a copy of their own; beside
/// it, a named event through which a later start asks the running copy to show its window.
/// </summary>
public sealed class OneCopy : IDisposable
{
    public const string PlaceName = @"Local\TranslationPortal.OneCopy";
    public const string ShowSignalName = @"Local\TranslationPortal.ShowWindow";

    private readonly Mutex place;
    private readonly EventWaitHandle showSignal;
    private readonly object gate = new();
    private RegisteredWaitHandle? listening;
    private bool disposed;

    private OneCopy(Mutex place, EventWaitHandle showSignal)
    {
        this.place = place;
        this.showSignal = showSignal;
    }

    /// <summary>
    /// Takes the one copy's place for this process, or returns null when a running copy holds it. Opens nothing but the
    /// mutex and the event. The place is held by the calling thread until <see cref="Dispose"/>, called on that thread.
    /// </summary>
    public static OneCopy? TryTake()
    {
        var place = new Mutex(initiallyOwned: false, PlaceName);
        bool taken;
        try
        {
            taken = place.WaitOne(TimeSpan.Zero);
        }
        catch (AbandonedMutexException)
        {
            // A copy that was killed left it: the place is free, and now this process's.
            taken = true;
        }

        if (!taken)
        {
            place.Dispose();
            return null;
        }

        return new OneCopy(place, OpenShowSignal());
    }

    /// <summary>
    /// Asks the running copy to show its window; one still starting shows it once its window is ready. The signal is
    /// only ever opened, never made, here: one made by this process would vanish with it, unseen by a copy that took
    /// the place a moment ago and has yet to open its own. Gives up after a few seconds, when no copy holds the place.
    /// </summary>
    public static void AskRunningCopyToShow()
    {
        var deadline = Environment.TickCount64 + 3_000;
        while (true)
        {
            if (EventWaitHandle.TryOpenExisting(ShowSignalName, out var signal))
            {
                using (signal)
                {
                    signal.Set();
                }

                return;
            }

            if (Environment.TickCount64 > deadline)
            {
                return;
            }

            Thread.Sleep(10);
        }
    }

    /// <summary>
    /// From now on, each time a later start asks, <paramref name="show"/> is called on a thread pool thread; an ask made
    /// before this call, while the copy was starting, is answered at once.
    /// </summary>
    public void OnShowAsked(Action show)
    {
        ArgumentNullException.ThrowIfNull(show);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            listening?.Unregister(null);
            listening = ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => show(), null, Timeout.Infinite, executeOnlyOnce: false);
        }
    }

    /// <summary>Stops answering asks, and gives up the place.</summary>
    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            if (listening is { } registered)
            {
                using var done = new ManualResetEvent(false);
                if (registered.Unregister(done))
                {
                    done.WaitOne();
                }
            }
        }

        showSignal.Dispose();
        place.ReleaseMutex();
        place.Dispose();
    }

    private static EventWaitHandle OpenShowSignal() => new(initialState: false, EventResetMode.AutoReset, ShowSignalName);
}
