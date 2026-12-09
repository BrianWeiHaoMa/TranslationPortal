using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>What the current user's startup entry says of this copy of TranslationPortal (S15).</summary>
internal enum WindowsStartupState
{
    /// <summary>No entry: Windows does not start TranslationPortal.</summary>
    Off,

    /// <summary>The entry starts this copy, hidden in the notification area.</summary>
    On,

    /// <summary>The entry names a copy whose file is confirmed gone, as after its folder moved.</summary>
    Moved,

    /// <summary>The entry starts another copy that is still there.</summary>
    OtherInstallation,

    /// <summary>The entry holds a command this version did not write.</summary>
    Unrecognized,

    /// <summary>Windows would not let the entry be read.</summary>
    Unreadable,
}

/// <summary>The startup entry as last read, with what the card says of it when it is neither off nor on for this copy.</summary>
internal sealed record WindowsStartupStatus(WindowsStartupState State, string? Note = null)
{
    public bool On => State == WindowsStartupState.On;
}

/// <summary>A change to the startup entry: the entry as read afterwards, and why it was not made when it was not.</summary>
internal sealed record WindowsStartupChange(WindowsStartupStatus Status, string? Refusal);

/// <summary>Start with Windows: the one record of it is Windows' own startup entry (State: Startup on this PC, S15).</summary>
internal interface IWindowsStartup
{
    /// <summary>Reads the entry now.</summary>
    WindowsStartupStatus Read();

    /// <summary>Makes Windows start this copy at sign-in, or stops it; the change says how the entry reads afterwards.</summary>
    WindowsStartupChange Set(bool on);
}

/// <summary>
/// The page's and the tray's intents for what the user chooses for this PC alone (State: Startup on this PC): how a run
/// starts, kept in the startup file, and whether Windows starts TranslationPortal, kept only as Windows' startup entry.
/// Neither is in the saved settings or an export (G23, G31).
/// </summary>
internal static class StartupIntents
{
    public const string SetStartModeName = "set-start-mode";
    public const string SetStartWithWindowsName = "set-start-with-windows";

    public static bool Handles(string name) => name is SetStartModeName or SetStartWithWindowsName;

    public static Intent StartWithWindows(bool on) => new(SetStartWithWindowsName, new Dictionary<string, string> { ["on"] = on ? "true" : "false" });

    /// <summary>Records the choice <paramref name="intent"/> names; refused, changing nothing, when it cannot be recorded.</summary>
    public static IntentAnswer Ask(Intent intent, StartupFile? startup, IWindowsStartup? windowsStartup)
    {
        ArgumentNullException.ThrowIfNull(intent);
        return intent.Name == SetStartModeName ? SetStartMode(intent, startup) : SetStartWithWindows(intent, windowsStartup);
    }

    private static IntentAnswer SetStartMode(Intent intent, StartupFile? startup)
    {
        var mode = intent.Arguments.Count == 1 ? intent.Arguments.GetValueOrDefault("mode") : null;
        if (mode is not ("off" or "pass-through"))
        {
            return IntentAnswer.No("When TranslationPortal starts needs Off or Pass-through. The change was not saved.");
        }

        if (startup is null || !startup.Update(choices => choices with { StartInPassThrough = mode == "pass-through" }))
        {
            return IntentAnswer.No("When TranslationPortal starts could not be saved on this PC. Nothing changed.");
        }

        return new IntentAnswer(true, "Saved for this PC. It takes effect the next time TranslationPortal starts.");
    }

    private static IntentAnswer SetStartWithWindows(Intent intent, IWindowsStartup? windowsStartup)
    {
        var on = intent.Arguments.Count == 1 ? intent.Arguments.GetValueOrDefault("on") : null;
        if (on is not ("true" or "false"))
        {
            return IntentAnswer.No("Start with Windows needs on or off. Nothing changed.");
        }

        if (windowsStartup is null)
        {
            return IntentAnswer.No("Start with Windows is unavailable. Nothing changed.");
        }

        var change = windowsStartup.Set(on == "true");
        if (change.Refusal is { } refusal)
        {
            return IntentAnswer.No(refusal);
        }

        return new IntentAnswer(true, change.Status.On
            ? "Windows will start TranslationPortal in the notification area when you sign in."
            : "Windows will not start TranslationPortal when you sign in.");
    }
}
