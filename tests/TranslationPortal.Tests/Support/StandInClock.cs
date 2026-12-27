using TranslationPortal.Clock;

namespace TranslationPortal.Tests.Support;

/// <summary>The clock's stand-in (R7, R8): time moves only when a check moves it, and each wake comes as it passes.</summary>
public sealed class StandInClock : IClock
{
    private readonly List<Waiting> waiting = [];

    public bool DelayNextArmUntilDue { get; set; }

    public Instant[] PendingWakes
    {
        get
        {
            lock (waiting)
            {
                return [.. waiting.Select(entry => entry.At)];
            }
        }
    }

    /// <summary>Starts well away from zero, so no check can pass by mistaking an instant for a length.</summary>
    public Instant Now { get; private set; } = new(TimeSpan.FromSeconds(1_000).Ticks);

    /// <summary>Moves the clock, then calls each wake it reached, in the order of their instants, on the calling thread.</summary>
    public void Advance(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(span), "The clock never goes backwards.");
        }

        List<Waiting> due;
        lock (waiting)
        {
            Now += span;
            due = [.. waiting.Where(entry => entry.At <= Now).OrderBy(entry => entry.At)];
            waiting.RemoveAll(due.Contains);
        }

        foreach (var entry in due)
        {
            entry.Wake();
        }
    }

    public IDisposable WakeAt(Instant at, Action wake)
    {
        // Like SystemClock after a scheduling pause between computing the deadline and arming its wake.
        if (DelayNextArmUntilDue && at > Now)
        {
            DelayNextArmUntilDue = false;
            Advance(at - Now);
        }

        var entry = new Waiting(at, wake, this);
        lock (waiting)
        {
            if (at > Now)
            {
                waiting.Add(entry);
                return entry;
            }
        }

        wake();
        return entry;
    }

    private sealed class Waiting(Instant at, Action wake, StandInClock clock) : IDisposable
    {
        public Instant At { get; } = at;

        public Action Wake { get; } = wake;

        private StandInClock Clock { get; } = clock;

        public void Dispose()
        {
            lock (Clock.waiting)
            {
                Clock.waiting.Remove(this);
            }
        }
    }
}
