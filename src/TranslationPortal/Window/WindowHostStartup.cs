using System.Text.Json.Nodes;
using TranslationPortal.Directions;

namespace TranslationPortal.Window;

public sealed partial class WindowHost
{
    /// <summary>Start with Windows, through Windows' own startup entry; without it the card and the tray menu show none.</summary>
    internal IWindowsStartup? WindowsStartup { get; init; }

    /// <summary>
    /// On the window's thread: answers an intent for this PC's own startup choices, which no part but the window holds, so
    /// it needs neither Directions nor Settings. The view shows the choice the file now holds, whether or not it changed.
    /// </summary>
    private bool TryAskStartup(long id, Intent intent, long generation)
    {
        if (!StartupIntents.Handles(intent.Name))
        {
            return false;
        }

        var answer = StartupIntents.Ask(intent, Startup, WindowsStartup);
        SendViewAgain();
        RememberSave(intent.Name, answer, generation);
        SendAnswer(id, answer, generation);
        return true;
    }

    /// <summary>
    /// On the window's thread: the tray menu's Start with Windows, recorded as the page's is; the page, when loaded, shows
    /// the entry as it now reads and any refusal in its save banner.
    /// </summary>
    private bool TryAskStartupFromTray(Intent intent, Action<IntentAnswer> onWindow)
    {
        if (!StartupIntents.Handles(intent.Name))
        {
            return false;
        }

        var answer = StartupIntents.Ask(intent, Startup, WindowsStartup);
        SendViewAgain();
        RememberSave(intent.Name, answer, generation: -1);
        onWindow(answer);
        return true;
    }

    private void AddStartupChoices(JsonObject message)
    {
        if (Startup is { } startup)
        {
            message["startInPassThrough"] = startup.Current.StartInPassThrough;
        }

        // Read each time the view goes out: the user can change the entry in Windows' own Startup apps meanwhile.
        if (WindowsStartup?.Read() is { } status)
        {
            message["startWithWindows"] = new JsonObject
            {
                ["on"] = status.On,
                ["available"] = status.State != WindowsStartupState.Unreadable,
                ["note"] = status.Note,
            };
        }
    }
}
