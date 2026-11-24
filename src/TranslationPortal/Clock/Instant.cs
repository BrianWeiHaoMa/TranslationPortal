namespace TranslationPortal.Clock;

/// <summary>
/// A point on the one monotonic clock (R7), in 100-nanosecond ticks from the clock's own origin. Instants from
/// different clocks are never compared: the app hands one clock to every part at start.
/// </summary>
public readonly record struct Instant(long Ticks) : IComparable<Instant>
{
    public int CompareTo(Instant other) => Ticks.CompareTo(other.Ticks);

    /// <summary>The instant of frame <paramref name="frame"/> of a stream whose frame 0 is at this instant.</summary>
    public Instant PlusFrames(long frame, int sampleRate) =>
        new(Ticks + (frame * TimeSpan.TicksPerSecond / sampleRate));

    public static Instant operator +(Instant instant, TimeSpan span) => new(instant.Ticks + span.Ticks);

    public static Instant operator -(Instant instant, TimeSpan span) => new(instant.Ticks - span.Ticks);

    public static TimeSpan operator -(Instant later, Instant earlier) => TimeSpan.FromTicks(later.Ticks - earlier.Ticks);

    public static bool operator <(Instant left, Instant right) => left.Ticks < right.Ticks;

    public static bool operator >(Instant left, Instant right) => left.Ticks > right.Ticks;

    public static bool operator <=(Instant left, Instant right) => left.Ticks <= right.Ticks;

    public static bool operator >=(Instant left, Instant right) => left.Ticks >= right.Ticks;

    public static Instant Max(Instant left, Instant right) => left >= right ? left : right;
}
