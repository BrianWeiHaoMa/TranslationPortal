using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The Window part's host, between Directions and the page (Composition Window). It keeps no copy of the state or the
/// transcript: each view and entry Directions hands it is turned into its message and queued to the window's thread,
/// which sends it to the page if one listens; a message sent while no page listens is lost, and made good when the page
/// says it has loaded, which the host hands to Directions, which sends everything again. The host directs saved
/// changes to SettingsIntents and other intents and acknowledgments to Directions. Pending meter readings coalesce.
/// </summary>
public sealed class WindowHost : IDirectionsListener
{
    private readonly object gate = new();
    private readonly Action<Action> toWindowThread;
    private DirectionsPart? directions;
    private SettingsIntents? saving;
    private long? loadedBeforeDirections;

    // Directions owns the slot reference. The window only takes the reading inside a queued slot.
    private long meterRevision;
    private PendingLevel? pendingLevel;

    // Read and written on the window's thread only. After the page's process failed, a page connected still gets nothing
    // until it says it has loaded: until then it is the failed page or one loading, which would only lose it.
    private Action<string>? send;
    private bool awaitingLoad;
    private long pageGeneration;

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
    internal void Attach(DirectionsPart started, SettingsIntents settingsIntents)
    {
        ArgumentNullException.ThrowIfNull(started);
        lock (gate)
        {
            directions = started;
            saving = settingsIntents;
            if (loadedBeforeDirections is { } generation)
            {
                started.HandPageLoaded(generation);
                loadedBeforeDirections = null;
            }
        }
    }

    /// <summary>On the window's thread: the page can be sent messages through <paramref name="toPage"/> from now on.</summary>
    public void ConnectPage(Action<string> toPage)
    {
        ArgumentNullException.ThrowIfNull(toPage);
        send = toPage;
    }

    /// <summary>On the window's thread: no page listens any more; messages until the next connection are dropped.</summary>
    public void DisconnectPage()
    {
        send = null;
        PageUnavailable();
    }

    /// <summary>
    /// On the window's thread: the page's process failed, and what the page showed is lost (G18). The host asks for the
    /// page again through <paramref name="loadAgain"/> and sends nothing until the page says it has loaded; Directions
    /// then sends the state and every entry again.
    /// </summary>
    public void PageFailed(Action loadAgain)
    {
        ArgumentNullException.ThrowIfNull(loadAgain);
        awaitingLoad = true;
        PageUnavailable();
        loadAgain();
    }

    /// <summary>On the window's thread: a message the page sent, as JSON text.</summary>
    public void Receive(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        switch (WindowMessages.Read(json))
        {
            case PageLoaded:
                awaitingLoad = false;
                pageGeneration++;
                PageHasLoaded();
                break;
            case PageMicrophoneChooser chooser when !awaitingLoad && send is not null:
                Attached()?.HandMicrophoneChooser(chooser.Visit);
                break;
            case PageAcknowledged acknowledged:
                Attached()?.HandAcknowledgment(acknowledged.Number, acknowledged.Revision);
                break;
            case PageIntent { Intent: null } malformed:
                Answer(malformed.Id, IntentAnswer.No("The page sent an intent this version cannot read."), pageGeneration);
                break;
            case PageIntent intent:
                Ask(intent.Id, intent.Intent!);
                break;
        }
    }

    public void ViewChanged(DirectionsView view)
    {
        if (meterRevision != view.MicrophoneMeter.Revision)
        {
            meterRevision = view.MicrophoneMeter.Revision;
            pendingLevel?.Take();
            pendingLevel = null;
        }

        ToPage(WindowMessages.View(view));
    }

    public void EntryChanged(TranscriptEntry entry) => ToPage(WindowMessages.Entry(entry));

    public void MicrophoneLevelChanged(MicrophoneMeterLevel level)
    {
        if (pendingLevel?.Replace(level) == true)
        {
            return;
        }

        // Each slot follows its view on the window's queue. A new revision can't reuse an earlier slot.
        var delivery = new PendingLevel(level);
        pendingLevel = delivery;
        toWindowThread(() => DeliverLevel(delivery));
    }

    private void DeliverLevel(PendingLevel delivery)
    {
        if (delivery.Take() is { } level && !awaitingLoad && level.PageGeneration == pageGeneration)
        {
            send?.Invoke(WindowMessages.MicrophoneLevel(level));
        }
    }

    private void PageHasLoaded()
    {
        lock (gate)
        {
            if (directions is null)
            {
                loadedBeforeDirections = pageGeneration;
            }
            else
            {
                directions.HandPageLoaded(pageGeneration);
            }
        }
    }

    private void PageUnavailable()
    {
        pageGeneration++;
        lock (gate)
        {
            loadedBeforeDirections = null;
            directions?.HandPageUnavailable(pageGeneration);
        }
    }

    private void Ask(long id, Intent intent)
    {
        DirectionsPart? attached;
        SettingsIntents? settingsIntents;
        var generation = pageGeneration;
        lock (gate)
        {
            attached = directions;
            settingsIntents = saving;
        }

        if (attached is null)
        {
            Answer(id, IntentAnswer.No("TranslationPortal is still starting."), generation);
            return;
        }

        var pending = settingsIntents?.TryQueue(intent) ?? attached.HandIntent(intent);
        pending.ContinueWith(
            answered => Answer(id, ReadAnswer(answered), generation),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static IntentAnswer ReadAnswer(Task<IntentAnswer> answered)
    {
        if (answered.IsCompletedSuccessfully)
        {
            return answered.Result;
        }

        _ = answered.Exception;
        return IntentAnswer.No("TranslationPortal could not complete the request.");
    }

    private void Answer(long id, IntentAnswer answer, long generation) => toWindowThread(() =>
    {
        // Intent IDs start over when the document reloads.
        if (!awaitingLoad && generation == pageGeneration)
        {
            send?.Invoke(WindowMessages.Answer(id, answer));
        }
    });

    private void ToPage(string text) => toWindowThread(() =>
    {
        if (!awaitingLoad)
        {
            send?.Invoke(text);
        }
    });

    private DirectionsPart? Attached()
    {
        lock (gate)
        {
            return directions;
        }
    }

    private sealed class PendingLevel(MicrophoneMeterLevel level)
    {
        private MicrophoneMeterLevel? latest = level;

        public bool Replace(MicrophoneMeterLevel newer)
        {
            var previous = Volatile.Read(ref latest);
            // A drained slot has no more queued callback; a different page needs its own slot behind the replay.
            return previous is not null && previous.PageGeneration == newer.PageGeneration
                && ReferenceEquals(Interlocked.CompareExchange(ref latest, newer, previous), previous);
        }

        public MicrophoneMeterLevel? Take() => Interlocked.Exchange(ref latest, null);
    }
}
