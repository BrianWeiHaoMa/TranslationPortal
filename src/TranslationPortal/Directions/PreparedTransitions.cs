using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    private EngineName effectiveEngine;
    private EnginePreparation? preparingSelection;
    private PreparedRoute? preparingRoute;
    private FailedPreparation? failedPreparation;

    private void TakeEngineChoice(EngineName? savedBefore, EngineName saved)
    {
        if (savedBefore is null)
        {
            // The saved name is the initial selection. The run starts off, so a speech route still needs preparation.
            effectiveEngine = saved;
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
            preparingRoute = new PreparedRoute(engine, null, route.TestRequested, route.TranslatingRequested);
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
            Reconsider(preparedSelection: ready ? engine : null);
        });
    }

    private void ApplyEngineChoice(EngineName name, StepFailure? failure)
    {
        var at = clock.Now;
        effectiveEngine = name;
        conversation.StartGeneration();
        RememberPreparation(failure);
        RememberOutgoingStamp(at);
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
        var facts = Facts();
        var lacks = OutgoingNeeds.Lacks(target, facts);
        if (lacks != OutgoingLacks.None)
        {
            RefuseSwitch(target, lacks);
            Publish();
            return IntentAnswer.No(OutgoingNeeds.Describe(target, lacks));
        }

        if (target == OutgoingMode.Translating && target != mode)
        {
            PrepareRoute(isTest: false, facts.Engine!);
        }
        else
        {
            if (target != mode)
            {
                AbandonRoutePreparation();
            }
            else if (preparingRoute is { } pending)
            {
                pending.TranslatingRequested = false;
                AbandonEmptyRoutePreparation(pending);
            }

            CommitSwitch(target);
        }

        return IntentAnswer.Yes;
    }

    private void PrepareRoute(bool isTest, IEngine engine)
    {
        var testRequested = isTest || preparingRoute is { TestRequested: true };
        var translatingRequested = !isTest || preparingRoute is { TranslatingRequested: true };
        if (preparingRoute is { } existing
            && (existing.Attempt is null ? preparingSelection is not null : existing.Engine == engine))
        {
            // Both requests need the same preparation. A test stays pending until the mode switch takes effect.
            existing.TestRequested = testRequested;
            existing.TranslatingRequested = translatingRequested;
        }
        else
        {
            BeginRoutePreparation(engine, testRequested, translatingRequested);
        }

        Publish();
    }

    private void BeginRoutePreparation(IEngine engine, bool testRequested, bool translatingRequested)
    {
        AbandonRoutePreparation();
        var attempt = new EnginePreparation();
        var route = new PreparedRoute(engine, attempt, testRequested, translatingRequested);
        preparingRoute = route;
        attempt.Start(engine, thread.Post, failure =>
        {
            Reconsider();
            if (preparingRoute != route)
            {
                return;
            }

            RememberPreparation(failure);
            ActivateRoute(route);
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

        if (AbandonEmptyRoutePreparation(route))
        {
            return;
        }

        if (route.Attempt is null && route.Engine == preparedSelection)
        {
            ActivateRoute(route);
        }
        else if (preparingSelection is null && (route.Attempt is null || route.Engine != facts.Engine))
        {
            BeginRoutePreparation(facts.Engine!, route.TestRequested, route.TranslatingRequested);
        }
    }

    private void ActivateRoute(PreparedRoute route)
    {
        preparingRoute = null;
        if (route.TranslatingRequested)
        {
            CommitSwitch(OutgoingMode.Translating);
        }
        else
        {
            ArmHeadphoneTest();
        }
    }

    private bool AbandonEmptyRoutePreparation(PreparedRoute route)
    {
        if (route.TestRequested || route.TranslatingRequested)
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

    private void CommitSwitch(OutgoingMode target)
    {
        setback = null;
        if (Enter(target))
        {
            PlayModeSound(target);
        }

        Publish();
    }

    private void RememberPreparation(StepFailure? failure) =>
        failedPreparation = failure is null ? null : new FailedPreparation(failure);

    private sealed class PreparedRoute(IEngine engine, EnginePreparation? attempt, bool testRequested, bool translatingRequested)
    {
        public IEngine Engine { get; } = engine;
        public EnginePreparation? Attempt { get; } = attempt;
        public bool TestRequested { get; set; } = testRequested;
        public bool TranslatingRequested { get; set; } = translatingRequested;
    }
}
