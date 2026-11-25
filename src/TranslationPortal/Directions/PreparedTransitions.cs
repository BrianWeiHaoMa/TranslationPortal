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

        AbandonRoutePreparation();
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

        var attempt = new EnginePreparation();
        preparingSelection = attempt;
        attempt.Start(engine, thread.Post, failure =>
        {
            if (preparingSelection != attempt)
            {
                return;
            }

            preparingSelection = null;
            ApplyEngineChoice(saved, engine.IsReady ? failure : null);
            Reconsider();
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
        if (preparingRoute is { } existing && existing.IsTest == isTest && existing.Engine == engine)
        {
            return;
        }

        AbandonRoutePreparation();
        var route = new PreparedRoute(isTest, engine, new EnginePreparation());
        preparingRoute = route;
        route.Attempt.Start(engine, thread.Post, failure =>
        {
            Reconsider();
            if (preparingRoute != route)
            {
                return;
            }

            preparingRoute = null;
            RememberPreparation(failure);
            if (route.IsTest)
            {
                ArmHeadphoneTest();
            }
            else
            {
                CommitSwitch(OutgoingMode.Translating);
            }
        });

        Publish();
    }

    private void ReconsiderRoutePreparation(OutgoingFacts facts, bool wentOff)
    {
        if (preparingRoute is not { } route)
        {
            return;
        }

        var lacks = route.IsTest ? HeadphoneTestLacks(facts) : OutgoingNeeds.Lacks(OutgoingMode.Translating, facts);
        if (lacks == OutgoingLacks.None)
        {
            // This route was requested after the saved engine choice. Honor it using the newly effective engine.
            if (route.Engine != facts.Engine)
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

    private void AbandonRoutePreparation()
    {
        preparingRoute?.Attempt.Abandon();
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

    private sealed record PreparedRoute(bool IsTest, IEngine Engine, EnginePreparation Attempt);
}
