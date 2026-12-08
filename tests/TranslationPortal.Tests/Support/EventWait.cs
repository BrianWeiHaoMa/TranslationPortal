namespace TranslationPortal.Tests.Support;

/// <summary>How long a check waits for an event that must come, such as a step entered, a view posted or a save recorded.</summary>
internal static class EventWait
{
    /// <summary>
    /// Room for a full run's load: every wait using it returns as soon as its event comes, and one that never comes still
    /// fails. Not for a product bound, nor for a wait proving that something does not happen.
    /// </summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);
}
