using TranslationPortal.Audio;
using TranslationPortal.Clock;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

public sealed partial class DirectionsPart
{
    private readonly IncomingStamps incomingStamps = new();
    private readonly CallAppLevelNormalizer callAppNormalizer = new();

    private SpeechDetector? incomingSpeechDetector;
    private IncomingUtterance? detectedIncomingSpeech;
    private string? incomingSpeechDetectionFailure;
    private bool incomingOn;
    private IncomingSetback? incomingSetback;
    private FailedPreparation? incomingFailedPreparation;

    private bool callAppHanded;
    private CallAppChoice? callApp;
    private long callAppChosenAt;
    private long callAppOptionsAt;
    private CallAppState? callAppState;
    private CallAppListing callAppOptions = CallAppListing.Empty;
    private CallAppCapture? callAppCapture;
    private string? callAppRelocationSaveFailure;
    private long relocationFailureOccurrence;
    private (CallAppChoice Stored, string NewPath)? relocationInFlight;
    private List<(CallAppPresenceReport Report, long? Stream)>? callAppAnswersDuringChoice;

    private IncomingFacts IncomingFactsNow() => new(
        callApp,
        callAppState,
        headphones.IsPresent,
        document?.GoverningProfile(Direction.Incoming),
        engines.GetValueOrDefault(effectiveEngine));

    private IncomingView IncomingState()
    {
        var saved = document!;
        var facts = IncomingFactsNow();
        return new IncomingView(
            incomingOn,
            preparingRoute is { IncomingRequested: true },
            IncomingNeeds.Lacks(facts),
            incomingSetback,
            new CallAppView(saved.CallApp, callAppState, callAppOptions.Selectable, callAppRelocationSaveFailure, relocationFailureOccurrence)
            {
                Unverified = callAppOptions.Unverified,
                VerificationFailed = callAppOptions.VerificationFailed,
            },
            new IncomingSettingsView(
                saved.IncomingVoiceVolume,
                saved.IncomingPauseMilliseconds,
                saved.IncomingMaximumMilliseconds,
                saved.IncomingLagLimitMilliseconds,
                saved.Listening,
                saved.IncomingVoiceSpeed),
            incomingSpeechDetectionFailure,
            listeningActive,
            preparingRoute is { ListeningRequested: true },
            ListeningLacksNow(facts));
    }

    private IntentAnswer OnIncomingIntent(Intent intent)
    {
        if (intent.Arguments is null
            || !intent.Arguments.TryGetValue("mode", out var name)
            || (name != "on" && name != "off"))
        {
            return IntentAnswer.No("The incoming mode must be on or off.");
        }

        return SwitchIncoming(name == "on");
    }

    private IntentAnswer SwitchIncoming(bool turnOn)
    {
        if (turnOn)
        {
            RefreshHeadphones();
            var facts = IncomingFactsNow();
            var lacks = IncomingNeeds.Lacks(facts);
            if (lacks != IncomingLacks.None)
            {
                RefuseIncomingSwitch(lacks);
                Publish();
                return IntentAnswer.WithSetback(IncomingNeeds.Describe(lacks));
            }

            if (incomingOn)
            {
                return IntentAnswer.Yes;
            }

            PrepareIncomingRoute(facts.Engine!);
            return IntentAnswer.Yes;
        }

        if (preparingRoute is { } pending)
        {
            pending.IncomingRequested = false;
            AbandonEmptyRoutePreparation(pending);
        }

        if (incomingOn)
        {
            incomingSetback = null;
            EnterIncomingOff();
            PlayIncomingModeSound(on: false);
            ReconsiderListening();
        }

        Publish();
        return IntentAnswer.Yes;
    }

