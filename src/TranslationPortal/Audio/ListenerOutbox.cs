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

    public void Post(Action<IAudioListener> notice)
    {
        lock (gate)
        {
            queue.Enqueue(notice);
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
        }

        while (true)
        {
            Action<IAudioListener> notice;
            lock (gate)
            {
                if (!queue.TryDequeue(out notice!))
                {
                    draining = false;
                    return;
                }
            }

            notice(listener);
        }
    }
}
