using TranslationPortal.Clock;

namespace TranslationPortal.Tests.Support;

/// <summary>The clock's stand-in (R7, R8): time moves only when a check moves it.</summary>
public sealed class StandInClock : IClock
{
    /// <summary>Starts well away from zero, so no check can pass by mistaking an instant for a length.</summary>
    public Instant Now { get; private set; } = new(TimeSpan.FromSeconds(1_000).Ticks);

    public void Advance(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(span), "The clock never goes backwards.");
        }

        Now += span;
    }
}
