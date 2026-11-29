using TranslationPortal.Clock;
using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>
/// Which engines Directions still needs (the stamp entry: "An engine is released only when no utterance stamped with it
/// remains"): the effective selection, a selection or route being prepared, every utterance's stamp until it ends, a
/// stamp a capture start can still take, and every voice sample still being synthesized. After each event an engine
/// that has left that set is handed to the release the composition gave, once, on Directions' thread; it can join the
/// set again and leave it again.
/// </summary>
public sealed partial class DirectionsPart
{
    // A press is read and handed over at once, so one stamped before a later choice that has not arrived this long after
    // it is not coming. Should it arrive all the same, its utterance counts again and its engine serves it.
    private static readonly TimeSpan KeyReportLateness = TimeSpan.FromSeconds(1);

    private readonly HashSet<EngineName> enginesInUse = [];
    private IDisposable? engineUseWake;
    private Instant? engineUseWakeAt;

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
        HashSet<EngineName> inUse = [effectiveEngine, .. outgoing.StampedEngines(), .. incoming.StampedEngines(), .. SampledEngines()];
        if (preparingSelection is not null && document is not null)
        {
            inUse.Add(document.Engine);
        }

        if (preparingRoute is { } route)
        {
            inUse.Add(route.Engine.Name);
        }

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

        return inUse;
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