    private void ActivateIncoming()
    {
        if (incomingOn)
        {
            return;
        }

        var facts = IncomingFactsNow();
        var lacks = IncomingNeeds.Lacks(facts);
        if (lacks != IncomingLacks.None)
        {
            RefuseIncomingSwitch(lacks);
            Publish();
            return;
        }

        var openedAt = clock.Now;
        var reusingLease = listeningActive && callAppCapture is not null && callAppCapture.Choice == callApp;
        CallAppCapture? lease;
        if (reusingLease)
        {
            if (!router!.RefreshCallAppCapture(callAppCapture!))
            {
                // The queued presence report supplies the precise reason for the lost stream.
                RefuseIncomingSwitch(IncomingLacks.CallAppCaptureFailed);
                return;
            }

            // Keep the already-open healthy capture across the Listening -> Incoming handoff so a refused switch never
            // destroys a working listening stream (G21), while abandoning any unvoiced listening utterances (G18, G25).
            lease = callAppCapture;
            ExitListening(clearFailedPreparation: false, closeCapture: false);
            callAppAcceptFrom = openedAt;
        }
        else
        {
            lease = router!.OpenCallAppCapture();
            if (lease is null)
            {
                var latestLacks = IncomingNeeds.Lacks(IncomingFactsNow());
                RefuseIncomingSwitch(latestLacks != IncomingLacks.None ? latestLacks : IncomingLacks.CallAppCaptureFailed);
                Publish();
                return;
            }

            callAppAcceptFrom = null;
        }

        callAppCapture = lease;
        incomingSetback = null;
        listeningCaptureFailed = false;
        incomingOn = true;
        listeningUnlocked = true;
        ResetIncomingSpeechDetection();
        incomingStamps.Reset();
        RememberIncomingStamp(openedAt);
        PlayIncomingModeSound(on: true);
        Publish();
    }

    private void EnterIncomingOff()
    {
        if (!incomingOn)
        {
            return;
        }

        incomingOn = false;
        CloseCallAppCapture();
        ResetIncomingSpeechDetection();
        incomingStamps.Reset();
        incoming.DiscardUnvoiced();
        incomingFailedPreparation = null;
    }

    private void RefuseIncomingSwitch(IncomingLacks lacks)
    {
        incomingSetback = new IncomingSetback(Refused: true, lacks);
        PlayWarningSound();
    }

    private void CheckIncomingPrerequisites(bool hadCaptureBeforeChoice = false, IEngine? preparedSelection = null)
    {
        if (!incomingOn)
        {
            ReconsiderListening(hadCaptureBeforeChoice, preparedSelection: preparedSelection);
            return;
        }

        var facts = IncomingFactsNow();
        var lacks = IncomingNeeds.Lacks(facts);
        if (lacks != IncomingLacks.None)
        {
            incomingSetback = new IncomingSetback(Refused: false, lacks);
            EnterIncomingOff();
            PlayWarningSound();
            ReconsiderListening();
            return;
        }

        if (hadCaptureBeforeChoice && callAppCapture is null)
        {
            if (detectedIncomingSpeech is { } active)
            {
                detectedIncomingSpeech = null;
                incoming.FailDetection(active, "The call app changed during capture.");
            }

            ResetIncomingSpeechDetection();
            var openedAt = clock.Now;
            var lease = router!.OpenCallAppCapture();
            if (lease is null)
            {
                var latestLacks = IncomingNeeds.Lacks(IncomingFactsNow());
                incomingSetback = new IncomingSetback(
                    Refused: false,
                    latestLacks != IncomingLacks.None ? latestLacks : IncomingLacks.CallAppCaptureFailed);
                listeningCaptureFailed = IncomingNeeds.ListeningLacks(IncomingFactsNow()) == IncomingLacks.None;
                EnterIncomingOff();
                PlayWarningSound();
                return;
            }

            callAppCapture = lease;
            RememberIncomingStamp(openedAt);
        }
        else
        {
            RememberIncomingStamp(clock.Now);
        }
    }

