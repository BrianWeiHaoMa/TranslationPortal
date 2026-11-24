using System.Diagnostics;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio.Edge;

/// <summary>Windows' audio stamps, read from the performance counter, placed on the product's one clock (R7).</summary>
public static class WindowsStamp
{
    private const int Tries = 4;

    /// <summary>
    /// The instant on <paramref name="clock"/> of a stamp WASAPI gave in 100-nanosecond units of the performance
    /// counter. The product's <see cref="SystemClock"/> is that counter in those units, so the stamp is the instant;
    /// another clock is read between two readings of the counter, the closest of a few pairs taken, so a pause between
    /// the readings cannot move the stamp by more than half the pair's gap.
    /// </summary>
    public static Instant ToInstant(long performanceCounterTicks, IClock clock)
    {
        if (clock is SystemClock)
        {
            return new Instant(performanceCounterTicks);
        }

        long bestGap = long.MaxValue;
        long bestOffset = 0;
        for (var attempt = 0; attempt < Tries && bestGap > 0; attempt++)
        {
            var before = SystemClock.FromPerformanceCounter(Stopwatch.GetTimestamp()).Ticks;
            var now = clock.Now.Ticks;
            var after = SystemClock.FromPerformanceCounter(Stopwatch.GetTimestamp()).Ticks;
            if (after - before < bestGap)
            {
                bestGap = after - before;
                bestOffset = now - (before + ((after - before) / 2));
            }
        }

        return new Instant(performanceCounterTicks + bestOffset);
    }
}
