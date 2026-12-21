using TranslationPortal.Clock;
using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>
/// One capture-completion ordering rule shared across both directions on Directions' thread (R1, G5, G7, G12, G13,
/// G17, G24, G25, G27):
/// <list type="bullet">
/// <item>An outgoing cloud spoken utterance, or a typed utterance on any engine, waits on <see cref="IClock"/> up to
/// <see cref="IncomingContextGrace"/> before snapshotting <see cref="RecentConversation"/> and starting translation
/// whenever an eligible same-generation incoming utterance that completed capture at or before it is still awaiting
/// recognition completion; spoken local-engine utterances insert zero timer wait (G5).</item>
/// <item>A <see cref="IncomingUtterance.ListeningOnly"/> utterance (never voiced or same-language Incoming) that
/// completed capture after an earlier-captured outgoing utterance is already in <see cref="UtterancePhase.InSteps"/>
/// defers dispatching recognition until that outgoing utterance finishes synthesis (without waiting for page
/// acknowledgment or playback) or leaves steps via failure, withdrawal, skip, or cancel.</item>
/// </list>
/// Waiting requires <c>incomingOrder &lt;= outgoingOrder</c> and deferral requires <c>outgoingOrder &lt; incomingOrder</c>
/// under one strictly monotonic sequence, so the two sets are disjoint and cannot deadlock.
/// </summary>
internal sealed class CallTurnCoordination(RecentConversation conversation)
{
    /// <summary>Maximum wait on <see cref="IClock"/> for an eligible earlier-captured incoming recognition before translation.</summary>
    internal static readonly TimeSpan IncomingContextGrace = TimeSpan.FromMilliseconds(1000);

    private long captureCompletionSequence;
    private OutgoingUtterances? outgoing;
    private IncomingUtterances? incoming;

    public void Attach(OutgoingUtterances outgoingUtterances, IncomingUtterances incomingUtterances)
    {
        outgoing = outgoingUtterances;
        incoming = incomingUtterances;
    }

    public long NextCaptureOrder() => ++captureCompletionSequence;

    /// <summary>
    /// Whether <paramref name="utterance"/> should wait before snapshotting conversation memory and starting translation.
    /// Spoken local-engine utterances never wait (G5); same-language profiles never translate (G17); zero memory length
    /// or mismatched generations never wait (G24).
    /// </summary>
    public bool ShouldWaitForIncomingContext(OutgoingUtterance utterance) =>
        (utterance.Typed || !utterance.Stamp.Engine.Name.IsLocal())
        && !utterance.Stamp.Profile.IsSameLanguage
        && conversation.Length > 0
        && utterance.Stamp.ConversationGeneration == conversation.Generation
        && incoming is not null
        && incoming.HasEligibleRecognitionAtOrBefore(utterance.Stamp.ConversationGeneration, utterance.CaptureCompletedOrder);

    /// <summary>
    /// Whether <paramref name="utterance"/> must defer dispatching recognition behind an earlier-captured outgoing
    /// utterance currently running its steps on the same engine (never voiced or same-language Incoming).
    /// </summary>
    public bool ShouldDeferListening(IncomingUtterance utterance) =>
        utterance.ListeningOnly
        && outgoing is not null
        && outgoing.HasEarlierActiveStep(utterance.CaptureCompletedOrder, utterance.Stamp.Engine.Name);

    public long? NextDeferredListeningOrder() => incoming?.NextDeferredListeningOrder();

    public void ResumeDeferredListening() => incoming?.ResumeDeferredListening();
}

internal sealed partial class OutgoingUtterances
{
    private ContextWait? contextWait;
    private long contextWaitToken;

    /// <summary>Whether an outgoing utterance on <paramref name="engine"/> that completed capture strictly before <paramref name="incomingCaptureOrder"/> is currently in steps.</summary>
    public bool HasEarlierActiveStep(long incomingCaptureOrder, EngineName engine) =>
        inOrder.Any(utterance =>
            utterance.Phase == UtterancePhase.InSteps
            && utterance.Stamp.Engine.Name == engine
            && utterance.CaptureCompletedOrder < incomingCaptureOrder);

    /// <summary>Re-evaluates an active pre-translation context wait after incoming or conversation state changed.</summary>
    public void ReconsiderContextWait()
    {
        if (contextWait is not { } active)
        {
            return;
        }

        if (active.Utterance.Abandon.IsCancellationRequested || !inOrder.Contains(active.Utterance))
        {
            ClearContextWait();
            return;
        }

        if (coordination.ShouldWaitForIncomingContext(active.Utterance))
        {
            return;
        }

        ClearContextWait();
        if (!SkipIfLate(active.Utterance))
        {
            StartTranslate(active.Utterance, active.Text);
        }

        WakeAtNextLatestStart();
    }

