namespace TranslationPortal.Clock;

/// <summary>The one monotonic clock every instant is read from (R7). The app makes one and hands it to every part at start.</summary>
public interface IClock
{
    /// <summary>Now. Never goes backwards.</summary>
    Instant Now { get; }
}
