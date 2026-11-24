namespace TranslationPortal.Tests.Support;

/// <summary>
/// A check that runs only where the process has a desktop to show a window on; elsewhere (a service session, an agent's
/// session 0) it is reported skipped, never passed.
/// </summary>
public sealed class DesktopFactAttribute : FactAttribute
{
    public DesktopFactAttribute()
    {
        if (!Environment.UserInteractive)
        {
            Skip = "Not run: this session has no desktop to show a window on.";
        }
    }
}

/// <summary>A check that runs only where the process has no desktop, so a window it starts cannot wait for a user; elsewhere it is reported skipped.</summary>
public sealed class NoDesktopFactAttribute : FactAttribute
{
    public NoDesktopFactAttribute()
    {
        if (Environment.UserInteractive)
        {
            Skip = "Not run: this session has a desktop, where the window would open and wait for the user.";
        }
    }
}
