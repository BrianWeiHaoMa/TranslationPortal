namespace TranslationPortal.Engines;

/// <summary>
/// This PC's processing preference and the card's fallback as the hosts see them (G2, Composition Engines): a change
/// applies when a host next starts, never to one already running, and every change of the policy is told.
/// </summary>
internal sealed partial class LocalEngineHost
{
    private readonly object told = new();
    private (LocalComputePolicy Policy, bool SetSwitch)? lastTold;

    /// <summary>The policy as it stands.</summary>
    internal LocalComputePolicy Policy
    {
        get
        {
            lock (gate)
            {
                return builds.Snapshot(current?.Launch, OtherFilesServe());
            }
        }
    }

    /// <summary>
    /// Raised, on the thread that made it, after any change of <see cref="Policy"/> or of <see cref="SetSwitchPending"/>,
    /// which a pending reload can hide from the policy; never under the engine's lock.
    /// </summary>
    internal event Action? PolicyChanged;

    /// <summary>Hosts started from now on load under <paramref name="preference"/>; false when it already was this PC's.</summary>
    internal bool Prefer(LocalProcessing preference)
    {
        var changed = builds.Prefer(preference);
        Publish();
        return changed;
    }

    /// <summary>The next load under Automatic tries the card once more; false unless Automatic has fallen back to the processor and no attempt is asked for yet.</summary>
    internal bool TryCardOnNextLoad()
    {
        var asked = builds.TryCardOnNextLoad();
        Publish();
        return asked;
    }

    // Outside the engine's lock: tells the policy once for each change since it was last told.
    private void Publish()
    {
        bool changed;
        lock (told)
        {
            (LocalComputePolicy, bool) now;
            lock (gate)
            {
                now = (Policy, OtherFilesServe());
            }

            changed = now != lastTold;
            lastTold = now;
        }

        if (changed)
        {
            PolicyChanged?.Invoke();
        }
    }

    // Tells the policy once the load it follows has settled, whether on the card, the processor or not at all.
    private async Task<Loaded> Published(Task<Loaded> load)
    {
        try
        {
            return await load.ConfigureAwait(false);
        }
        finally
        {
            Publish();
        }
    }
}
