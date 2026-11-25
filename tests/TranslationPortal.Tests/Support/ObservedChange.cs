using System.Diagnostics;

namespace TranslationPortal.Tests.Support;

/// <summary>Waits for a view or transcript observation signaled by the test's listener.</summary>
internal static class ObservedChange
{
    public static void Wait(object gate, Func<bool> observed, string description)
    {
        var started = Stopwatch.GetTimestamp();
        var timeout = TimeSpan.FromSeconds(5);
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
