namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    private bool headphoneTestArmed;
    private HeadphoneTestSetback? headphoneTestSetback;

    private bool HeadphoneTestActive => mode == OutgoingMode.Off && (headphoneTestArmed || outgoing.HasActiveTest);

    private HeadphoneTestView HeadphoneTestState(OutgoingFacts facts) =>
        new(HeadphoneTestActive || preparingRoute is { TestRequested: true },
            headphoneTestArmed && !OpenMicEffective, HeadphoneTestLacks(facts), headphoneTestSetback)
        {
            AwaitingSpeech = headphoneTestArmed && OpenMicEffective,
        };

    private OutgoingLacks HeadphoneTestLacks(OutgoingFacts facts) => OutgoingNeeds.HeadphoneTestLacks(facts, headphones.IsPresent);

    private IntentAnswer StartHeadphoneTest()
    {
        if (mode != OutgoingMode.Off)
        {
            return IntentAnswer.No("Switch outgoing to Off to run a headphone test.");
        }

        if (HeadphoneTestActive || preparingRoute is { TestRequested: true })
        {
            return IntentAnswer.No("A headphone test is already in progress.");
        }

        var facts = Facts();
        var lacks = HeadphoneTestLacks(facts);
        if (lacks != OutgoingLacks.None)
        {
            headphoneTestSetback = new HeadphoneTestSetback(Refused: true, lacks);
            Publish();
            return IntentAnswer.No(OutgoingNeeds.Describe("The headphone test", lacks));
        }

        speechDetectionFailure = null;
        PrepareRoute(isTest: true, facts.Engine!);
        return IntentAnswer.Yes;
    }

    private void ArmHeadphoneTest()
    {
        headphoneTestSetback = null;
        var at = clock.Now;
        headphoneTestArmed = true;
        ResetOutgoingCapture(at);
        RememberOutgoingStamp(at);
        Publish();
    }

    private bool EndHeadphoneTest()
    {
        var pendingTest = preparingRoute is { TestRequested: true } pending ? pending : null;
        if (pendingTest is not null)
        {
            pendingTest.TestRequested = false;
            AbandonEmptyRoutePreparation(pendingTest);
        }

        if (!HeadphoneTestActive)
        {
            return pendingTest is not null;
        }

        ConsumeHeadphoneTest();
        ResetSpeechDetection();
        outgoing.DiscardUnvoiced();
        return true;
    }

    private void ConsumeHeadphoneTest()
    {
        headphoneTestArmed = false;
        stamps.Reset();
    }

    private void ReconsiderHeadphoneTest(OutgoingFacts facts)
    {
        if (!HeadphoneTestActive)
        {
            return;
        }

        var lacks = HeadphoneTestLacks(facts);
        if (lacks != OutgoingLacks.None)
        {
            headphoneTestSetback = new HeadphoneTestSetback(Refused: false, lacks);
            EndHeadphoneTest();
        }
    }

    private void HeadphoneTestFinished(bool lostHeadphones)
    {
        // Audio can report the clip lost before it reports the headphones missing.
        if (lostHeadphones)
        {
            headphoneTestSetback = new HeadphoneTestSetback(Refused: false, OutgoingLacks.Headphones);
        }

        Publish();
    }
}
