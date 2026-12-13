namespace TranslationPortal.Engines;

/// <summary>The models a host loads: the recognition model's path, the translation model's and the voice files, if any.</summary>
internal sealed record HostModels(string Recognition, string? Translation, LocalVoiceFiles? Voice)
{
    /// <summary>Whether a host loading <paramref name="other"/> opens the same model files; each voice file sits beside its model.</summary>
    internal bool SameFiles(HostModels? other) =>
        other is not null && (Recognition, Translation, Voice?.Model) == (other.Recognition, other.Translation, other.Voice?.Model);
}

/// <summary>
/// The handoff from one host to the next: a new host starts only once every earlier one has exited, so two never hold the
/// models, or the card's memory, at once (R6, S10); and a switch to another model set's files waits for the steps in
/// flight on the serving host before it ends.
/// </summary>
internal sealed partial class LocalEngineHost
{
    /// <summary>Whether the current host, serving or still loading, was started on other files than the next host will load (<see cref="Retarget"/>).</summary>
    internal bool SetSwitchPending
    {
        get
        {
            lock (gate)
            {
                return OtherFilesServe();
            }
        }
    }

    // Under the gate. Read from the current host, never kept apart: a release, removal, shutdown or switch back clears it.
    private bool OtherFilesServe() => current is not null && !models.SameFiles(current.Models);

    /// <summary>
    /// The next host loads <paramref name="next"/>. The serving host, if any, keeps serving until <see cref="Reload"/>,
    /// <see cref="Release"/> or its exit; nothing in flight is stopped.
    /// </summary>
    internal void Retarget(HostModels next)
    {
        lock (gate)
        {
            if (models.SameFiles(next))
            {
                return;
            }

            models = next;
        }

        Publish();
    }

    /// <summary>Whether a host still running was started on other model files than the next host will load.</summary>
    internal bool HoldsOtherFiles
    {
        get
        {
            lock (gate)
            {
                return live.Any(host => !models.SameFiles(host.Models));
            }
        }
    }

    /// <summary>
    /// After <see cref="Retarget"/>: the serving host stops being current, so the next step loads the new files in a new
    /// host, which starts once this one has exited; this one ends once each step being sent to it or awaited on it has
    /// answered. Does nothing, and is false, when no reload is pending, after <see cref="Shutdown"/>, or during a removal.
    /// </summary>
    internal bool Reload()
    {
        HostProcess? ending;
        Task drained = Task.CompletedTask;
        lock (gate)
        {
            if (!OtherFilesServe() || shutDown || removing)
            {
                return false;
            }

            ending = Detach();
            if (ending is { Asking: > 0 })
            {
                ending.Drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
                drained = ending.Drained.Task;
            }
        }

        if (ending is not null)
        {
            _ = drained.ContinueWith(_ => ending.End(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        Publish();
        return true;
    }

    // Under the gate, as a step on host has its answer or none: the last one ends a reload's drain.
    private static void Answered(HostProcess host)
    {
        if (--host.Asking == 0)
        {
            host.Drained?.TrySetResult();
        }
    }

    private void OnExited(HostProcess host)
    {
        lock (gate)
        {
            // A host that was serving is replaced and loaded at once, so the next step does not wait for the load to start.
            // One that exits while loading is not: that load ends on the CPU builds when the card was allowed and this
            // process did not end it, and otherwise fails, and the next step tries again. A removal clears current, so a
            // host it ends is not replaced. A serving host's own exit counts toward the card's fallback even when a release
            // had already detached it: the release came too late to end it.
            if (host.Serving && !host.EndedHere)
            {
                builds.HostExitedUnexpectedly(host.Launch);
            }

            if (!shutDown && host.Serving && current == host)
            {
                loading = StartLoad();
            }
        }

        Publish();
    }

    // Under the gate. A host still exiting is waited for first, bounded: one that does not exit in time fails this load,
    // and stays among the live ones, instead of a second running beside it.
    private Task<Loaded> StartLoad()
    {
        if (live.Count == 0)
        {
            return StartHost() is { } host ? Task.Run(() => Published(LoadOn(host))) : Task.FromResult(new Loaded(null, CouldNotStart));
        }

        var prior = live.ToList();
        var started = generation;
        // The host it replaces is current no longer, so its exit, or a step finding it exited, schedules no second start.
        current = null;
        return Task.Run(async () =>
        {
            var exited = await Exited(prior).ConfigureAwait(false);
            HostProcess? host;
            lock (gate)
            {
                if (!exited || shutDown || removing || generation != started)
                {
                    return new Loaded(null, removing ? BeingRemoved : StepFailure.EngineStopped);
                }

                host = StartHost();
            }

            return host is null ? new Loaded(null, CouldNotStart) : await Published(LoadOn(host)).ConfigureAwait(false);
        });
    }

    // Whether every one of hosts exited, the operating system's process gone, within the wait.
    private async Task<bool> Exited(IReadOnlyCollection<HostProcess> hosts)
    {
        var all = Task.WhenAll(hosts.Select(host => host.Ended));
        await Task.WhenAny(all, Task.Delay(exitWait)).ConfigureAwait(false);
        return all.IsCompleted;
    }
}
