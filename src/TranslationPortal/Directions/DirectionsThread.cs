using System.Collections.Concurrent;

namespace TranslationPortal.Directions;

/// <summary>
/// The one thread Directions' state lives on (R1): every other part hands it events, which it handles one at a time in
/// the order they were handed. Each event carries its place in that order, so a handler can tell what was handed before
/// a given moment. After each event it runs the handler it was given for that, if any. If a handler throws, the thread
/// handles nothing more and <see cref="Drained"/> reports the failure.
/// </summary>
internal sealed class DirectionsThread : IDisposable
{
    private readonly BlockingCollection<Handed> queue = new();
    private readonly Thread thread;
    private readonly Action? afterEach;
    private long handed;
    private Exception? fault;

    public DirectionsThread(Action? afterEach = null)
    {
        this.afterEach = afterEach;
        thread = new Thread(Run) { IsBackground = true, Name = "Directions" };
        thread.Start();
    }

    /// <summary>Whether the caller is on Directions' thread.</summary>
    public bool IsCurrent => Thread.CurrentThread == thread;

    /// <summary>The place the next event handed will take.</summary>
    public long NextPlace
    {
        get
        {
            lock (queue)
            {
                return handed;
            }
        }
    }

    /// <summary>
    /// Hands an event over from any thread; it is handled, given its place, after everything handed before it. False,
    /// and never handled, once the thread is ending.
    /// </summary>
    public bool Post(Action<long> handle) => Add(handle, null);

    public bool Post(Action handle) => Add(_ => handle(), null);

    /// <summary>Completes once every event handed before the call has been handled; faults if a handler threw.</summary>
    public Task Drained()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Add(null, done))
        {
            done.SetException(new ObjectDisposedException(nameof(DirectionsThread)));
        }

        return done.Task;
    }

    /// <summary>Handles what was already handed, then ends the thread; later events are dropped.</summary>
    public void Dispose()
    {
        lock (queue)
        {
            if (!queue.IsAddingCompleted)
            {
                queue.CompleteAdding();
            }
        }

        if (!IsCurrent)
        {
            thread.Join();
        }
    }

    private bool Add(Action<long>? handle, TaskCompletionSource? drain)
    {
        lock (queue)
        {
            if (queue.IsAddingCompleted)
            {
                return false;
            }

            queue.Add(new Handed(handed, handle, drain));
            handed++;
            return true;
        }
    }

    private void Run()
    {
        foreach (var item in queue.GetConsumingEnumerable())
        {
            if (item.Drain is { } drain)
            {
                if (fault is null)
                {
                    drain.SetResult();
                }
                else
                {
                    drain.SetException(fault);
                }
            }
            else if (fault is null)
            {
                try
                {
                    item.Handle!(item.Place);
                    afterEach?.Invoke();
                }
                catch (Exception failure)
                {
                    fault = failure;
                }
            }
        }
    }

    private sealed record Handed(long Place, Action<long>? Handle, TaskCompletionSource? Drain);
}
