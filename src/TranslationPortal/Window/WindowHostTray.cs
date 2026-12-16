using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// What the notification-area icon and the hidden window need of the host: each view as it reaches the window, the tray
/// menu's intents routed as the page's are (R1), and whether the window can be seen, for Audio's microphone chooser (G33).
/// </summary>
public sealed partial class WindowHost
{
    private bool windowVisible = true;
    private long? viewSentGeneration;
    private string? pendingReadyEngine;

    /// <summary>On the window's thread: a view reached the window, in the order Directions published them.</summary>
    internal event Action<DirectionsView>? TrayViewShown;

    /// <summary>On the window's thread: the view last shown, or null before Directions sent one.</summary>
    internal DirectionsView? LatestView => viewSent;

    /// <summary>
    /// On the window's thread: leads the page to <paramref name="engine"/>'s readying control in Engines, as the header's
    /// Engine menu does when an unready engine is chosen. If no page has received a view yet, waits until the next view so
    /// every provider's detail exists in the document.
    /// </summary>
    internal void OpenEngineToReady(string engine)
    {
        ArgumentException.ThrowIfNullOrEmpty(engine);
        if (ListeningPageGeneration() is { } generation && viewSentGeneration == generation)
        {
            pendingReadyEngine = null;
            SendIfLoaded(EngineMessages.ReadyEngine(engine));
        }
        else
        {
            pendingReadyEngine = engine;
        }
    }

    private void OnViewSentToLoadedPage()
    {
        if (ListeningPageGeneration() is not { } generation)
        {
            return;
        }

        viewSentGeneration = generation;
        if (pendingReadyEngine is { } engine)
        {
            pendingReadyEngine = null;
            SendIfLoaded(EngineMessages.ReadyEngine(engine));
        }
    }

    /// <summary>
    /// On the window's thread: <paramref name="intent"/> from the tray menu, a settings intent saved as the page's is and
    /// anything else handed to Directions; <paramref name="onWindow"/> gets the answer on the window's thread. A refused
    /// save is remembered for the page as the page's own refusals are.
    /// </summary>
    internal void AskFromTray(Intent intent, Action<IntentAnswer> onWindow)
    {
        DirectionsPart? attached;
        SettingsIntents? settingsIntents;
        lock (gate)
        {
            attached = directions;
            settingsIntents = saving;
        }

        if (TryAskStartupFromTray(intent, onWindow))
        {
            return;
        }

        if (attached is null)
        {
            onWindow(IntentAnswer.No("TranslationPortal is still starting."));
            return;
        }

        if (settingsIntents?.TryQueue(intent) is { } save)
        {
            WhenAnswered(save, answer =>
            {
                RememberSave(intent.Name, answer, generation: -1);
                onWindow(answer);
            });
            return;
        }

        WhenAnswered(attached.HandIntent(intent), onWindow);
    }

    /// <summary>On the window's thread: whether the window can be seen now, neither hidden nor minimized.</summary>
    internal void WindowVisibilityChanged(bool visible)
    {
        DirectionsPart? attached;
        lock (gate)
        {
            windowVisible = visible;
            attached = directions;
        }

        if (!visible)
        {
            StopHotkeyWaitingNow();
        }

        attached?.HandWindowVisible(visible);
    }

    // Hotkey assignment may arm only while the window is visible (not minimized or hidden) and no close prompt is open (G11).
    private bool CanAssignHotkey()
    {
        bool visible;
        lock (gate)
        {
            visible = windowVisible;
        }

        return visible && !Quit.HasOpenQuestion && !CloseToTrayQuestion.HasOpenQuestion;
    }

    // Stops any waiting hotkey assignment synchronously on Hotkeys and pushes the cleared state to the page right away,
    // before a close question opens or the window hides, so existing hotkeys act again and no game key is captured (G11).
    private void StopHotkeyWaitingNow()
    {
        if (Hotkeys()?.StopWaiting(notify: false) == true)
        {
            SendHotkeysState();
        }
    }

    /// <summary>On the window's thread: the tray menu's Quit, taking any open close question off the loaded page.</summary>
    internal void QuitFromTray()
    {
        CloseToTrayQuestion.Dismiss(SendIfLoaded);
        Quit.QuitFromTray(SendIfLoaded);
    }

    private void ShowInTray(DirectionsView view) => TrayViewShown?.Invoke(view);
}
