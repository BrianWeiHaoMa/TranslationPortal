using System.Collections.Immutable;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

/// <summary>
/// Call-app tracking and process-loopback capture (Composition Audio, G13, G14, G21, G25, P2, S1, S14).
/// Presence and selectable running programs are tracked continuously without opening loopback; process loopback is
/// opened only while <see cref="OpenCallAppCapture"/>'s lease is held open.
/// </summary>
public sealed partial class AudioRouter
{
    private static readonly TimeSpan IdleProcessPoll = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan CaptureProcessPoll = TimeSpan.FromMilliseconds(100);

    private CallAppChoice? callAppChosen;
    private CallAppPresenceReport? callAppReported;
    private long? callAppStreamReported;
    private CallAppListing? listedCallApps;
    private (CallAppChoice Stored, string NewPath)? relocationReported;
    private CallAppSession? callAppSession;
    private List<CallAppRootLink> retiredCallAppRoots = [];
    private long lastCallAppStream;
    private IDisposable? callAppPoll;

    /// <summary>
    /// The call app the user chose, from each settings document; null when none is. Answers with its presence and
    /// tracks changes across starts and exits without opening process-loopback capture.
    /// </summary>
    public void ChooseCallApp(CallAppChoice? choice)
    {
        lock (deviceGate)
        {
            List<CallAppRootLink>? retiredStreams = null;
            lock (stateGate)
            {
                if (shutDown)
                {
                    return;
                }

                if (choice != callAppChosen)
                {
                    callAppChosen = choice;
                    callAppReported = null;
                    callAppStreamReported = null;
                    relocationReported = null;
                    if (callAppSession is not null)
                    {
                        retiredStreams = EndCallAppSessionLocked(reportLost: true);
                    }
                }
            }

            DisposeRootLinks(retiredStreams);
            ReconcileCallApp(answer: true);
        }

        outbox.Drain();
    }

    /// <summary>
    /// Opens include-tree process-loopback capture on the chosen call app's verified root process trees and keeps it
    /// reconciled across live root starts and exits until disposed. Returns null if no call app is chosen, it is
    /// missing or started TranslationPortal, Audio is shut down, or Windows refuses to open capture.
    /// </summary>
    public CallAppCapture? OpenCallAppCapture()
    {
        CallAppCapture? lease = null;
        lock (deviceGate)
        {
            var choice = PrepareCallAppCaptureChoice();
            if (choice is null)
            {
                return null;
            }

            var snapshot = new CallAppProcesses(edge.RunningProcesses(), edge.CurrentProcessId);
            var evaluation = snapshot.Evaluate(choice);
            if (evaluation.State != CallAppState.Present)
            {
                // A change can precede Windows' notification. Report the reason from the snapshot that refused capture.
                lock (stateGate)
                {
                    ReportCallAppPresenceLocked(new(choice, evaluation.State), null, answer: false, snapshot.Listing());
                }
            }
            else if (!evaluation.Roots.IsEmpty)
            {
                var session = new CallAppSession(choice, Interlocked.Increment(ref lastCallAppStream), edge.Clock.Now);
                if (TryStartInitialRoots(session, evaluation.Roots))
                {
                    ArmCallAppPoll();
                    lease = new CallAppCapture(choice, session.StreamNumber, () => CloseCallAppCapture(session));
                }
            }
        }

        outbox.Drain();
        return lease;
    }

    private CallAppChoice? PrepareCallAppCaptureChoice()
    {
        lock (stateGate)
        {
            if (shutDown)
            {
                return null;
            }

            if (callAppSession is not null)
            {
                throw new InvalidOperationException("The call app's capture is already open.");
            }

            return callAppChosen;
        }
    }

