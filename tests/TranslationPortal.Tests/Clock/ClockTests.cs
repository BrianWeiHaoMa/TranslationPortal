using System.Diagnostics;
using TranslationPortal.Clock;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Clock;

/// <summary>The one monotonic clock (R7) and the frame arithmetic every Audio instant uses.</summary>
public sealed class ClockTests
{
    [Fact]
    public void The_product_clock_never_goes_backwards_and_reads_the_performance_counter()
    {
        var clock = new SystemClock();
        var readings = Enumerable.Range(0, 1_000).Select(_ => clock.Now).ToList();

        Assert.Equal(readings.Order(), readings);
        Assert.Equal(TimeSpan.TicksPerSecond, SystemClock.FromPerformanceCounter(Stopwatch.Frequency).Ticks);
    }

    [Fact]
    public void A_wake_on_the_product_clock_comes_once_and_never_before_its_instant()
    {
        var clock = new SystemClock();
        var at = clock.Now + TimeSpan.FromMilliseconds(30);
        var wokenAt = new List<Instant>();
        using var woken = new SemaphoreSlim(0);
        using var wake = clock.WakeAt(at, () =>
        {
            lock (wokenAt)
            {
                wokenAt.Add(clock.Now);
            }

            woken.Release();
        });

        Assert.True(woken.Wait(EventWait.Limit));
        lock (wokenAt)
        {
            Assert.True(Assert.Single(wokenAt) >= at);
        }
    }

    [Fact]
    public void A_wake_already_due_comes_without_waiting()
    {
        var clock = new SystemClock();
        using var woken = new SemaphoreSlim(0);
        using var due = clock.WakeAt(clock.Now - TimeSpan.FromSeconds(1), () => woken.Release());

        Assert.True(woken.Wait(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Frame_instants_are_exact_at_16_kHz_and_never_drift_at_other_rates()
    {
        var origin = new Instant(123_456_789);

        Assert.Equal(origin + TimeSpan.FromTicks(625), origin.PlusFrames(1, 16_000));
        Assert.Equal(origin + TimeSpan.FromHours(10), origin.PlusFrames(44_100L * 36_000, 44_100));
        Assert.Equal(origin + TimeSpan.FromSeconds(1), origin.PlusFrames(48_000, 48_000));
    }
}
