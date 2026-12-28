using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>
/// The Window part's host, between Directions and the page (Composition Window). Directions replays the view and
/// transcript after a page loads; an export's or import's file is named through <see cref="IFileNaming"/>. The host replays safe feedback for settings and key changes independently of their
/// original intent answers, the local models' state, and the hotkeys' state, ending an assignment or an import no page is
/// left to finish. Pending meter readings coalesce.
/// </summary>
public sealed partial class WindowHost : IDirectionsListener
{
    private readonly object gate = new();
    private readonly Action<Action> toWindowThread;
    private readonly SettingsFileIntents settingsFiles;
    private DirectionsPart? directions;
    private SettingsIntents? saving;
    private CloudKeyIntents? keyChanges;
    private LocalModelIntents? modelChanges;
    private HotkeyIntents? hotkeyChanges;
    private SettingsImportIntents? imports;
    private WindowTheme? theme;
    private long? loadedBeforeDirections;

    // Directions owns the slot reference. The window only takes the reading inside a queued slot.
    private long meterRevision;
    private PendingLevel? pendingLevel;

    // Read and written on the window's thread only. After the page's process failed, a page connected still gets nothing
    // until it says it has loaded: until then it is the failed page or one loading, which would only lose it.
    private Action<string>? send;
    private DirectionsView? viewSent;
    private bool awaitingLoad;
    private long pageGeneration;
    private long? loadedGeneration;
    private readonly SaveFeedback saveFeedback = new();

    /// <param name="toWindowThread">
    /// Queues an action to the window's thread and returns at once, whatever that thread is doing: Directions calls the
    /// listener on its own thread, which must never wait for the window (a gain set late lets the user's voice through).
    /// </param>
    /// <param name="colourMode">Windows' app colour mode, which the theme follows while the user's choice is to match it (G32).</param>
    /// <param name="fileNaming">The user naming a file for an export, on the window's thread (G31).</param>
    public WindowHost(Action<Action> toWindowThread, IAppColourMode colourMode, IFileNaming fileNaming)
    {
        ArgumentNullException.ThrowIfNull(toWindowThread);
        ArgumentNullException.ThrowIfNull(colourMode);
        ArgumentNullException.ThrowIfNull(fileNaming);
        this.toWindowThread = toWindowThread;
        settingsFiles = new SettingsFileIntents(fileNaming, toWindowThread);
        ColourMode = colourMode;
        Quit = new QuitIntents(toWindowThread);
        CloseToTrayQuestion = new CloseToTrayIntents(() => Quit.QuitFromTray(SendIfLoaded));
    }

    internal IAppColourMode ColourMode { get; }

    /// <summary>What the About card opens; without it, its actions are refused.</summary>
    internal AboutIntents? About { get; init; }

    /// <summary>Readings over Japanese and Mandarin transcript text, from the engine host's file beside the app.</summary>
    internal TranscriptReadingIntents Readings { get; init; } = new(AppContext.BaseDirectory);

    /// <summary>The native title and the question a close asks while a direction is on.</summary>
    internal QuitIntents Quit { get; }

    /// <summary>On the window's thread: raised when the resolved dark/light theme changes or becomes known at attach (G32).</summary>
    internal event Action<bool>? ThemeChanged;

    /// <summary>The resolved dark-mode state, falling back to Windows' app colour mode before <see cref="Attach"/> (G32).</summary>
    internal bool IsDarkTheme
    {
        get
        {
            lock (gate)
            {
                return theme is not null ? theme.State.Dark : ColourMode.IsDark;
            }
        }
    }

