using System.Diagnostics;

namespace TranslationPortal.Clock;

/// <summary>
/// The product's clock: Windows' performance counter, which is monotonic and is the time base WASAPI stamps
/// captured and played audio with, so the Windows edge of Audio can convert those stamps onto this clock.
/// </summary>
public sealed class SystemClock : IClock
{
    public Instant Now => FromPerformanceCounter(Stopwatch.GetTimestamp());

    /// <summary>A performance-counter reading as an instant on this clock.</summary>
    public static Instant FromPerformanceCounter(long timestamp) =>
        new((long)((Int128)timestamp * TimeSpan.TicksPerSecond / Stopwatch.Frequency));
}
