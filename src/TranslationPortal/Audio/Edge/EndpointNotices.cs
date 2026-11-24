namespace TranslationPortal.Audio.Edge;

/// <summary>
/// Carries Windows' endpoint notifications (S7) off Windows' own notification call: <see cref="Notify"/> only marks one
/// pending and returns, and the edge's notice is raised on this object's own thread, from which Audio may list
/// endpoints and open and close streams. Notifications that arrive while a notice is being raised are answered by one
/// more notice, since Audio reads the whole list each time. Nothing is raised once <see cref="Dispose"/> returns.
/// </summary>
public sealed class EndpointNotices : IDisposable
{
    private readonly object gate = new();
    private readonly Action raise;
    private readonly Thread thread;
    private bool pending;
    private bool stopped;

    public EndpointNotices(Action raise)
    {
        this.raise = raise;
        thread = new Thread(Run) { IsBackground = true, Name = "Audio endpoint notices" };
        thread.Start();
    }

    /// <summary>Windows reported an endpoint added, removed, enabled, or disabled. Never waits for the notice.</summary>
    public void Notify()
    {
        lock (gate)
        {
            pending = true;
            Monitor.Pulse(gate);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            stopped = true;
            Monitor.Pulse(gate);
        }

        if (Thread.CurrentThread != thread)
        {
            thread.Join();
        }
    }

    private void Run()
    {
        while (true)
        {
            lock (gate)
            {
                while (!pending && !stopped)
                {
                    Monitor.Wait(gate);
                }

                if (stopped)
                {
                    return;
                }

                pending = false;
            }

            raise();
        }
    }
}
