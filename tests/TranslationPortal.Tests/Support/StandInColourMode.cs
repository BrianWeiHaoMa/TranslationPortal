using TranslationPortal.Window;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Windows' app colour mode at the window's edge, where <see cref="AppRig"/> stands for the window: a check sets the mode
/// a start reads and reports a change, as Windows reports one from a thread of its own (S8).
/// </summary>
public sealed class StandInColourMode : IAppColourMode
{
    private volatile bool dark;

    public event Action? Changed;

    public bool IsDark => dark;

    /// <summary>Sets the mode a start reads, with no report.</summary>
    public void StartIn(bool isDark) => dark = isDark;

    /// <summary>Windows changes its app colour mode and reports it, on the calling thread.</summary>
    public void Report(bool isDark)
    {
        dark = isDark;
        Changed?.Invoke();
    }
}
