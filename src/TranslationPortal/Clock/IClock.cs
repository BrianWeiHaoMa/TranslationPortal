namespace TranslationPortal.Clock;

/// <summary>The one monotonic clock every instant is read from (R7). The app makes one and hands it to every part at start.</summary>
public interface IClock
{
    /// <summary>Now. Never goes backwards.</summary>
    Instant Now { get; }

    /// <summary>
    /// Calls <paramref name="wake"/> once, from any thread, when <see cref="Now"/> has reached <paramref name="at"/>; at
    /// once when it already has. Disposing the result before then cancels it.
    /// </summary>
    IDisposable WakeAt(Instant at, Action wake);
}