    private bool TakeCallAppChoice(SettingsDocument? before, SettingsDocument handed)
    {
        if (before is not null && handed.Listening && !before.Listening)
        {
            listeningCaptureFailed = false;
        }

        if (before is not null && handed.CallApp != before.CallApp)
        {
            callAppRelocationSaveFailure = null;
            relocationInFlight = null;
            listeningCaptureFailed = false;
            if (incomingSetback is { Lacked: IncomingLacks.CallAppCaptureFailed })
            {
                incomingSetback = null;
            }
        }

        if (callAppHanded && handed.CallApp == callApp)
        {
            return false;
        }

        var hadCapture = callAppCapture is not null;
        CloseCallAppCapture();

        callAppHanded = true;
        callApp = handed.CallApp;
        callAppState = null;
        callAppChosenAt = thread.NextPlace;
        callAppAnswersDuringChoice = [];
        try
        {
            router!.ChooseCallApp(handed.CallApp);
        }
        finally
        {
            var answers = callAppAnswersDuringChoice;
            callAppAnswersDuringChoice = null;
            foreach (var (report, _) in answers)
            {
                TakeCallAppReport(report);
            }
        }

        return hadCapture;
    }

    private void TakeCallAppReport(CallAppPresenceReport report)
    {
        if (report.Choice == callApp)
        {
            callAppState = report.State;
        }
    }

    private void OnCallAppPresence(CallAppPresenceReport? report, long place, CallAppListing? options = null)
    {
        if (options is not null && place >= callAppOptionsAt)
        {
            callAppOptions = options;
        }

        if (report is null || place < callAppChosenAt || report.Choice != callApp)
        {
            if (options is not null)
            {
                Publish();
            }

            return;
        }

        callAppState = report.State;
        listeningCaptureFailed = false;
        if (!incomingOn && incomingSetback is { Lacked: IncomingLacks.CallAppCaptureFailed } failure
            && !report.IsPresent)
        {
            incomingSetback = failure with { Lacked = IncomingNeeds.CallAppLacks(IncomingFactsNow()) };
        }

        Reconsider();
    }

    private void OnCallAppCaptureLost(CallAppChoice choice, long stream)
    {
        if (callAppCapture is null || callAppCapture.Stream != stream)
        {
            return;
        }

        if (listeningActive)
        {
            listeningCaptureFailed = IncomingNeeds.ListeningLacks(IncomingFactsNow()) == IncomingLacks.None;
            ExitListening(clearFailedPreparation: true);
            Publish();
            return;
        }

        CloseCallAppCapture();
        if (!incomingOn)
        {
            return;
        }

        var lacks = IncomingNeeds.Lacks(IncomingFactsNow());
        listeningCaptureFailed = IncomingNeeds.ListeningLacks(IncomingFactsNow()) == IncomingLacks.None;
        incomingSetback = new IncomingSetback(
            Refused: false,
            lacks != IncomingLacks.None ? lacks : IncomingLacks.CallAppCaptureFailed);
        EnterIncomingOff();
        PlayWarningSound();
        ReconsiderListening();
        Publish();
    }

    private void OnCallAppRelocationSuggested(CallAppChoice stored, string newPath, long place)
    {
        if (place < callAppChosenAt
            || document?.CallApp != stored
            || callAppState == CallAppState.Present
            || relocationInFlight == (stored, newPath))
        {
            return;
        }

        relocationInFlight = (stored, newPath);
        // Run the file replacement off Directions' thread so local utterances never wait on disk (Technical G5).
        _ = Task.Run(() =>
        {
            var result = settings.RelocateCallApp(stored, newPath);
            thread.Post(() =>
            {
                if (relocationInFlight == (stored, newPath))
                {
                    relocationInFlight = null;
                }

                if (result.Outcome == SettingsOutcome.NotSaved && document?.CallApp == stored)
                {
                    callAppRelocationSaveFailure = result.Reason;
                    relocationFailureOccurrence++;
                    Publish();
                }
            });
        });
    }

