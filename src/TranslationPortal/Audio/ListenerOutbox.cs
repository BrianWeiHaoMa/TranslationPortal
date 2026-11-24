namespace TranslationPortal.Audio;

/// <summary>
/// Hands Audio's listener what Audio posted, in the order it was posted, with none of Audio's locks held. Audio posts
/// while holding its state lock, so the order is the order things happened, and drains once it has let go.
/// </summary>
internal sealed class ListenerOutbox(IAudioListener listener)
{
    private readonly object gate = new();
    private readonly Queue<Action<IAudioListener>> queue = new();
    private bool draining;
    private Thread? drainer;
    private bool closed;

    /// <summary>Queues a notice; once <see cref="CloseAndFlush"/> has run, nothing more is queued.</summary>
    public void Post(Action<IAudioListener> notice)
    {
        lock (gate)
        {
            if (!closed)
            {
                queue.Enqueue(notice);
            }
        }
    }

    /// <summary>
    /// Takes no more notices, and returns once every notice already queued has been handed over, by this thread or by
    /// one draining now. Called from inside the listener, it hands over nothing and leaves the rest to that drain.
    /// </summary>
    public void CloseAndFlush()
    {
        lock (gate)
        {
            closed = true;
        }

        while (true)
        {
            lock (gate)
            {
                while (draining && drainer != Thread.CurrentThread)
                {
                    Monitor.Wait(gate);
                }

                if (draining || queue.Count == 0)
                {
                    return;
                }
            }

            Drain();
        }
    }

    public void PostAll(List<Action<IAudioListener>> notices)
    {
        foreach (var notice in notices)
        {
            Post(notice);
        }
    }

    /// <summary>
    /// Hands the listener everything posted. One thread drains at a time; a call made while another drains, or from
    /// inside the listener, leaves its notices to that drain.
    /// </summary>
    public void Drain()
    {
        lock (gate)
        {
            if (draining)
            {
                return;
            }

            draining = true;
            drainer = Thread.CurrentThread;
        }

        try
        {
            while (true)
            {
                Action<IAudioListener> notice;
                lock (gate)
                {
                    if (!queue.TryDequeue(out notice!))
                    {
                        // A producer may post and try to drain as soon as this lock is released.
                        ReleaseDrain();
                        return;
                    }
                }

                notice(listener);
            }
        }
        catch
        {
            // Also when the listener throws, so a later drain or flush is never left waiting on this one.
            lock (gate)
            {
                ReleaseDrain();
            }

            throw;
        }
    }

    private void ReleaseDrain()
    {
        draining = false;
        drainer = null;
        Monitor.PulseAll(gate);
    }
}