    /// <summary>Joins the host to Directions once it has started; a page that loaded before then is handed over now.</summary>
    internal void Attach(
        DirectionsPart started, SettingsIntents settingsIntents, CloudKeyIntents? cloudKeyIntents, LocalModelIntents? localModelIntents,
        HotkeyIntents hotkeyIntents, WindowTheme windowTheme, SettingsImportIntents importIntents)
    {
        ArgumentNullException.ThrowIfNull(started);
        lock (gate)
        {
            directions = started;
            saving = settingsIntents;
            keyChanges = cloudKeyIntents;
            modelChanges = localModelIntents;
            hotkeyChanges = hotkeyIntents;
            imports = importIntents;
            theme = windowTheme;
            if (!windowVisible)
            {
                started.HandWindowVisible(false);
            }

            // A saved choice or a reported change of Windows' mode: native chrome and the view last sent update with the theme now in effect.
            windowTheme.Changed += () => toWindowThread(OnThemeChanged);
            // A saved document, or an assignment beginning or ending: the page is sent the state read on the window thread.
            hotkeyIntents.Changed += () => toWindowThread(SendHotkeysState);
            // An import read, answered, or ended: queued before its answer, so the page has the comparison when told.
            importIntents.Changed += () => toWindowThread(SendImportState);
            if (localModelIntents is not null)
            {
                // The page is sent the latest state, read on the window thread; a download goes on while no page listens.
                localModelIntents.Changed += () => toWindowThread(SendModelsState);
            }

            if (loadedBeforeDirections is { } generation)
            {
                started.HandPageLoaded(generation);
                loadedBeforeDirections = null;
                toWindowThread(SendKeyState);
                toWindowThread(SendModelsState);
                toWindowThread(SendHotkeysState);
                toWindowThread(SendImportState);
            }
        }

        toWindowThread(NotifyThemeChanged);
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
                Quit.PageReloaded();
                CloseToTrayQuestion.PageGone();
                pageGeneration++;
                loadedGeneration = pageGeneration;
                PageHasLoaded();
                break;
            case PageMicrophoneChooser chooser when !awaitingLoad && send is not null:
                Attached()?.HandMicrophoneChooser(chooser.Visit);
                break;
            case PageOpenMicMeter meter when !awaitingLoad && send is not null:
                Attached()?.HandOpenMicMeter(meter.Visit);
                break;
            case PageAcknowledged acknowledged:
                Attached()?.HandAcknowledgment(acknowledged.Number, acknowledged.Revision);
                break;
            case PageIntent { Intent: null } malformed when !awaitingLoad && send is not null:
                SendAnswer(malformed.Id, IntentAnswer.No("The page sent an intent this version cannot read."), pageGeneration);
                break;
            case PageIntent intent when !awaitingLoad && send is not null:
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

        // Read on the window thread, so each view carries the theme in effect when it reaches the page (the G32 entry).
        toWindowThread(() =>
        {
            var previous = viewSent;
            var previousCallApp = previous?.Incoming.CallApp;
            viewSent = view;
            Quit.ViewShown(view, SendIfLoaded);
            ShowInTray(view);
            if (previousCallApp?.RelocationSaveFailure != view.Incoming.CallApp.RelocationSaveFailure
                || (previousCallApp?.RelocationFailureOccurrence ?? 0) != view.Incoming.CallApp.RelocationFailureOccurrence)
            {
                // Send save feedback before the view so the page already holds the failure when it observes the view.
                SendSaveFeedback();
            }

            // A provider's key state goes before a view whose readiness for it moved: the page never pairs them out of order.
            foreach (var engine in keyChanges?.ReadinessMoved(previous, view) ?? [])
            {
                SendKeyState(keyChanges!, engine);
            }

            SendIfLoaded(ViewMessage(view));
            OnViewSentToLoadedPage();
        });
    }

    public void EntryChanged(TranscriptEntry entry, bool replayed) => ToPage(WindowMessages.Entry(entry, replayed));

    public void EntryWithdrawn(int number) => ToPage(TranscriptWithdrawalMessages.Withdrawn(number));

    public void TranscriptCleared(IReadOnlyList<int> removedNumbers) => ToPage(TranscriptClearMessages.Cleared(removedNumbers));

    public void ConversationEmptied(ConversationSelection selection) => ToPage(ConversationMessages.Emptied(selection));

    public void ConversationContextChanged(ConversationContext context) => ToPage(ConversationContextMessages.Context(context));

    public void ReplayChanged(ReplayState state) => ToPage(ReplayMessages.State(state));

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
        saveFeedback.PageLoaded();
        if (saveFeedback.HasRefusals || viewSent?.Incoming.CallApp.RelocationSaveFailure is not null)
        {
            SendSaveFeedback();
        }
        SendKeyState();
        // An assignment the earlier page started has no one left to finish it: every hotkey acts again.
        Hotkeys()?.StopWaiting();
        SendHotkeysState();
        // An import the earlier page showed has no comparison on screen any more: it ends unanswered.
        Imports()?.EndForPage();
        SendImportState();
        SendModelsState();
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

    /// <summary>On the window's thread: the window is closing for <paramref name="reason"/>; true holds it open to ask first.</summary>
    internal bool HoldClose(CloseReason reason) => Quit.HoldClose(reason, ListeningPageGeneration(), SendIfLoaded, StopHotkeyWaitingNow);

    private long? ListeningPageGeneration() => !awaitingLoad && send is not null && loadedGeneration == pageGeneration ? pageGeneration : null;

    private void PageUnavailable()
    {
        pageGeneration++;
        Quit.PageGone();
        CloseToTrayQuestion.PageGone();
        HotkeyIntents? hotkeys;
        SettingsImportIntents? import;
        lock (gate)
        {
            loadedBeforeDirections = null;
            directions?.HandPageUnavailable(pageGeneration);
            hotkeys = hotkeyChanges;
            import = imports;
        }

        // No page is left to finish an assignment or stop it: every hotkey acts again.
        hotkeys?.StopWaiting();
        import?.EndForPage();
    }

