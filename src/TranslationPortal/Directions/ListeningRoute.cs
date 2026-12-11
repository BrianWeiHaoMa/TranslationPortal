using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    private bool listeningUnlocked;
    private bool listeningActive;
    private bool listeningCaptureFailed;
    private Instant? callAppAcceptFrom;

    private IncomingLacks ListeningLacksNow(IncomingFacts facts)
    {
        var lacks = IncomingNeeds.ListeningLacks(facts);
        if (lacks == IncomingLacks.None && listeningCaptureFailed)
        {
            lacks = IncomingLacks.CallAppCaptureFailed;
        }

        return lacks;
    }

    private bool CanPrepareListening(IncomingFacts facts) =>
        document is { Listening: true }
        && !shuttingDown
        && listeningUnlocked
        && !incomingOn
        && !listeningCaptureFailed
        && IncomingNeeds.ListeningLacks(facts) == IncomingLacks.None;

    /// <summary>
    /// Unlocks listening for this run after the user's first committed switch of outgoing, to any mode, or of incoming (G25).
    /// </summary>
    private void UnlockListening(IEngine? engineJustPrepared = null, StepFailure? preparationFailure = null)
    {
        listeningUnlocked = true;
        ReconsiderListening(engineJustPrepared: engineJustPrepared, preparationFailure: preparationFailure);
    }

    private void ReconsiderListening(
        bool hadCallAppCapture = false,
        IEngine? engineJustPrepared = null,
        StepFailure? preparationFailure = null,
        IEngine? preparedSelection = null)
    {
        if (incomingOn)
        {
            return;
        }

        var facts = IncomingFactsNow();
        if (!CanPrepareListening(facts))
        {
            if (listeningActive)
            {
                ExitListening(clearFailedPreparation: true);
            }

            if (preparingRoute is { ListeningRequested: true } pending)
            {
                pending.ListeningRequested = false;
                AbandonEmptyRoutePreparation(pending);
            }

            return;
        }

        if (listeningActive)
        {
            if (hadCallAppCapture && callAppCapture is null)
            {
                incoming.DiscardUnvoiced(why: null);
                ResetIncomingSpeechDetection();
                incomingStamps.Reset();
                var openedAt = clock.Now;
                var lease = router!.OpenCallAppCapture();
                if (lease is null)
                {
                    listeningCaptureFailed = IncomingNeeds.ListeningLacks(IncomingFactsNow()) == IncomingLacks.None;
                    ExitListening(clearFailedPreparation: true);
                    return;
                }

                callAppCapture = lease;
                RememberIncomingStamp(openedAt);
            }
            else
            {
                RememberIncomingStamp(clock.Now);
            }

            return;
        }

        if (preparingRoute is { ListeningRequested: true, Attempt: null } waiting && waiting.Engine == preparedSelection)
        {
            // Let ReconsiderRoutePreparation consume the just-finished selection preparation once without re-preparing (G5, G19).
            return;
        }

        if (engineJustPrepared is not null && facts.Engine == engineJustPrepared)
        {
            RememberIncomingPreparation(preparationFailure);
            ActivateListening();
        }
        else
        {
            PrepareListeningRoute(facts.Engine!);
        }
    }

    private void ActivateListening()
    {
        if (listeningActive || incomingOn)
        {
            return;
        }

        var facts = IncomingFactsNow();
        if (!CanPrepareListening(facts))
        {
            return;
        }

        var openedAt = clock.Now;
        var lease = router!.OpenCallAppCapture();
        if (lease is null)
        {
            listeningCaptureFailed = IncomingNeeds.ListeningLacks(IncomingFactsNow()) == IncomingLacks.None;
            Publish();
            return;
        }

        callAppCapture = lease;
        listeningActive = true;
        ResetIncomingSpeechDetection();
        incomingStamps.Reset();
        RememberIncomingStamp(openedAt);
        Publish();
    }

    private void ExitListening(bool clearFailedPreparation, bool closeCapture = true)
    {
        if (!listeningActive)
        {
            return;
        }

        listeningActive = false;
        if (closeCapture)
        {
            CloseCallAppCapture();
        }

        ResetIncomingSpeechDetection();
        incomingStamps.Reset();
        // Listening voices nothing, so its utterances were not voiced for no reason a direction gives (G25).
        incoming.DiscardUnvoiced(why: null);
        if (clearFailedPreparation)
        {
            incomingFailedPreparation = null;
        }
    }
}