    private bool TryStartInitialRoots(CallAppSession session, ImmutableArray<ProcessIdentity> roots)
    {
        var opened = new List<CallAppRootLink>();
        foreach (var root in roots)
        {
            var link = new CallAppRootLink(session, root, CallAppRootCaptured, CallAppRootFailed);
            if (Open(() => edge.OpenProcessLoopback(root, link)) is not { } stream)
            {
                DisposeRootLinks(opened);
                return false;
            }

            link.Stream = stream;
            opened.Add(link);
        }

        lock (stateGate)
        {
            if (shutDown || callAppChosen != session.Choice)
            {
                session.Ended = true;
                DisposeRootLinks(opened);
                return false;
            }

            foreach (var link in opened)
            {
                session.Roots[link.Process] = link;
                session.Mix.Attach(link.Process);
            }

            callAppSession = session;
        }

        var startFailed = false;
        foreach (var link in opened)
        {
            try
            {
                link.Stream!.Start();
            }
            catch (AudioEdgeException)
            {
                startFailed = true;
                break;
            }
        }

        List<CallAppRootLink>? toDispose = null;
        lock (stateGate)
        {
            if (startFailed || callAppSession != session || session.Ended)
            {
                toDispose = callAppSession == session ? EndCallAppSessionLocked(reportLost: false) : opened;
            }
            else
            {
                // Publish the active stream ID and admit packets only once every initial root has started cleanly.
                session.Active = true;
                ReportCallAppPresenceLocked(new CallAppPresenceReport(session.Choice, CallAppState.Present), session.StreamNumber, answer: false);
                return true;
            }
        }

        DisposeRootLinks(toDispose);
        return false;
    }

    private void StartCallAppTracking()
    {
        edge.ProcessesChanged += ProcessesChanged;
        lock (deviceGate)
        {
            ReconcileCallApp(answer: false);
            ArmCallAppPoll();
        }
    }

    private void ShutdownCallApp(out List<CallAppRootLink>? openRoots)
    {
        edge.ProcessesChanged -= ProcessesChanged;
        lock (stateGate)
        {
            callAppPoll?.Dispose();
            callAppPoll = null;
            callAppChosen = null;
            var toDispose = TakeRetiredRootsLocked();
            if (callAppSession is not null)
            {
                toDispose.AddRange(EndCallAppSessionLocked(reportLost: false));
            }

            openRoots = toDispose.Count > 0 ? toDispose : null;
        }
    }

    private void CloseCallAppCapture(CallAppSession session)
    {
        List<CallAppRootLink>? toDispose = null;
        lock (deviceGate)
        {
            lock (stateGate)
            {
                if (callAppSession == session)
                {
                    toDispose = EndCallAppSessionLocked(reportLost: false);
                    if (callAppChosen == session.Choice && callAppReported is { IsPresent: true })
                    {
                        ReportCallAppPresenceLocked(callAppReported, null, answer: false);
                    }
                }
            }

            DisposeRootLinks(toDispose);
            if (!IsShutDown())
            {
                ArmCallAppPoll();
            }
        }

        outbox.Drain();
    }

    internal void ProcessesChanged()
    {
        lock (deviceGate)
        {
            ReconcileCallApp(answer: false);
        }

        outbox.Drain();
    }

    private void ArmCallAppPoll()
    {
        lock (stateGate)
        {
            callAppPoll?.Dispose();
            callAppPoll = null;
            if (shutDown)
            {
                return;
            }

            var interval = callAppSession is not null ? CaptureProcessPoll : IdleProcessPoll;
            callAppPoll = edge.Clock.WakeAt(edge.Clock.Now + interval, OnCallAppPoll);
        }
    }

    private void OnCallAppPoll()
    {
        lock (deviceGate)
        {
            if (IsShutDown())
            {
                return;
            }

            ReconcileCallApp(answer: false);
            lock (stateGate)
            {
                if (callAppSession is { Active: true, Ended: false } active)
                {
                    PostCallAppBlocksLocked(active.Mix.FlushThrough(edge.Clock.Now));
                }
            }

            ArmCallAppPoll();
        }

        outbox.Drain();
    }

