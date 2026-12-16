using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    private EngineName effectiveEngine;
    private int effectiveEngineShared;
    private EnginePreparation? preparingSelection;
    private PreparedRoute? preparingRoute;
    private FailedPreparation? failedPreparation;

    /// <summary>
    /// The engine utterances are stamped with now, read off Directions' thread: the engine choice may always keep it, even
    /// while it is not ready, as the saved choice can be kept.
    /// </summary>
    internal EngineName EffectiveEngine => (EngineName)Volatile.Read(ref effectiveEngineShared);

    private void TakeEngineChoice(EngineName? savedBefore, EngineName saved)
    {
        if (savedBefore is null)
        {
            // The saved name is the initial selection. The run starts off, so a speech route still needs preparation.
            effectiveEngine = saved;
            Volatile.Write(ref effectiveEngineShared, (int)saved);
            return;
        }

        if (savedBefore == saved)
        {
            return;
        }

        AbandonSelectionPreparation();
        if (saved == effectiveEngine)
        {
            return;
        }

        if (engines.GetValueOrDefault(saved) is not { IsReady: true } engine)
        {
            ApplyEngineChoice(saved, null);
            return;
        }

        // An accepted request follows the new selection's preparation, including its result.
        if (preparingRoute is { } route)
        {
            AbandonRoutePreparation();
            preparingRoute = new PreparedRoute(engine, null, route.TestRequested, route.TranslatingRequested, route.IncomingRequested, route.ListeningRequested);
        }

        var attempt = new EnginePreparation();
        preparingSelection = attempt;
        attempt.Start(engine, thread.Post, failure =>
        {
            if (preparingSelection != attempt)
            {
                return;
            }

            preparingSelection = null;
            var ready = engine.IsReady;
            ApplyEngineChoice(saved, ready ? failure : null);
            if (preparingRoute is { TranslatingRequested: true } or { TestRequested: true })
            {
                DemandMicrophone();
            }

            Reconsider(preparedSelection: ready ? engine : null);
        });
    }

    private void ApplyEngineChoice(EngineName name, StepFailure? failure)
    {
        var at = clock.Now;
        effectiveEngine = name;
        Volatile.Write(ref effectiveEngineShared, (int)name);
        StartConversationGeneration(new ConversationSelection(ConversationEmptying.Engine, name, null, null));
        RememberPreparation(failure);
        RememberIncomingPreparation(failure);
        RememberOutgoingStamp(at);
        RememberIncomingStamp(at);
    }

    private void AdoptMissingPendingEngine()
    {
        if (preparingSelection is not null && !engines[document!.Engine].IsReady)
        {
            AbandonSelectionPreparation();
            ApplyEngineChoice(document.Engine, null);
        }
    }

    private void AbandonSelectionPreparation()
    {
        preparingSelection?.Abandon();
        preparingSelection = null;
    }

    /// <summary>A request that lacks something is refused before it can supersede another request (G21).</summary>
    private IntentAnswer Switch(OutgoingMode target)
    {
        if (target != OutgoingMode.Off)
        {
            // Audio's answer, not a report still on its way, decides whether the microphone is there (G21).
            DemandMicrophone();
        }

        var facts = Facts();
        var lacks = OutgoingNeeds.Lacks(target, facts);
        if (lacks != OutgoingLacks.None)
        {
            RefuseSwitch(target, lacks);
            Publish();
            return IntentAnswer.WithSetback(OutgoingNeeds.Describe(target, lacks));
        }

        if (target == OutgoingMode.Translating && target != mode)
        {
            PrepareRoute(isTest: false, facts.Engine!);
        }
        else
        {
            if (preparingRoute is { } pending)
            {
                pending.TranslatingRequested = false;
                if (target != mode)
                {
                    pending.TestRequested = false;
                }

                AbandonEmptyRoutePreparation(pending);
            }

            CommitSwitch(target);
        }

        return IntentAnswer.Yes;
    }

    private void PrepareRoute(bool isTest, IEngine engine)
    {
        var testRequested = isTest || preparingRoute is { TestRequested: true };
        // An accepted headphone test replaces a pending Translating switch (G6, G29); a pending test still survives
        // a later Translating request until Translating commits, in case VB-CABLE disappears during preparation (G21).
        var translatingRequested = !isTest;
        var incomingRequested = preparingRoute is { IncomingRequested: true };
        var listeningRequested = preparingRoute is { ListeningRequested: true };
        if (preparingRoute is { } existing
            && (existing.Attempt is null ? preparingSelection is not null : existing.Engine == engine))
        {
            existing.TestRequested = testRequested;
            existing.TranslatingRequested = translatingRequested;
        }
        else
        {
            BeginRoutePreparation(engine, testRequested, translatingRequested, incomingRequested, listeningRequested);
        }

        Publish();
    }

    private void PrepareIncomingRoute(IEngine engine)
    {
        var testRequested = preparingRoute is { TestRequested: true };
        var translatingRequested = preparingRoute is { TranslatingRequested: true };
        var listeningRequested = preparingRoute is { ListeningRequested: true };
        if (preparingRoute is { } existing
            && (existing.Attempt is null ? preparingSelection is not null : existing.Engine == engine))
        {
            existing.IncomingRequested = true;
        }
        else
        {
            BeginRoutePreparation(engine, testRequested, translatingRequested, incomingRequested: true, listeningRequested);
        }

        Publish();
    }

    private void PrepareListeningRoute(IEngine engine)
    {
        var testRequested = preparingRoute is { TestRequested: true };
        var translatingRequested = preparingRoute is { TranslatingRequested: true };
        var incomingRequested = preparingRoute is { IncomingRequested: true };
        if (preparingRoute is { } existing
            && (existing.Attempt is null ? preparingSelection is not null : existing.Engine == engine))
        {
            existing.ListeningRequested = true;
        }
        else
        {
            BeginRoutePreparation(engine, testRequested, translatingRequested, incomingRequested, listeningRequested: true);
        }
    }

    private void BeginRoutePreparation(
        IEngine engine, bool testRequested, bool translatingRequested, bool incomingRequested, bool listeningRequested)
    {
        AbandonRoutePreparation();
        var attempt = new EnginePreparation();
        var route = new PreparedRoute(engine, attempt, testRequested, translatingRequested, incomingRequested, listeningRequested);
        preparingRoute = route;
        attempt.Start(engine, thread.Post, failure =>
        {
            if (preparingRoute == route && (route.TranslatingRequested || route.TestRequested))
            {
                // Audio's answer, not a report still on its way, decides whether the microphone is there (G21).
                DemandMicrophone();
            }

            Reconsider();
            if (preparingRoute != route)
            {
                return;
            }

            if (failure is null)
            {
                RememberPreparation(null);
                RememberIncomingPreparation(null);
            }
            else
            {
                if (route.TranslatingRequested || route.TestRequested)
                {
                    RememberPreparation(failure);
                }

                if (route.IncomingRequested || route.ListeningRequested)
                {
                    RememberIncomingPreparation(failure);
                }
            }

            ActivateRoute(route, failure);
        });
    }

    private void ReconsiderRoutePreparation(OutgoingFacts facts, bool wentOff, IEngine? preparedSelection)
    {
        if (preparingRoute is not { } route)
        {
            return;
        }

        var routeFacts = route.Attempt is null && preparingSelection is not null
            ? facts with { Engine = route.Engine }
            : facts;
        var incomingRouteFacts = IncomingFactsNow();
        if (route.Attempt is null && preparingSelection is not null)
        {
            incomingRouteFacts = incomingRouteFacts with { Engine = route.Engine };
        }

        if (route.TestRequested && HeadphoneTestLacks(routeFacts) is var testLacks && testLacks != OutgoingLacks.None)
        {
            route.TestRequested = false;
            headphoneTestSetback = new HeadphoneTestSetback(Refused: true, testLacks);
        }

        if (route.TranslatingRequested && OutgoingNeeds.Lacks(OutgoingMode.Translating, routeFacts) is var translatingLacks
            && translatingLacks != OutgoingLacks.None)
        {
            route.TranslatingRequested = false;
            if (!wentOff)
            {
                RefuseSwitch(OutgoingMode.Translating, translatingLacks);
            }
        }

        if (route.IncomingRequested && IncomingNeeds.Lacks(incomingRouteFacts) is var incomingLacks
            && incomingLacks != IncomingLacks.None)
        {
            route.IncomingRequested = false;
            RefuseIncomingSwitch(incomingLacks);
        }

        if (route.ListeningRequested && !CanPrepareListening(incomingRouteFacts))
        {
            route.ListeningRequested = false;
        }

        if (AbandonEmptyRoutePreparation(route))
        {
            return;
        }

        if (route.Attempt is null && route.Engine == preparedSelection)
        {
            ActivateRoute(route, null);
        }
        else if (preparingSelection is null && (route.Attempt is null || route.Engine != facts.Engine))
        {
            BeginRoutePreparation(facts.Engine!, route.TestRequested, route.TranslatingRequested, route.IncomingRequested, route.ListeningRequested);
        }
    }

    private void ActivateRoute(PreparedRoute route, StepFailure? failure)
    {
        var translating = route.TranslatingRequested;
        var test = !translating && route.TestRequested;
        var incoming = route.IncomingRequested;
        var listening = route.ListeningRequested;

        // Clear each route's pending flag only as that route activates, so an intermediate Publish during shared
        // activation never reports Incoming or Listening as neither pending nor active (G21).
        route.TranslatingRequested = false;
        route.TestRequested = false;
        if (!incoming && !listening)
        {
            preparingRoute = null;
        }

        if (translating)
        {
            CommitSwitch(OutgoingMode.Translating, engineJustPrepared: route.Engine, preparationFailure: failure);
        }
        else if (test)
        {
            TurnHeadphoneTestOn();
        }

        if (preparingRoute == route)
        {
            route.IncomingRequested = false;
            if (!listening)
            {
                preparingRoute = null;
            }
        }

        if (incoming)
        {
            ActivateIncoming();
        }

        if (preparingRoute == route)
        {
            preparingRoute = null;
        }

        if (listening && !incomingOn)
        {
            ActivateListening();
        }
    }

    private bool AbandonEmptyRoutePreparation(PreparedRoute route)
    {
        if (route.TestRequested || route.TranslatingRequested || route.IncomingRequested || route.ListeningRequested)
        {
            return false;
        }

        AbandonRoutePreparation();
        return true;
    }

    private void AbandonRoutePreparation()
    {
        preparingRoute?.Attempt?.Abandon();
        preparingRoute = null;
    }

    private void RefuseSwitch(OutgoingMode target, OutgoingLacks lacks)
    {
        setback = new OutgoingSetback(target, Refused: true, lacks);
        PlayWarningSound();
    }

    private void CommitSwitch(OutgoingMode target, IEngine? engineJustPrepared = null, StepFailure? preparationFailure = null)
    {
        setback = null;
        if (Enter(target))
        {
            PlayModeSound(target);
            // Any committed switch by the user, off included: a run can start in pass-through without one (G25).
            UnlockListening(engineJustPrepared, preparationFailure);
        }

        Publish();
    }

    // Local models load while the local engine's selection or a route on it prepares, the same engine's included after an idle release.
    private bool LocalModelsPreparing() =>
        (preparingSelection is not null && document?.Engine.IsLocal() == true) || preparingRoute?.Engine.Name.IsLocal() == true;

    private void RememberPreparation(StepFailure? failure) =>
        failedPreparation = failure is null ? null : new FailedPreparation(failure);

    private void RememberIncomingPreparation(StepFailure? failure) =>
        incomingFailedPreparation = failure is null ? null : new FailedPreparation(failure);

    private sealed class PreparedRoute(
        IEngine engine, EnginePreparation? attempt, bool testRequested, bool translatingRequested, bool incomingRequested, bool listeningRequested)
    {
        public IEngine Engine { get; } = engine;
        public EnginePreparation? Attempt { get; } = attempt;
        public bool TestRequested { get; set; } = testRequested;
        public bool TranslatingRequested { get; set; } = translatingRequested;
        public bool IncomingRequested { get; set; } = incomingRequested;
        public bool ListeningRequested { get; set; } = listeningRequested;
    }
}
