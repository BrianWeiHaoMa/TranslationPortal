using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    private SpeechDetector? speechDetector;
    private OutgoingUtterance? detectedSpeech;
    private Instant? openMicSince;
    private Instant? holdAllowedFrom;
    private Instant? switchToHoldAfter;
    private bool drainedToStyleChange;
    private bool waitingForCancelledHoldRelease;
    private string? speechDetectionFailure;

    private bool OpenMicSelected => document?.OutgoingCaptureStyle == OutgoingCaptureStyle.OpenMic;

    private bool OpenMicEffective => openMicSince.HasValue;

    private OutgoingSettingsView OutgoingSettingsForView(SettingsDocument saved)
    {
        var effectiveStyle = saved.OutgoingCaptureStyle;
        if (mode == OutgoingMode.Translating || HeadphoneTestActive)
        {
            effectiveStyle = OpenMicEffective ? OutgoingCaptureStyle.OpenMic : OutgoingCaptureStyle.PushToTalk;
        }

        return new(saved.OutgoingCaptureStyle, effectiveStyle, saved.OpenMicPauseMilliseconds,
            saved.OpenMicMaximumMilliseconds, saved.OutgoingVoiceVolume, saved.OutgoingOriginalVolume, saved.MonitorVolume,
            saved.OutgoingLagLimitMilliseconds, saved.OutgoingVoiceSpeed, saved.OpenMicSensitivity);
    }

    private void TakeOutgoingCaptureChoices(SettingsDocument? before, Instant at)
    {
        if (before?.OutgoingCaptureStyle != document!.OutgoingCaptureStyle)
        {
            ChangeCaptureStyle(at);
        }

        if (mode == OutgoingMode.Translating && (OpenMicEffective || outgoing.Held is not null)
            && document.OutgoingOriginalVolume != before?.OutgoingOriginalVolume)
        {
            router!.SetMicrophoneGain(MicrophoneGain(), at);
        }
    }

    private void ChangeCaptureStyle(Instant at)
    {
        if (OpenMicSelected)
        {
            switchToHoldAfter = null;
            drainedToStyleChange = false;
            if (!OpenMicEffective && outgoing.Held is null && !waitingForCancelledHoldRelease)
            {
                StartOpenMic(at);
                router!.SetMicrophoneGain(MicrophoneGain(), at);
            }
        }
        else if (OpenMicEffective)
        {
            // Samples before the request can still report an onset. An admitted utterance keeps its natural end.
            switchToHoldAfter = at;
            if (speechDetectionFailure is not null || openMicSince >= at)
            {
                SwitchToHold(at);
            }
            else if (capturedThrough >= at)
            {
                DrainToStyleChange();
            }
        }
    }

    private void ResetOutgoingCapture(Instant at)
    {
        ResetSpeechDetection();
        holdAllowedFrom = at;
        if ((mode == OutgoingMode.Translating || HeadphoneTestActive)
            && OpenMicSelected && outgoing.Held is null && !waitingForCancelledHoldRelease)
        {
            StartOpenMic(at);
        }
    }

    private void ResetSpeechDetection()
    {
        speechDetector?.Reset();
        openMicSince = null;
        detectedSpeech = null;
        switchToHoldAfter = null;
        drainedToStyleChange = false;
        speechDetectionFailure = null;
    }

    private void StartOpenMic(Instant at)
    {
        openMicSince = at;
        holdAllowedFrom = null;
        speechDetectionFailure = null;
    }

    private void ApplyCaptureStyleAfterRelease(Instant at)
    {
        if (OpenMicSelected && (mode == OutgoingMode.Translating || HeadphoneTestActive))
        {
            StartOpenMic(at);
        }

        router!.SetMicrophoneGain(MicrophoneGain(), at);
    }

    private void SwitchToHold(Instant at)
    {
        ResetSpeechDetection();
        holdAllowedFrom = at;
        stamps.ForgetBefore(at);
        router!.SetMicrophoneGain(MicrophoneGain(), at);
    }

    private void TakeOpenMic(CapturedBlock block)
    {
        if (openMicSince is not { } start || block.End <= start || speechDetectionFailure is not null
            || (detectedSpeech is null && !TestIntakeAllowed))
        {
            return;
        }

        var wasCapturing = CapturingOutgoing;
        if (!drainedToStyleChange && switchToHoldAfter is { } cut && cut <= block.End)
        {
            TakeDetectedSamples(block.Slice(start, cut));
            DrainToStyleChange();
            if (OpenMicEffective)
            {
                TakeDetectedSamples(block.Slice(cut, null));
            }
        }
        else
        {
            TakeDetectedSamples(block.Slice(start, null));
        }

        MirrorOpenMicMeter(block);

        if (OpenMicEffective)
        {
            stamps.ForgetBefore(speechDetector?.UnreportedStart ?? block.End);
        }

        if (!OpenMicEffective || CapturingOutgoing != wasCapturing || speechDetectionFailure is not null)
        {
            Publish();
        }
    }

    private void DrainToStyleChange()
    {
        if (!OpenMicEffective)
        {
            return;
        }

        drainedToStyleChange = true;
        if (detectedSpeech is null && speechDetector?.Flush(ObserveOpenMic) is { } failure)
        {
            FailOpenMic(failure);
        }

        FinishPendingStyleSwitch();
    }

    private void FinishPendingStyleSwitch()
    {
        // Once samples through the switch instant have been drained, a phrase may end earlier inside the final
        // detector frame (or at a maximum in quiet); switch to Push-to-talk as soon as no eligible phrase remains.
        if (OpenMicEffective && drainedToStyleChange && detectedSpeech is null)
        {
            SwitchToHold(Latest(clock.Now, capturedThrough));
        }
    }

    private void TakeDetectedSamples(CapturedBlock block)
    {
        // Each frame is judged at the sensitivity stamped when it was captured; a change keeps the detector and its state.
        var detector = speechDetector ??= new SpeechDetector(at => stamps.At(at)!.Timing, thresholdsAt: at => stamps.At(at)!.Sensitivity.Thresholds());
        if (detector.Take(block, ObserveOpenMic, FinishPendingStyleSwitch) is { } failure)
        {
            FailOpenMic(failure);
        }
    }

    private bool ObserveOpenMic(SpeechBoundary boundary)
    {
        if (boundary is SpeechStarted started)
        {
            if (started.At >= switchToHoldAfter)
            {
                SwitchToHold(Latest(clock.Now, capturedThrough));
                return false;
            }

            if (!TestIntakeAllowed || stamps.At(started.At)?.Utterance is not { } stamp)
            {
                return false;
            }

            detectedSpeech = outgoing.BeginDetected(started.At, stamp, isTest: HeadphoneTestActive);
        }
        else if (boundary is SpeechEnded ended && detectedSpeech is { } active)
        {
            NoteOpenMicMeterEnd(ended);
            detectedSpeech = null;
            outgoing.CompleteDetection(active, ended);
            if (calibration is not null)
            {
                return false;
            }

            if (ended.At >= switchToHoldAfter)
            {
                SwitchToHold(Latest(clock.Now, capturedThrough));
                return false;
            }
        }

        return true;
    }

    private void FailOpenMic(string reason)
    {
        var active = detectedSpeech;
        detectedSpeech = null;
        if (switchToHoldAfter is not null)
        {
            SwitchToHold(Latest(clock.Now, capturedThrough));
        }

        speechDetectionFailure = reason;
        if (active is not null)
        {
            outgoing.FailDetection(active, reason);
        }
        else
        {
            PlayFailureSound();
        }
    }

    private void OnMicrophoneStreamChanged(long? before)
    {
        if (before is null || before == reportedMicrophoneStream || (mode != OutgoingMode.Translating && !OpenMicEffective))
        {
            return;
        }

        // After a loss, Reconsider turns the route off and marks its open entry not voiced.
        if (reportedMicrophoneStream is not null)
        {
            if (detectedSpeech is { } active)
            {
                outgoing.FailDetection(active, "The microphone changed during capture.");
            }

            var at = Latest(clock.Now, capturedThrough);
            ResetOutgoingCapture(at);
            router!.SetMicrophoneGain(MicrophoneGain(), at);
        }
    }
}
