using System.Text.Json.Nodes;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

public sealed partial class WindowHost
{
    private readonly CloseToTraySetting? closeToTray;

    /// <summary>The first-time close-to-tray question asked inside the window before hiding on this PC.</summary>
    internal CloseToTrayIntents CloseToTrayQuestion { get; }

    /// <summary>
    /// The saved <c>Keep running when I close the window</c>; without it the user's close quits as it always did and the
    /// view carries none.
    /// </summary>
    internal CloseToTraySetting? CloseToTray
    {
        get => closeToTray;
        init
        {
            closeToTray = value;
            if (value is not null)
            {
                // The page shows the saved choice: a save from the page, an import, or a refusal's rollback alike.
                value.Changed += () => toWindowThread(() =>
                {
                    if (value.On)
                    {
                        Quit.Dismiss(SendIfLoaded);
                    }
                    else
                    {
                        CloseToTrayQuestion.Dismiss(SendIfLoaded);
                    }

                    SendViewAgain();
                });
            }
        }
    }

    /// <summary>This run's startup file, where this PC records that the close-to-tray notice was answered; without it none is asked.</summary>
    internal StartupFile? Startup { get; init; }

    /// <summary>On the window's thread: whether the user's own close hides the window instead, as saved now and with no quit under way.</summary>
    internal bool ClosesToTray => closeToTray?.On == true && !Quit.Ending;

    /// <summary>
    /// On the window's thread: the user closed the window with <c>Keep running when I close the window</c> on. Any open
    /// quit question no longer stands; true holds the window shown with the first-close question on the page, false hides
    /// immediately (already told on this PC, or no page able to answer).
    /// </summary>
    internal bool HoldCloseToTray()
    {
        StopHotkeyWaitingNow();
        Quit.Dismiss(SendIfLoaded);
        return CloseToTrayQuestion.HoldClose(Startup, ListeningPageGeneration(), SendIfLoaded);
    }

    /// <summary>On the window's thread: the window hid to the notification area, leaving any unanswered close-to-tray question dismissed.</summary>
    internal void WindowHiddenToTray()
    {
        StopHotkeyWaitingNow();
        CloseToTrayQuestion.Dismiss(SendIfLoaded);
    }

    private void AddCloseToTray(JsonObject message)
    {
        if (closeToTray is not null)
        {
            message["closeToTray"] = closeToTray.On;
        }
    }
}

/// <summary>
/// The saved <c>Keep running when I close the window</c>, for the window: read from the document Settings holds when it is
/// made, then from every saved document, whoever saved it (the page, a confirmed import), so it governs the next close
/// only once saved (State: Settings).
/// </summary>
internal sealed class CloseToTraySetting : IDisposable
{
    private readonly IDisposable subscription;
    private volatile bool on;

    public CloseToTraySetting(SettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        subscription = settings.Subscribe(OnDocument);
    }

    /// <summary>Raised when <see cref="On"/> changes, on the thread that saved it; a handler must return at once.</summary>
    public event Action? Changed;

    public bool On => on;

    public void Dispose() => subscription.Dispose();

    private void OnDocument(SettingsDocument document)
    {
        if (on == document.CloseToTray)
        {
            return;
        }

        on = document.CloseToTray;
        Changed?.Invoke();
    }
}