    private bool IsWaitingForContext(OutgoingUtterance utterance) => contextWait?.Utterance == utterance;

    private void ClearContextWait()
    {
        if (contextWait is not { } active)
        {
            return;
        }

        contextWait = null;
        active.Wake?.Dispose();
    }

    private void ClearContextWaitIf(OutgoingUtterance utterance)
    {
        if (contextWait?.Utterance == utterance)
        {
            ClearContextWait();
        }
    }

    private void TranslateOrWaitForContext(OutgoingUtterance utterance, string text)
    {
        if (!coordination.ShouldWaitForIncomingContext(utterance))
        {
            StartTranslate(utterance, text);
            return;
        }

        var graceAt = clock.Now + CallTurnCoordination.IncomingContextGrace;
        var token = ++contextWaitToken;
        IDisposable? graceWake = null;
        // Strictly bound the wait at LatestStart (G27): if the grace deadline falls past LatestStart, WakeAtNextLatestStart
        // expires the utterance at LatestStart + 1 tick instead of starting translation after the limit.
        if (utterance.LatestStart is not { } latest || graceAt <= latest)
        {
            graceWake = clock.WakeAt(graceAt, () => handBack(() => ContextWaitExpired(token)));
        }

        contextWait = new ContextWait(token, utterance, text, graceWake);
        WakeAtNextLatestStart();
    }

    private void ContextWaitExpired(long token)
    {
        if (contextWait is not { } active || active.Token != token)
        {
            return;
        }

        ClearContextWait();
        if (active.Utterance.Abandon.IsCancellationRequested || !inOrder.Contains(active.Utterance))
        {
            return;
        }

        if (!SkipIfLate(active.Utterance))
        {
            StartTranslate(active.Utterance, active.Text);
        }

        WakeAtNextLatestStart();
    }

    private long? NextCapturedOrder() => NextCaptured()?.CaptureCompletedOrder;

    /// <summary>
    /// After an outgoing utterance leaves <see cref="UtterancePhase.InSteps"/>, resumes deferred listening and advances
    /// the outgoing queue in capture-completion order so an earlier-captured listening chunk dispatches before a later
    /// outgoing utterance, while an earlier outgoing utterance keeps a later listening chunk deferred.
    /// </summary>
    private void AdvanceAfterStepExit()
    {
        var nextOutgoingOrder = NextCapturedOrder();
        var nextDeferredListeningOrder = coordination.NextDeferredListeningOrder();
        if (nextDeferredListeningOrder is { } listeningOrder
            && (nextOutgoingOrder is not { } outgoingOrder || listeningOrder < outgoingOrder))
        {
            coordination.ResumeDeferredListening();
            StartNextSteps();
        }
        else
        {
            StartNextSteps();
            coordination.ResumeDeferredListening();
        }
    }

    private sealed record ContextWait(long Token, OutgoingUtterance Utterance, string Text, IDisposable? Wake);
}

internal sealed partial class IncomingUtterances
{
    /// <summary>
    /// Whether any incoming utterance of <paramref name="generation"/> that completed capture at or before
    /// <paramref name="outgoingCaptureOrder"/> is still awaiting recognition completion.
    /// </summary>
    public bool HasEligibleRecognitionAtOrBefore(long generation, long outgoingCaptureOrder) =>
        inOrder.Any(utterance =>
            utterance.Phase is UtterancePhase.Captured or UtterancePhase.InSteps
            && !utterance.RecognitionCompleted
            && utterance.Stamp.ConversationGeneration == generation
            && utterance.CaptureCompletedOrder <= outgoingCaptureOrder);

    /// <summary>The capture order of the oldest queued <see cref="IncomingUtterance.ListeningOnly"/> chunk awaiting dispatch, if any.</summary>
    public long? NextDeferredListeningOrder() =>
        NextCaptured() is { ListeningOnly: true } next ? next.CaptureCompletedOrder : null;

    /// <summary>Dispatches deferred <see cref="IncomingUtterance.ListeningOnly"/> recognition when no earlier outgoing step remains active.</summary>
    public void ResumeDeferredListening()
    {
        StartNextSteps();
        WakeAtNextLatestStart();
    }
}
