using TranslationPortal.Clock;
using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>
/// Which engines Directions still needs (the stamp entry: "An engine is released only when no utterance stamped with it
/// remains"): the effective selection, a selection or route being prepared, every utterance's stamp until it ends, a
/// stamp a capture start can still take, and every voice sample still being synthesized. After each event an engine
/// that has left that set is handed to the release the composition gave, once, on Directions' thread; it can join the
/// set again and leave it again. The local engine, selected but resting, stays in the set for ten minutes after the last
/// route, preparation, utterance, stamp or sample that needed it ends, so its models leave memory while the app rests (T2).
/// What was chosen for its next load applies without interrupting speech (G2): a model set chosen while a route is on
/// is loaded as soon as no utterance, sample or preparation needs the engine, and anything chosen for the next load
/// while no route is on lets the engine go at once instead of after the rest.
/// </summary>
public sealed partial class DirectionsPart
{
    // A press is read and handed over at once, so one stamped before a later choice that has not arrived this long after
    // it is not coming. Should it arrive all the same, its utterance counts again and its engine serves it.
    private static readonly TimeSpan KeyReportLateness = TimeSpan.FromSeconds(1);

    // Long enough that a pause between calls keeps the models loaded (G5), short enough that a resting app frees the card.
    private static readonly TimeSpan LocalEngineRest = TimeSpan.FromMinutes(10);

    private readonly HashSet<EngineName> enginesInUse = [];
    private Instant? localEngineRestingSince;
    private IDisposable? engineUseWake;
    private Instant? engineUseWakeAt;
    private Action? reloadsChanged;

    private void ReleaseUnusedEngines()
    {
        // Before the first settings document the selection is not yet known.
        if (release is null || document is null)
        {
            return;
        }

        var inUse = EnginesInUse(clock.Now, out var wakeAt);
        foreach (var name in enginesInUse.Where(name => !inUse.Contains(name)).ToList())
        {
            enginesInUse.Remove(name);
            release(name);
        }

        enginesInUse.UnionWith(inUse);
        WakeForEngineUse(wakeAt);
    }

    private HashSet<EngineName> EnginesInUse(Instant now, out Instant? wakeAt)
    {
        HashSet<EngineName> inUse = [.. outgoing.StampedEngines(), .. incoming.StampedEngines(), .. SampledEngines()];
        if (preparingSelection is not null && document is not null)
        {
            inUse.Add(document.Engine);
        }

        if (preparingStartup is { } startup)
        {
            inUse.Add(startup.Engine.Name);
        }

        if (preparingRoute is { } route)
        {
            inUse.Add(route.Engine.Name);
        }

        // An utterance captured, in its steps, waiting or voicing, a sample, or a preparation: work a reload would cut.
        var effectiveWorking = inUse.Contains(effectiveEngine);

        wakeAt = null;
        foreach (var (stamp, until) in stamps.Intervals())
        {
            if (stamp.Utterance is not { } utterance)
            {
                continue;
            }

            // A working detector forgets every stamp it can no longer start an utterance in, and starts none before open
            // mic began; a press can arrive late.
            if (until is not { } superseded
                || (openMicSince is { } since && superseded > since && speechDetectionFailure is null))
            {
                inUse.Add(utterance.Engine.Name);
            }
            else if (superseded + KeyReportLateness > now)
            {
                inUse.Add(utterance.Engine.Name);
                var due = superseded + KeyReportLateness;
                wakeAt = wakeAt is { } earlier && earlier < due ? earlier : due;
            }
        }

        foreach (var (stamp, until) in incomingStamps.Intervals())
        {
            if (stamp.Utterance is not { } utterance)
            {
                continue;
            }

            if (until is not { } || ((incomingOn || listeningActive) && incomingSpeechDetectionFailure is null))
            {
                inUse.Add(utterance.Engine.Name);
            }
        }

        KeepEffectiveEngine(inUse, effectiveWorking, now, ref wakeAt);
        return inUse;
    }

    /// <summary>
    /// The selection stays in use, except the local engine once nothing has needed it for <see cref="LocalEngineRest"/>:
    /// no speech route on or being prepared, and none of the work already counted in <paramref name="inUse"/>. With
    /// <paramref name="busy"/> false, nothing in flight needs its loaded models: a pending reload is acted on.
    /// </summary>
    private void KeepEffectiveEngine(HashSet<EngineName> inUse, bool busy, Instant now, ref Instant? wakeAt)
    {
        var routeOn = mode == OutgoingMode.Translating || HeadphoneTestActive || incomingOn || listeningActive;
        var working = routeOn || inUse.Contains(effectiveEngine);
        if (effectiveEngine.IsLocal() && !busy && engines.GetValueOrDefault(effectiveEngine) is IEngineReloads reloads)
        {
            if (routeOn && reloads.SetSwitchPending)
            {
                // Between utterances: the next one is served by the chosen set, the recent conversation kept (G1, G24).
                reloads.Reload();
            }
            else if (!working && reloads.ReloadPending)
            {
                // Nothing would use the loaded models before the choice applies, so the rest is over (T2, G2).
                localEngineRestingSince = now - LocalEngineRest;
            }
        }

        if (!effectiveEngine.IsLocal() || working)
        {
            localEngineRestingSince = null;
            inUse.Add(effectiveEngine);
            return;
        }

        localEngineRestingSince ??= now;
        var due = localEngineRestingSince.Value + LocalEngineRest;
        if (due > now)
        {
            inUse.Add(effectiveEngine);
            wakeAt = wakeAt is { } earlier && earlier < due ? earlier : due;
        }
    }

    // Directions abandons a stale startup warmup and judges the engines in use after every event.
    private void WatchEngineReloads()
    {
        reloadsChanged = () => thread.Post(OnEngineReloadsChanged);
        foreach (var reloads in engines.Values.OfType<IEngineReloads>())
        {
            reloads.ReloadsChanged += reloadsChanged;
        }
    }

    private void UnwatchEngineReloads()
    {
        foreach (var reloads in engines.Values.OfType<IEngineReloads>())
        {
            reloads.ReloadsChanged -= reloadsChanged;
        }
    }

    private void WakeForEngineUse(Instant? at)
    {
        if (at == engineUseWakeAt)
        {
            return;
        }

        engineUseWake?.Dispose();
        engineUseWake = null;
        engineUseWakeAt = at;
        if (at is { } due)
        {
            // The posted event is empty: the thread judges the engines in use after it, as after every event.
            engineUseWake = clock.WakeAt(due, () => thread.Post(() => { }));
        }
    }
}
