using System.Collections.Concurrent;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The window's thread as a check runs it: a thread of its own that runs what is queued to it in order, which a check
/// can hold, as a busy window would be, and wait to drain.
/// </summary>
public sealed class StandInWindowThread : IDisposable
{
    private readonly BlockingCollection<Action> queue = new();
    private readonly Thread thread;
    private readonly ManualResetEventSlim free = new(true);

    public StandInWindowThread()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "Window (stand-in)" };
        thread.Start();
    }

    /// <summary>Queues <paramref name="action"/> and returns at once, as <c>BeginInvoke</c> does.</summary>
    public void Post(Action action) => queue.Add(action);

    /// <summary>Runs <paramref name="action"/> on the thread and waits for it.</summary>
    public void Run(Action action)
    {
        using var done = new ManualResetEventSlim();
        Post(() =>
        {
            action();
            done.Set();
        });
        Assert.True(done.Wait(TimeSpan.FromSeconds(10)), "The window's thread did not run the action.");
    }

    /// <summary>Waits until everything queued before the call has run.</summary>
    public void Drain() => Run(() => { });

    /// <summary>Keeps the thread busy until the result is disposed: nothing queued meanwhile runs.</summary>
    public IDisposable Hold()
    {
        free.Reset();
        using var holding = new ManualResetEventSlim();
        Post(() =>
        {
            holding.Set();
            free.Wait();
        });
        Assert.True(holding.Wait(TimeSpan.FromSeconds(10)), "The window's thread was not held.");
        return new Release(free);
    }

    public void Dispose()
    {
        free.Set();
        queue.CompleteAdding();
        thread.Join();
    }

    private void Run()
    {
        foreach (var action in queue.GetConsumingEnumerable())
        {
            action();
        }
    }

    private sealed class Release(ManualResetEventSlim free) : IDisposable
    {
        public void Dispose() => free.Set();
    }
}
