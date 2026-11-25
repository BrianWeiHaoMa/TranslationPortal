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
            preparingRoute = new PreparedRoute(route.IsTest, engine, Attempt: null);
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
            if (target != mode || preparingRoute is { IsTest: false })
            {
                AbandonRoutePreparation();
            }

            CommitSwitch(target);
        }

        return IntentAnswer.Yes;
    }

    private void PrepareRoute(bool isTest, IEngine engine)
    {
        if (preparingRoute is { } existing && existing.IsTest == isTest
            && (existing.Attempt is null ? preparingSelection is not null : existing.Engine == engine))
        {
            return;
        }

        AbandonRoutePreparation();
        var attempt = new EnginePreparation();
        var route = new PreparedRoute(isTest, engine, attempt);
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

        Publish();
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
        var lacks = route.IsTest ? HeadphoneTestLacks(routeFacts) : OutgoingNeeds.Lacks(OutgoingMode.Translating, routeFacts);
        if (lacks == OutgoingLacks.None)
        {
            if (route.Attempt is null && route.Engine == preparedSelection)
            {
                ActivateRoute(route);
            }
            else if (preparingSelection is null && (route.Attempt is null || route.Engine != facts.Engine))
            {
                PrepareRoute(route.IsTest, facts.Engine!);
            }

            return;
        }

        AbandonRoutePreparation();
        if (route.IsTest)
        {
            headphoneTestSetback = new HeadphoneTestSetback(Refused: true, lacks);
        }
        else if (!wentOff)
        {
            RefuseSwitch(OutgoingMode.Translating, lacks);
        }
    }

    private void ActivateRoute(PreparedRoute route)
    {
        preparingRoute = null;
        if (route.IsTest)
        {
            ArmHeadphoneTest();
        }
        else
        {
            CommitSwitch(OutgoingMode.Translating);
        }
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

    private sealed record PreparedRoute(bool IsTest, IEngine Engine, EnginePreparation? Attempt);
}