    private void ReconcileCallApp(bool answer)
    {
        if (IsShutDown())
        {
            return;
        }

        var snapshot = new CallAppProcesses(edge.RunningProcesses(), edge.CurrentProcessId);
        var listing = snapshot.Listing();

        CallAppChoice? choice;
        CallAppSession? session;
        List<CallAppRootLink> toDispose;
        lock (stateGate)
        {
            choice = callAppChosen;
            if (choice is null)
            {
                ReportCallAppPresenceLocked(null, null, answer: false, listing);
            }
            session = callAppSession;
            toDispose = TakeRetiredRootsLocked();
        }

        if (choice is null)
        {
            DisposeRootLinks(toDispose);
            return;
        }

        var evaluation = snapshot.Evaluate(choice);
        if (session is not null && session.Choice == choice)
        {
            if (evaluation.State != CallAppState.Present || evaluation.Roots.IsEmpty)
            {
                lock (stateGate)
                {
                    if (callAppSession == session)
                    {
                        ReportCallAppPresenceLocked(new(choice, evaluation.State), null, answer: false, listing);
                        toDispose.AddRange(EndCallAppSessionLocked(reportLost: true));
                    }
                }
            }
            else
            {
                ReconcileSessionRoots(session, evaluation.Roots, toDispose);
            }
        }

        DisposeRootLinks(toDispose);

        lock (stateGate)
        {
            if (shutDown || callAppChosen != choice)
            {
                return;
            }

            var activeStream = callAppSession is { Active: true, Ended: false } active && active.Choice == choice
                ? active.StreamNumber
                : (long?)null;
            ReportCallAppPresenceLocked(new CallAppPresenceReport(choice, evaluation.State), activeStream, answer, listing);
            ReportRelocationLocked(choice, evaluation.RelocationPath);
        }
    }

    private void ReconcileSessionRoots(
        CallAppSession session,
        ImmutableArray<ProcessIdentity> wantedRoots,
        List<CallAppRootLink> toDispose)
    {
        var wanted = wantedRoots.ToHashSet();
        var toOpen = new List<ProcessIdentity>();

        lock (stateGate)
        {
            if (callAppSession != session || session.Ended)
            {
                return;
            }

            foreach (var (identity, link) in session.Roots.ToList())
            {
                if (!wanted.Contains(identity))
                {
                    session.Roots.Remove(identity);
                    toDispose.Add(link);
                    PostCallAppBlocksLocked(session.Mix.Detach(identity));
                }
                else if (link.Failed)
                {
                    toDispose.AddRange(EndCallAppSessionLocked(reportLost: true));
                    return;
                }
            }

            foreach (var identity in wantedRoots)
            {
                if (!session.Roots.ContainsKey(identity))
                {
                    toOpen.Add(identity);
                }
            }
        }

        foreach (var identity in toOpen)
        {
            if (!TryAttachNewRoot(session, identity, toDispose) && IsStillRunning(identity))
            {
                lock (stateGate)
                {
                    if (callAppSession == session)
                    {
                        toDispose.AddRange(EndCallAppSessionLocked(reportLost: true));
                    }
                }

                return;
            }
        }
    }

    private bool TryAttachNewRoot(CallAppSession session, ProcessIdentity identity, List<CallAppRootLink> toDispose)
    {
        var link = new CallAppRootLink(session, identity, CallAppRootCaptured, CallAppRootFailed);
        if (Open(() => edge.OpenProcessLoopback(identity, link)) is not { } stream)
        {
            return false;
        }

        link.Stream = stream;
        var attached = false;
        lock (stateGate)
        {
            if (callAppSession == session && !session.Ended && !session.Roots.ContainsKey(identity))
            {
                session.Roots[identity] = link;
                session.Mix.Attach(identity);
                attached = true;
            }
        }

        if (!attached)
        {
            toDispose.Add(link);
            return true;
        }

        try
        {
            stream.Start();
            return true;
        }
        catch (AudioEdgeException)
        {
            lock (stateGate)
            {
                if (session.Roots.Remove(identity))
                {
                    PostCallAppBlocksLocked(session.Mix.Detach(identity));
                }
            }

            toDispose.Add(link);
            return false;
        }
    }

    private bool IsStillRunning(ProcessIdentity identity) =>
        edge.RunningProcesses()?.Any(p => p.ProcessId == identity.ProcessId && p.CreatedAtTicks == identity.CreatedAtTicks) == true;