    private void OnCallAppBlock(CapturedBlock block)
    {
        if ((!incomingOn && !listeningActive)
            || callAppCapture is null
            || block.CallAppStream != callAppCapture.Stream
            || (callAppAcceptFrom is { } acceptFrom && block.First < acceptFrom)
            || incomingSpeechDetectionFailure is not null)
        {
            return;
        }

        var normalized = callAppNormalizer.Normalize(block);
        var detector = incomingSpeechDetector ??= new SpeechDetector(at => incomingStamps.At(at)!.Timing, "call app");
        if (detector.Take(normalized, ObserveIncomingSpeech) is { } failure)
        {
            FailIncomingSpeech(failure);
        }

        incomingStamps.ForgetBefore(incomingSpeechDetector?.UnreportedStart ?? block.End);
        if (incomingSpeechDetectionFailure is not null)
        {
            Publish();
        }
    }

    private bool ObserveIncomingSpeech(SpeechBoundary boundary)
    {
        if (boundary is SpeechStarted started)
        {
            if (incomingStamps.At(started.At)?.Utterance is not { } stamp)
            {
                return false;
            }

            detectedIncomingSpeech = incoming.BeginDetected(started.At, stamp, listeningOnly: !incomingOn);
        }
        else if (boundary is SpeechEnded ended && detectedIncomingSpeech is { } active)
        {
            detectedIncomingSpeech = null;
            incoming.CompleteDetection(active, ended);
        }

        return true;
    }

    private void FailIncomingSpeech(string reason)
    {
        var active = detectedIncomingSpeech;
        detectedIncomingSpeech = null;
        incomingSpeechDetectionFailure = reason;
        if (active is not null)
        {
            incoming.FailDetection(active, reason);
        }
        else
        {
            PlayIncomingFailureSound();
        }
    }

    private void ResetIncomingSpeechDetection()
    {
        incomingSpeechDetector?.Reset();
        callAppNormalizer.Reset();
        detectedIncomingSpeech = null;
        incomingSpeechDetectionFailure = null;
    }

    private void CloseCallAppCapture()
    {
        var lease = callAppCapture;
        callAppCapture = null;
        callAppAcceptFrom = null;
        lease?.Dispose();
    }

    private void DisposeIncoming()
    {
        CloseCallAppCapture();
        incomingSpeechDetector?.Dispose();
        incoming.AbandonAll();
    }

    private sealed partial class AudioIntake
    {
        public void CallAppCaptured(CapturedBlock block) => part.thread.Post(() => part.OnCallAppBlock(block));

        public void CallAppPresenceChanged(CallAppPresenceReport report, long? callAppStream)
        {
            if (part.thread.IsCurrent && part.callAppAnswersDuringChoice is { } answers)
            {
                answers.Add((report, callAppStream));
                return;
            }

            part.thread.Post(place => part.OnCallAppPresence(report, place));
        }

        void IAudioListener.CallAppSnapshotChanged(CallAppListing options, CallAppPresenceReport? report, long? stream)
        {
            if (part.thread.IsCurrent && part.callAppAnswersDuringChoice is { } answers)
            {
                // A direct answer during a save can overtake a listing already queued on this thread.
                part.callAppOptionsAt = part.thread.NextPlace;
                part.callAppOptions = options;
                if (report is not null)
                {
                    answers.Add((report, stream));
                }
                return;
            }

            part.thread.Post(place => part.OnCallAppPresence(report, place, options));
        }

        public void CallAppRelocationSuggested(CallAppChoice stored, string newPath) =>
            part.thread.Post(place => part.OnCallAppRelocationSuggested(stored, newPath, place));

        public void CallAppCaptureLost(CallAppChoice choice, long stream) =>
            part.thread.Post(() => part.OnCallAppCaptureLost(choice, stream));
    }

    /// <summary>The app's incoming headphone clip input at Audio, at the incoming voice volume in effect (G13).</summary>
    private sealed class IncomingVoice(DirectionsPart part) : IIncomingVoice
    {
        public double Volume => part.document!.IncomingVoiceVolume;

        public void PlayOnHeadphones(Clip clip) => part.router!.PlayOnHeadphones(clip);

        public void StopOnHeadphones(long clipId) => part.router!.StopOnHeadphones(clipId);
    }
}
