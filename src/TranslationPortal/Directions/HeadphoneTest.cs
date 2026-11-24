using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    private Instant? headphoneTestArmedAt;
    private HeadphoneTestSetback? headphoneTestSetback;

    private bool HeadphoneTestActive => mode == OutgoingMode.Off && (headphoneTestArmedAt is not null || outgoing.HasActiveTest);

    private bool CanBeginHeadphoneTest(Instant at) => headphoneTestArmedAt is { } armedAt && at >= armedAt;

    private HeadphoneTestView HeadphoneTestState(OutgoingFacts facts) =>
        new(HeadphoneTestActive, headphoneTestArmedAt is not null, HeadphoneTestLacks(facts), headphoneTestSetback);

    private OutgoingLacks HeadphoneTestLacks(OutgoingFacts facts) => OutgoingNeeds.HeadphoneTestLacks(facts, headphones.IsPresent);

    private IntentAnswer StartHeadphoneTest()
    {
        if (mode != OutgoingMode.Off)
        {
            return IntentAnswer.No("Switch outgoing to Off to run a headphone test.");
        }

        if (HeadphoneTestActive)
        {
            return IntentAnswer.No("A headphone test is already in progress.");
        }

        var lacks = HeadphoneTestLacks(Facts());
        if (lacks != OutgoingLacks.None)
        {
            headphoneTestSetback = new HeadphoneTestSetback(Refused: true, lacks);
            Publish();
            return IntentAnswer.No(OutgoingNeeds.Describe("The headphone test", lacks));
        }

        headphoneTestSetback = null;
        headphoneTestArmedAt = clock.Now;
        Publish();
        return IntentAnswer.Yes;
    }

    private bool EndHeadphoneTest()
    {
        if (!HeadphoneTestActive)
        {
            return false;
        }

        headphoneTestArmedAt = null;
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