    private void CallAppRootCaptured(CallAppRootLink link, ReadOnlySpan<float> frames, Instant firstFrame)
    {
        lock (stateGate)
        {
            if (shutDown || link.Failed || callAppSession != link.Session || !link.Session.Active || link.Session.Ended)
            {
                return;
            }

            if (!link.Session.Roots.TryGetValue(link.Process, out var active) || active != link)
            {
                return;
            }

            PostCallAppBlocksLocked(link.Session.Mix.Take(link.Process, link.Stream!.Format, frames, firstFrame));
        }

        outbox.Drain();
    }

    private void CallAppRootFailed(CallAppRootLink link)
    {
        // Never take deviceGate or dispose streams here: the edge may hold its own lock during this callback.
        lock (stateGate)
        {
            if (shutDown || link.Failed || callAppSession != link.Session || link.Session.Ended)
            {
                return;
            }

            if (!link.Session.Roots.TryGetValue(link.Process, out var active) || active != link)
            {
                return;
            }

            link.Failed = true;
            var otherHealthy = link.Session.Roots.Values.Any(root => root != link && !root.Failed);
            if (!otherHealthy)
            {
                retiredCallAppRoots.AddRange(EndCallAppSessionLocked(reportLost: link.Session.Active));
                if (callAppChosen == link.Session.Choice && callAppReported is not null)
                {
                    ReportCallAppPresenceLocked(callAppReported, null, answer: false);
                }
            }
            else
            {
                PostCallAppBlocksLocked(link.Session.Mix.Detach(link.Process));
            }
        }

        outbox.Drain();
    }

    private List<CallAppRootLink> TakeRetiredRootsLocked()
    {
        if (retiredCallAppRoots.Count == 0)
        {
            return [];
        }

        var retired = retiredCallAppRoots;
        retiredCallAppRoots = [];
        return retired;
    }

    private List<CallAppRootLink> EndCallAppSessionLocked(bool reportLost)
    {
        var session = callAppSession!;
        callAppSession = null;
        session.Ended = true;
        var links = session.Roots.Values.ToList();
        session.Roots.Clear();
        if (reportLost)
        {
            var choice = session.Choice;
            var stream = session.StreamNumber;
            outbox.Post(listener => listener.CallAppCaptureLost(choice, stream));
        }

        return links;
    }

    private void PostCallAppBlocksLocked(List<CapturedBlock> blocks)
    {
        foreach (var block in blocks)
        {
            var captured = block;
            outbox.Post(listener => listener.CallAppCaptured(captured));
        }
    }

    private void ReportCallAppPresenceLocked(
        CallAppPresenceReport? report, long? stream, bool answer, CallAppListing? listing = null)
    {
        var changed = answer || callAppReported != report || callAppStreamReported != stream;
        callAppReported = report;
        callAppStreamReported = stream;

        // Publish the chooser and readiness together so neither can contradict the same process snapshot.
        if (listing is not null && (listedCallApps is null || listing.VerificationFailed != listedCallApps.VerificationFailed
            || !listing.Selectable.SequenceEqual(listedCallApps.Selectable)
            || !listing.Unverified.SequenceEqual(listedCallApps.Unverified)))
        {
            listedCallApps = listing;
            outbox.Post(listener => listener.CallAppSnapshotChanged(listing, changed ? report : null, stream));
        }
        else if (changed && report is not null)
        {
            outbox.Post(listener => listener.CallAppPresenceChanged(report, stream));
        }
    }

    private void ReportRelocationLocked(CallAppChoice stored, string? newPath)
    {
        if (newPath is null)
        {
            relocationReported = null;
            return;
        }

        var candidate = (stored, newPath);
        if (relocationReported is { } previous
            && previous.Stored == stored
            && string.Equals(previous.NewPath, newPath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        relocationReported = candidate;
        outbox.Post(listener => listener.CallAppRelocationSuggested(stored, newPath));
    }

    private static void DisposeRootLinks(List<CallAppRootLink>? links)
    {
        if (links is null)
        {
            return;
        }

        foreach (var link in links)
        {
            link.Stream?.Dispose();
        }
    }
}
