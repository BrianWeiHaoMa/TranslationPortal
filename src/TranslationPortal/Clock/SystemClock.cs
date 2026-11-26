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

    public IDisposable WakeAt(Instant at, Action wake)
    {
        ArgumentNullException.ThrowIfNull(wake);
        return new Wake(this, at, wake);
    }

    /// <summary>
    /// A timer that checks this clock when it fires: the timer runs on another time base and can fire early, so it is
    /// set again for what remains until the clock has reached the instant.
    /// </summary>
    private sealed class Wake : IDisposable
    {
        private const double MaximumTimerMilliseconds = 3_600_000;

        private readonly SystemClock clock;
        private readonly Instant at;
        private readonly Action wake;
        private readonly System.Threading.Timer timer;
        private bool ended;

        public Wake(SystemClock clock, Instant at, Action wake)
        {
            this.clock = clock;
            this.at = at;
            this.wake = wake;
            timer = new System.Threading.Timer(_ => Fire());
            Fire();
        }

        public void Dispose()
        {
            lock (timer)
            {
                ended = true;
                timer.Dispose();
            }
        }

        private void Fire()
        {
            lock (timer)
            {
                if (ended)
                {
                    return;
                }

                var remaining = at - clock.Now;
                if (remaining > TimeSpan.Zero)
                {
                    // Rounded up to whole milliseconds, the timer's unit, and capped within the timer's range.
                    timer.Change((long)Math.Ceiling(Math.Min(remaining.TotalMilliseconds, MaximumTimerMilliseconds)), Timeout.Infinite);
                    return;
                }

                ended = true;
                timer.Dispose();
            }

            wake();
        }
    }
}
