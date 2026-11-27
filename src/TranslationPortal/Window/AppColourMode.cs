namespace TranslationPortal.Window;

/// <summary>
/// Windows' app colour mode at the window's edge (S8): whether apps are asked to be dark, and a report whenever the user
/// changes it, raised on whichever thread Windows reports it on; a handler must return at once.
/// </summary>
public interface IAppColourMode
{
    bool IsDark { get; }

    event Action? Changed;
}
