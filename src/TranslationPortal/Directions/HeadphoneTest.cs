using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    private Instant? headphoneTestArmedAt;
    private HeadphoneTestSetback? headphoneTestSetback;

    private bool HeadphoneTestActive => mode == OutgoingMode.Off && (headphoneTestArmedAt is not null || outgoing.HasActiveTest);

    private bool CanBeginHeadphoneTest(Instant at) => headphoneTestArmedAt is { } armedAt && at >= armedAt;

    private HeadphoneTestView HeadphoneTestState(OutgoingFacts facts) =>
        new(HeadphoneTestActive || preparingRoute is { IsTest: true },
            headphoneTestArmedAt is not null, HeadphoneTestLacks(facts), headphoneTestSetback);

    private OutgoingLacks HeadphoneTestLacks(OutgoingFacts facts) => OutgoingNeeds.HeadphoneTestLacks(facts, headphones.IsPresent);

    private IntentAnswer StartHeadphoneTest()
    {
        if (mode != OutgoingMode.Off)
        {
            return IntentAnswer.No("Switch outgoing to Off to run a headphone test.");
        }

        if (HeadphoneTestActive || preparingRoute is { IsTest: true })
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

        PrepareRoute(isTest: true, facts.Engine!);
        return IntentAnswer.Yes;
    }

    private void ArmHeadphoneTest()
    {
        headphoneTestSetback = null;
        var at = clock.Now;
        headphoneTestArmedAt = at;
        RememberOutgoingStamp(at);
        Publish();
    }

    private bool EndHeadphoneTest()
    {
        var wasPreparing = preparingRoute is { IsTest: true };
        if (wasPreparing)
        {
            AbandonRoutePreparation();
        }

        if (!HeadphoneTestActive)
        {
            return wasPreparing;
        }

        headphoneTestArmedAt = null;
        stamps.Reset();
        outgoing.DiscardUnvoiced();
        return true;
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
