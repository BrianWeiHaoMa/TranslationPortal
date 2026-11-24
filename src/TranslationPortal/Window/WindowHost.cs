using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The Window part's host, between Directions and the page (Composition Window). It keeps no copy of the state: each
/// view Directions hands it is turned into its message and queued to the window's thread, which sends it to the page if
/// one is connected; a message sent while no page listens is lost, and made good when the page says it has loaded, which
/// the host hands to Directions. The page's intents go to Directions and their answers back to the page.
/// </summary>
public sealed class WindowHost : IDirectionsListener
{
    private readonly object gate = new();
    private readonly Action<Action> toWindowThread;
    private DirectionsPart? directions;
    private bool loadedBeforeDirections;

    // Read and written on the window's thread only.
    private Action<string>? send;

    /// <param name="toWindowThread">
    /// Queues an action to the window's thread and returns at once, whatever that thread is doing: Directions calls the
    /// listener on its own thread, which must never wait for the window (a gain set late lets the user's voice through).
    /// </param>
    public WindowHost(Action<Action> toWindowThread)
    {
        ArgumentNullException.ThrowIfNull(toWindowThread);
        this.toWindowThread = toWindowThread;
    }

    /// <summary>Joins the host to Directions once it has started; a page that loaded before then is handed over now.</summary>
    public void Attach(DirectionsPart started)
    {
        ArgumentNullException.ThrowIfNull(started);
        bool loaded;
        lock (gate)
        {
            directions = started;
            loaded = loadedBeforeDirections;
            loadedBeforeDirections = false;
        }

        if (loaded)
        {
            started.HandPageLoaded();
        }
    }

    /// <summary>On the window's thread: the page can be sent messages through <paramref name="toPage"/> from now on.</summary>
    public void ConnectPage(Action<string> toPage)
    {
        ArgumentNullException.ThrowIfNull(toPage);
        send = toPage;
    }

    /// <summary>On the window's thread: no page listens any more; messages until the next connection are dropped.</summary>
    public void DisconnectPage() => send = null;

    /// <summary>On the window's thread: a message the page sent, as JSON text.</summary>
    public void Receive(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        switch (WindowMessages.Read(json))
        {
            case PageLoaded:
                PageHasLoaded();
                break;
            case PageIntent { Intent: null } malformed:
                Answer(malformed.Id, IntentAnswer.No("The page sent an intent this version cannot read."));
                break;
            case PageIntent intent:
                Ask(intent.Id, intent.Intent!);
                break;
        }
    }

    public void ViewChanged(DirectionsView view)
    {
        var text = WindowMessages.View(view);
        toWindowThread(() => send?.Invoke(text));
    }

    // Transcript entries are not shown yet, so none is acknowledged; with no engine in the app none is made.
    public void EntryChanged(TranscriptEntry entry)
    {
    }

    private void PageHasLoaded()
    {
        DirectionsPart? attached;
        lock (gate)
        {
            attached = directions;
            loadedBeforeDirections = attached is null;
        }

        attached?.HandPageLoaded();
    }

    private void Ask(long id, Intent intent)
    {
        DirectionsPart? attached;
        lock (gate)
        {
            attached = directions;
        }

        if (attached is null)
        {
            Answer(id, IntentAnswer.No("TranslationPortal is still starting."));
            return;
        }

        attached.HandIntent(intent).ContinueWith(
            answered => Answer(id, answered.Result),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private void Answer(long id, IntentAnswer answer)
    {
        var text = WindowMessages.Answer(id, answer);
        toWindowThread(() => send?.Invoke(text));
    }
}
