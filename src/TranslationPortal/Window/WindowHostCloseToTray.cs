using System.Text.Json.Nodes;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

public sealed partial class WindowHost
{
    /// <summary>The words of the one notice, shown the first time on this PC that closing the window kept TranslationPortal running.</summary>
    internal const string CloseToTrayNotice =
        "TranslationPortal is still running. Its hotkeys keep working. Find it in the notification area (it may be under ^). Right-click it to quit.";

    private readonly CloseToTraySetting? closeToTray;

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
                value.Changed += () => toWindowThread(SendViewAgain);
            }
        }
    }

    /// <summary>This run's startup file, where this PC records that the close-to-tray notice was shown; without it none is shown.</summary>
    internal StartupFile? Startup { get; init; }

    /// <summary>On the window's thread: whether the user's own close hides the window instead, as saved now and with no quit under way.</summary>
    internal bool ClosesToTray => closeToTray?.On == true && !Quit.Ending;

    /// <summary>
    /// On the window's thread, once a close hid the window: an open quit question no longer stands, since the window did not
    /// close. True once, the first time on this PC, after recording that the notice is shown; a record that fails leaves
    /// the notice for the next close.
    /// </summary>
    internal bool ClosedToTray()
    {
        Quit.Dismiss(SendIfLoaded);
        return Startup is { } startup && !startup.Current.CloseToTrayNoticeShown
            && startup.Update(choices => choices with { CloseToTrayNoticeShown = true });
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
