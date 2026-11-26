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
        if (mode == OutgoingMode.Translating || headphoneTestArmed)
        {
            effectiveStyle = OpenMicEffective ? OutgoingCaptureStyle.OpenMic : OutgoingCaptureStyle.PushToTalk;
        }

        return new(saved.OutgoingCaptureStyle, effectiveStyle, saved.OpenMicPauseMilliseconds,
            saved.OpenMicMaximumMilliseconds, saved.OutgoingVoiceVolume, saved.OutgoingOriginalVolume, saved.MonitorVolume,
            saved.OutgoingLagLimitMilliseconds);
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
        if ((mode == OutgoingMode.Translating || headphoneTestArmed)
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
        if (OpenMicSelected)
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
        if (openMicSince is not { } start || block.End <= start || speechDetectionFailure is not null)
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

        if (OpenMicEffective && detectedSpeech is null)
        {
            SwitchToHold(Latest(clock.Now, capturedThrough));
        }
    }

    private void TakeDetectedSamples(CapturedBlock block)
    {
        var detector = speechDetector ??= new SpeechDetector(at => stamps.At(at)!.Timing);
        if (detector.Take(block, ObserveOpenMic) is { } failure)
        {
            FailOpenMic(failure);
        }
    }

    private bool ObserveOpenMic(SpeechBoundary boundary)
    {
        if (boundary is SpeechStarted started)
        {
            if (started.At >= switchToHoldAfter || stamps.At(started.At)?.Utterance is not { } stamp)
            {
                return false;
            }

            detectedSpeech = outgoing.BeginDetected(started.At, stamp, isTest: headphoneTestArmed);
            if (detectedSpeech.IsTest)
            {
                ConsumeHeadphoneTest();
            }
        }
        else if (boundary is SpeechEnded ended && detectedSpeech is { } active)
        {
            detectedSpeech = null;
            if (active.IsTest)
            {
                // Stop at the first end, including a maximum with continuation in this delivery.
                ResetSpeechDetection();
                outgoing.CompleteDetection(active, ended);
                return false;
            }

            outgoing.CompleteDetection(active, ended);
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
        if (mode == OutgoingMode.Off)
        {
            ConsumeHeadphoneTest();
            ResetSpeechDetection();
        }
        else if (switchToHoldAfter is not null)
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
            if (detectedSpeech is { IsTest: true })
            {
                FailOpenMic("The microphone changed during capture.");
                return;
            }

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
