using TranslationPortal.Audio;
using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    // On from the end of the test's preparation until the user turns it off, the outgoing direction leaves off, or
    // something it needs goes missing (G29): it outlasts every utterance, cancel, and edit in between.
    private bool headphoneTestOn;
    private bool pushToTalkDown;
    private HeadphoneTestSetback? headphoneTestSetback;
    private HeadphoneOutput headphoneTestOutput;

    private bool HeadphoneTestActive => mode == OutgoingMode.Off && headphoneTestOn;

    private bool OrdinaryTestActive => HeadphoneTestActive && calibration is null;

    // A push-to-talk key held before the test armed (or still held after a cancel) cannot capture until released and pressed again (G8, G29).
    private bool HeadphoneTestNeedsHoldRelease =>
        HeadphoneTestActive && !OpenMicEffective && outgoing.Held is null && (pushToTalkDown || waitingForCancelledHoldRelease);

    private HeadphoneTestView HeadphoneTestState(OutgoingFacts facts)
    {
        var lost = headphoneTestSetback?.LostOutput;
        return new(OrdinaryTestActive || (calibration is null && preparingRoute is { TestRequested: true }),
            OrdinaryTestActive && !OpenMicEffective, HeadphoneTestLacks(facts), headphoneTestSetback)
        {
            ReleaseHoldFirst = OrdinaryTestActive && HeadphoneTestNeedsHoldRelease,
            AwaitingSpeech = OrdinaryTestActive && OpenMicEffective,
            SetbackOutputStillReported = headphones.LostOutputStillReported(lost),
            SetbackOutputChanged = headphones.WorkingOutputChanged(lost),
        };
    }

    private bool NotePushToTalkPressed()
    {
        var wasDown = pushToTalkDown;
        pushToTalkDown = true;
        return wasDown;
    }

    private void NoteUncapturedPushToTalkPress(bool wasDown)
    {
        if (!wasDown && HeadphoneTestNeedsHoldRelease)
        {
            Publish();
        }
    }

    private bool ClearPushToTalkDown()
    {
        var wasDown = pushToTalkDown;
        pushToTalkDown = false;
        return wasDown;
    }

    private void EndUncapturedHold(Instant at, bool wasDown)
    {
        if (waitingForCancelledHoldRelease)
        {
            waitingForCancelledHoldRelease = false;
            ApplyCaptureStyleAfterRelease(Latest(at, capturedThrough));
            Publish();
        }
        else if (wasDown && HeadphoneTestActive)
        {
            Publish();
        }
    }

    private OutgoingLacks HeadphoneTestLacks(OutgoingFacts facts) => OutgoingNeeds.HeadphoneTestLacks(facts, headphones.IsPresent);

    private IntentAnswer StartHeadphoneTest(string? disclosure = null)
    {
        if (mode != OutgoingMode.Off)
        {
            return IntentAnswer.No("Switch outgoing to Off to run a headphone test.");
        }

        if (HeadphoneTestActive || preparingRoute is { TestRequested: true })
        {
            return IntentAnswer.No("A headphone test is already in progress.");
        }

        DemandMicrophone();
        RefreshHeadphones();
        var facts = Facts();
        var lacks = HeadphoneTestLacks(facts);
        if (lacks != OutgoingLacks.None)
        {
            headphoneTestSetback = new HeadphoneTestSetback(Refused: true, lacks) { Matching = disclosure is not null };
            Publish();
            return IntentAnswer.WithSetback(OutgoingNeeds.Describe("The headphone test", lacks));
        }

        if (disclosure is not null && disclosure != MatchStartToken)
        {
            return StaleAnswer;
        }

        ForgetVolumeMatch();
        if (disclosure is not null)
        {
            calibration = NextMatchToken();
            matchSource = CurrentMatchSource();
        }

        speechDetectionFailure = null;
        PrepareRoute(isTest: true, facts.Engine!);
        return IntentAnswer.Yes;
    }

    /// <summary>Turns the test off at the user's request (G29), whether it is on or still being prepared; incoming is untouched.</summary>
    private IntentAnswer StopHeadphoneTest()
    {
        if (calibration is not null)
        {
            return IntentAnswer.No("Cancel the volume test first.");
        }

        if (EndHeadphoneTest())
        {
            failedPreparation?.TakeFailure();
            Publish();
        }

        return IntentAnswer.Yes;
    }

    private void TurnHeadphoneTestOn()
    {
        if (calibration is not null && !MatchEngineCurrent)
        {
            calibration = null;
            ForgetVolumeMatch(StaleMatch);
            Publish();
            return;
        }

        headphoneTestSetback = null;
        var at = clock.Now;
        headphoneTestOn = true;
        ResetOutgoingCapture(at);
        RememberOutgoingStamp(at);
        Publish();
    }

    /// <summary>
    /// The test's end (G29): its pending preparation is dropped (a preparation incoming shares goes on), and any test
    /// voicing stops and every test utterance being captured or waiting is discarded. False when there was no test.
    /// </summary>
    private bool EndHeadphoneTest()
    {
        if (calibration is not null)
        {
            calibration = null;
            ForgetVolumeMatch();
        }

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

        headphoneTestOn = false;
        stamps.Reset();
        waitingForCancelledHoldRelease = false;
        ResetSpeechDetection();
        outgoing.DiscardUnvoiced();
        return true;
    }

    /// <summary>
    /// A cancel while the test is on (G12): test voicing stops and test utterances being captured or waiting are
    /// discarded, the rest of a held press is neither captured nor carried, and the test stays on. Whether it stopped
    /// or discarded anything.
    /// </summary>
    private bool CancelHeadphoneTestWork(Instant at)
    {
        failedPreparation?.TakeFailure();
        var held = outgoing.Held;
        waitingForCancelledHoldRelease |= held is not null;
        var discarded = outgoing.DiscardUnvoiced(cancelled: true);
        ResetOutgoingCapture(held is null ? Latest(at, capturedThrough) : HoldEndsAt(at, held));
        Publish();
        return discarded;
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
            headphoneTestSetback = new HeadphoneTestSetback(Refused: false, lacks) { Matching = calibration is not null };
            EndHeadphoneTest();
        }
    }

    private void PlayHeadphoneTestClip(Clip clip)
    {
        headphoneTestOutput = headphones.Output;
        router!.PlayOnHeadphones(clip);
    }

    /// <summary>A test utterance's end: <paramref name="completed"/> is its entry once its clip ended, null when it failed.</summary>
    private void HeadphoneTestFinished(bool lostHeadphones, TranscriptEntry? completed, OutgoingUtterance utterance)
    {
        var matching = calibration is not null;
        FinishVolumeMatch(utterance, completed);
        var stamp = utterance.Stamp;
        // The text voiced whole is the one the entry shows (the G18 entry): translated, or recognized under G17.
        var voicedText = stamp.Profile.IsSameLanguage ? completed?.RecognizedText : completed?.TranslatedText;
        if (completed is { Outcome: UtteranceOutcome.Voiced } && !string.IsNullOrWhiteSpace(voicedText))
        {
            RememberVoicedTest(new VoicedTest(stamp.Engine.Name, stamp.Profile.CallLanguage, voicedText));
        }

        if (lostHeadphones)
        {
            headphoneTestSetback = new HeadphoneTestSetback(Refused: false, OutgoingLacks.Headphones)
            {
                LostOutput = headphoneTestOutput,
                Matching = matching,
            };
        }

        headphoneTestOutput = default;
        Publish();
    }
}