    private void Ask(long id, Intent intent)
    {
        DirectionsPart? attached;
        SettingsIntents? settingsIntents;
        CloudKeyIntents? keys;
        LocalModelIntents? models;
        var generation = pageGeneration;
        lock (gate)
        {
            attached = directions;
            settingsIntents = saving;
            keys = keyChanges;
            models = modelChanges;
        }

        if (AboutIntents.Handles(intent.Name))
        {
            SendAnswer(id, About?.Ask(intent) ?? AboutIntents.NotOpened, generation);
            return;
        }

        if (TranscriptReadingIntents.Handles(intent.Name))
        {
            var read = Readings.Ask(id, intent, message => toWindowThread(() => SendForPage(message, generation)), () => generation == pageGeneration);
            WhenAnswered(read, answer => SendAnswer(id, answer, generation));
            return;
        }

        if (TryAskStartup(id, intent, generation))
        {
            return;
        }

        if (CloseToTrayIntents.Handles(intent.Name))
        {
            SendAnswer(id, CloseToTrayQuestion.Answer(intent, generation, Startup, ClosesToTray), generation);
            return;
        }

        if (attached is null)
        {
            SendAnswer(id, IntentAnswer.No("TranslationPortal is still starting."), generation);
            return;
        }

        if (QuitIntents.Handles(intent.Name))
        {
            SendAnswer(id, Quit.Answer(intent, generation), generation);
            return;
        }

        if (CloudKeyIntents.Handles(intent.Name))
        {
            AskForKeyChange(id, intent, generation, keys);
            return;
        }

        if (LocalModelIntents.Handles(intent.Name))
        {
            AskForModelChange(id, intent, generation, models);
            return;
        }

        if (HotkeyIntents.Handles(intent.Name) && Hotkeys() is { } hotkeys)
        {
            var answer = intent.Name == HotkeyIntents.AssignName && !CanAssignHotkey()
                ? IntentAnswer.No("Keep the window visible and close any close prompt before assigning a hotkey.")
                : hotkeys.Ask(intent, generation);
            // The state goes first, so the page never sees the answer without the hotkey waiting and lets keys through.
            SendHotkeysState();
            SendAnswer(id, answer, generation);
            return;
        }

        if (SettingsFileIntents.Handles(intent.Name) && settingsIntents is not null && Imports() is { } fileImports)
        {
            var named = settingsFiles.Ask(
                intent, settingsIntents, fileImports, () => !awaitingLoad && send is not null && generation == pageGeneration);
            WhenAnswered(named, answer => SendAnswer(id, answer, generation));
            return;
        }

        if (SettingsImportIntents.Handles(intent.Name) && settingsIntents is not null && Imports() is { } pendingImport)
        {
            WhenAnswered(pendingImport.Ask(intent, settingsIntents), answer => SendAnswer(id, answer, generation));
            return;
        }

        if (VolumeMatchIntents.Handles(intent.Name))
        {
            WhenAnswered(VolumeMatchIntents.Ask(attached, intent), answer =>
            {
                if (VolumeMatchIntents.Saves(intent))
                {
                    RememberMatchSave(answer, generation);
                }

                SendAnswer(id, answer, generation);
            });
            return;
        }

        if (settingsIntents?.TryQueue(intent) is { } save)
        {
            WhenAnswered(save, answer =>
            {
                RememberSave(intent.Name, answer, generation, id);
                SendAnswer(id, answer, generation);
            });
            return;
        }

        WhenAnswered(attached.HandIntent(intent), answer => SendAnswer(id, answer, generation));
    }

    private void RememberSave(string name, IntentAnswer answer, long generation, long? id = null)
    {
        saveFeedback.Remember(name, answer);
        // A confirmation answers the page that made the save; a page loaded since then hears only the refusals.
        var confirmation = answer.Accepted && generation == pageGeneration ? answer.Reason ?? SaveFeedback.ChangeSaved : null;
        // Request numbers start over on reload. Only the originating page can join this refusal to its answer.
        long? refused = !answer.Accepted && !answer.VisitOnly && generation == pageGeneration ? id : null;
        SendIfLoaded(saveFeedback.Message(viewSent?.Incoming.CallApp, confirmation, confirmation is null ? null : answer.Subject, refused));
    }

    // Its panel tells a failure itself; a page that is gone cannot, so the next one's standing refusals do.
    private void RememberMatchSave(IntentAnswer answer, long generation)
    {
        if (generation != pageGeneration)
        {
            RememberSave(VolumeMatchIntents.Name, answer, generation);
        }
        else if (saveFeedback.RememberShown(VolumeMatchIntents.Name, answer))
        {
            SendSaveFeedback();
        }
    }

