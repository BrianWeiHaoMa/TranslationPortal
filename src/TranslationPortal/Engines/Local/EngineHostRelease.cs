namespace TranslationPortal.Engines;

/// <summary>
/// The release of the local models (TECHNICAL_SPECIFICATION T2 until measured): once Directions no longer needs the
/// local engine, its host process ends, so neither the models nor the card's memory stay held.
/// </summary>
internal sealed partial class LocalEngineHost
{
    /// <summary>
    /// Ends the current host, loaded or still loading, on this process's own account: its exit is not replaced and
    /// settles nothing about the builds, which the run keeps. The next <see cref="Prepare"/> or step starts a new host.
    /// Kills without waiting for the exit, so a caller on Directions' thread keeps its event order. Does nothing after
    /// <see cref="Shutdown"/> or during a removal.
    /// </summary>
    internal void Release()
    {
        HostProcess? ending;
        lock (gate)
        {
            if (shutDown || removing)
            {
                return;
            }

            ending = Detach();
        }

        ending?.End();
        Publish();
    }
}
