using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// The saved text size, for the window: read from the document Settings holds when it is made, so the window's first
/// layout is already at that size, and then from every saved document, whoever saved it, so a size reaches the window
/// only once it is saved (State: Settings).
/// </summary>
internal sealed class WindowTextSize : IDisposable
{
    private readonly object gate = new();
    private readonly IDisposable subscription;
    private TextSize current = TextSize.Standard;

    public WindowTextSize(SettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        subscription = settings.Subscribe(OnDocument);
    }

    /// <summary>Raised when <see cref="Current"/> changes, on the thread that saved it; a handler must return at once.</summary>
    public event Action? Changed;

    public TextSize Current
    {
        get
        {
            lock (gate)
            {
                return current;
            }
        }
    }

    public void Dispose() => subscription.Dispose();

    private void OnDocument(SettingsDocument document)
    {
        lock (gate)
        {
            if (current == document.TextSize)
            {
                return;
            }

            current = document.TextSize;
        }

        Changed?.Invoke();
    }
}