    private void SendSaveFeedback() => SendIfLoaded(saveFeedback.Message(viewSent?.Incoming.CallApp));

    private void AskForKeyChange(long id, Intent intent, long generation, CloudKeyIntents? keys)
    {
        var (engine, refusal) = keys?.Judge(intent) ?? (default, IntentAnswer.No("No cloud provider is available."));
        if (refusal is not null)
        {
            SendAnswer(id, refusal, generation);
            return;
        }

        var change = keys!.Start(engine, intent);
        SendKeyState(keys, engine);
        WhenAnswered(change, answer =>
        {
            keys.Complete(engine, answer);
            SendKeyState(keys, engine);
            SendAnswer(id, answer, generation);
        });
    }

    private void AskForModelChange(long id, Intent intent, long generation, LocalModelIntents? models)
    {
        if (models is null)
        {
            SendAnswer(id, IntentAnswer.No("The local engine is unavailable."), generation);
            return;
        }

        var change = models.Start(intent);
        SendModelsState();
        WhenAnswered(change, answer =>
        {
            models.Complete(change);
            SendModelsState();
            SendAnswer(id, answer, generation);
        });
    }

    private void SendModelsState()
    {
        LocalModelIntents? models;
        lock (gate)
        {
            models = modelChanges;
        }

        if (models is not null)
        {
            SendIfLoaded(WindowMessages.LocalModels(models));
        }
    }

    private void WhenAnswered(Task<IntentAnswer> pending, Action<IntentAnswer> onWindow) => pending.ContinueWith(
            answered => toWindowThread(() => onWindow(ReadAnswer(answered))),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    private static IntentAnswer ReadAnswer(Task<IntentAnswer> answered)
    {
        if (answered.IsCompletedSuccessfully)
        {
            return answered.Result;
        }

        _ = answered.Exception;
        return IntentAnswer.No("TranslationPortal could not complete the request.");
    }

    // Intent IDs start over when the document reloads.
    private void SendAnswer(long id, IntentAnswer answer, long generation) => SendForPage(WindowMessages.Answer(id, answer), generation);

    private void SendForPage(string message, long generation)
    {
        if (!awaitingLoad && generation == pageGeneration)
        {
            send?.Invoke(message);
        }
    }

    private void SendKeyState()
    {
        CloudKeyIntents? keys;
        lock (gate)
        {
            keys = keyChanges;
        }

        foreach (var engine in keys?.Providers ?? [])
        {
            SendKeyState(keys!, engine);
        }
    }

    private void SendKeyState(CloudKeyIntents keys, EngineName engine) => SendIfLoaded(keys.StateMessage(engine));

    private void SendHotkeysState()
    {
        if (Hotkeys() is { } hotkeys)
        {
            // An accepted assignment is confirmed only to the page that asked, as a save's confirmation is.
            SendIfLoaded(HotkeyMessages.Hotkeys(hotkeys.State, hotkeys.Say, hotkeys.TakeConfirmation(pageGeneration)));
        }
    }

    private void SendImportState()
    {
        if (Imports() is { } import)
        {
            SendIfLoaded(SettingsImportMessages.State(import.State));
        }
    }

    private SettingsImportIntents? Imports()
    {
        lock (gate)
        {
            return imports;
        }
    }

    private void OnThemeChanged()
    {
        NotifyThemeChanged();
        SendViewAgain();
    }

    private void NotifyThemeChanged() => ThemeChanged?.Invoke(IsDarkTheme);

    private void SendViewAgain()
    {
        if (viewSent is { } view)
        {
            SendIfLoaded(ViewMessage(view));
            OnViewSentToLoadedPage();
        }
    }

    private string ViewMessage(DirectionsView view)
    {
        WindowTheme? current;
        lock (gate)
        {
            current = theme;
        }

        // A queued view from the previous page can reuse the new page's first meter visit number.
        if (view.OpenMicPreview is { Failure: not null } preview && preview.FailurePage != pageGeneration)
        {
            view = view with { OpenMicPreview = preview with { Failure = null, FailureVisit = null } };
        }

        var message = JsonNode.Parse(WindowMessages.View(view))!.AsObject();
        message["version"] = AboutIntents.Version;
        if (current is not null)
        {
            message["theme"] = WindowTheme.Describe(current.State);
        }

        AddTextSize(message);
        AddCloseToTray(message);
        AddStartupChoices(message);
        return message.ToJsonString();
    }

    private HotkeyIntents? Hotkeys()
    {
        lock (gate)
        {
            return hotkeyChanges;
        }
    }

    private void SendIfLoaded(string? text)
    {
        if (!awaitingLoad && text is not null)
        {
            send?.Invoke(text);
        }
    }

    private void ToPage(string text) => toWindowThread(() => SendIfLoaded(text));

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
