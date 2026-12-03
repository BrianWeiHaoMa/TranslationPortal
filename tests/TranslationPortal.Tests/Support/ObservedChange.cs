using System.Diagnostics;

namespace TranslationPortal.Tests.Support;

/// <summary>Waits for a view or transcript observation signaled by the test's listener.</summary>
internal static class ObservedChange
{
    public static void Wait(object gate, Func<bool> observed, string description)
    {
        var started = Stopwatch.GetTimestamp();
        // Room for a full run's load: the wait returns as soon as the change is observed, and one never made still fails.
        var timeout = TimeSpan.FromSeconds(20);
        lock (gate)
        {
            while (!observed())
            {
                var remaining = timeout - Stopwatch.GetElapsedTime(started);
                Assert.True(remaining > TimeSpan.Zero, description);
                Monitor.Wait(gate, remaining);
            }
        }
    }
}
