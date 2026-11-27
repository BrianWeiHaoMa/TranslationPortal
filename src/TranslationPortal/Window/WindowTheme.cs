using System.Text.Json.Nodes;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>The theme the page shows, light or dark, and the choice it was resolved from (G32).</summary>
internal sealed record ThemeState(ThemeChoice Choice, bool Dark);

/// <summary>
/// The G32 entry: the user's saved choice resolved against Windows' app colour mode. It follows every saved document,
/// whoever saved it, and every report of Windows' mode, and saves nothing itself, so matching stays the choice until the
/// user makes another.
/// </summary>
internal sealed class WindowTheme : IDisposable
{
    private readonly object gate = new();
    private readonly IAppColourMode colourMode;
    private readonly IDisposable subscription;
    private ThemeChoice choice;
    private bool windowsDark;

    public WindowTheme(SettingsStore settings, IAppColourMode colourMode)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(colourMode);
        this.colourMode = colourMode;
        // Subscribed before the mode is read, so a change reported meanwhile is not lost.
        colourMode.Changed += OnWindowsModeChanged;
        // Read under the lock a report also reads under, so a report during start cannot be overwritten by an older read.
        lock (gate)
        {
            windowsDark = colourMode.IsDark;
        }

        subscription = settings.Subscribe(OnDocument);
    }

    /// <summary>Raised when <see cref="State"/> changes, on whichever thread changed it; a handler must return at once.</summary>
    public event Action? Changed;

    public ThemeState State
    {
        get
        {
            lock (gate)
            {
                return Resolve();
            }
        }
    }

    /// <summary>The view's <c>theme</c>: the theme to show, and the choice the General view shows.</summary>
    public static JsonObject Describe(ThemeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new JsonObject
        {
            ["shown"] = state.Dark ? "dark" : "light",
            ["choice"] = state.Choice.Name(),
        };
    }

    public void Dispose()
    {
        colourMode.Changed -= OnWindowsModeChanged;
        subscription.Dispose();
    }

    private void OnWindowsModeChanged() => Update(() => windowsDark = colourMode.IsDark);

    private void OnDocument(SettingsDocument document) => Update(() => choice = document.Theme);

    private void Update(Action change)
    {
        bool changed;
        lock (gate)
        {
            var before = Resolve();
            change();
            changed = Resolve() != before;
        }

        if (changed)
        {
            Changed?.Invoke();
        }
    }

    private ThemeState Resolve() => new(choice, choice switch
    {
        ThemeChoice.Light => false,
        ThemeChoice.Dark => true,
        _ => windowsDark,
    });
}
