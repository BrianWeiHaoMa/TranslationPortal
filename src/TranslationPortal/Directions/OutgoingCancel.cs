using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

/// <summary>A cancel (G12) and whether one would act now, decided by the same state so the window never offers a dead control.</summary>
public sealed partial class DirectionsPart
{
    /// <summary>
    /// Whether a cancel handled now would stop, discard, end, or retry something: in translating or a test, a clip not
    /// yet being stopped or its monitor copy, an utterance being captured, in its steps, or waiting, a failed engine
    /// preparation no utterance has met, or a speech-detection failure a cancel clears. What <see cref="Cancel"/> and
    /// <see cref="CancelHeadphoneTestWork"/> act on, and nothing incoming.
    /// </summary>
    private bool CancelCanAct =>
        calibration is not null || replaying is { VolumePreview: true } ||
        (mode == OutgoingMode.Translating || HeadphoneTestActive)
        && (outgoing.CanStopOrDiscard || failedPreparation?.Pending == true || speechDetectionFailure is not null);

    private IntentAnswer CancelIntent(Intent intent)
    {
        if (intent.Arguments is not { Count: 0 })
        {
            return IntentAnswer.No("Cancelling takes no arguments.");
        }

        Cancel(clock.Now);
        return IntentAnswer.Yes;
    }

    /// <summary>
    /// A cancel (G12): while translating, does what leaving translating does and stays translating; a hold being
    /// captured ends at <paramref name="at"/>, the microphone closing from there. While the headphone test is on it
    /// does the same to test work and leaves the test on; otherwise it does nothing. The cancel sound answers only a
    /// cancel that stopped voicing or discarded an utterance (G30).
    /// </summary>
    private void Cancel(Instant at)
    {
        if (mode != OutgoingMode.Translating)
        {
            if (CancelCanAct)
            {
                ForgetVolumeMatch();
            }

            if (HeadphoneTestActive && CancelHeadphoneTestWork(at))
            {
                PlayCancelSound();
            }

            if (calibration is not null)
            {
                EndHeadphoneTest();
                Publish();
            }

            return;
        }

        failedPreparation?.TakeFailure();
        var held = outgoing.Held;
        var gainBefore = MicrophoneGain();
        // A saved style must not reopen the microphone during the remainder of a cancelled hold (G12).
        waitingForCancelledHoldRelease |= held is not null;
        var discarded = outgoing.DiscardUnvoiced(cancelled: true);
        var end = held is null ? Latest(at, capturedThrough) : HoldEndsAt(at, held);
        ResetOutgoingCapture(end);
        var gainAfter = MicrophoneGain();
        if (held is not null || gainBefore != gainAfter)
        {
            router!.SetMicrophoneGain(gainAfter, end);
        }

        if (discarded)
        {
            PlayCancelSound();
        }

        Publish();
    }
}
