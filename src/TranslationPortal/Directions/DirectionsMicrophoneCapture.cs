using TranslationPortal.Audio;
using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

/// <summary>
/// When Directions keeps the microphone's capture open: while the outgoing direction passes the microphone through or
/// translates, a headphone test is on, a route for either is being prepared, or Audio's microphone chooser shows its
/// level in a visible window, or Test timing runs (OpenMicPreview.cs). Ten seconds after the last of these ends the
/// capture closes, so a resting app holds no microphone (Captured sound); a capture only Test timing held closes at once. An explicit demand opens it at once and takes Audio's answer before anything commits (G21).
/// </summary>
public sealed partial class DirectionsPart
{
    private static readonly TimeSpan MicrophoneRestBeforeClosing = TimeSpan.FromSeconds(10);

    private bool windowVisible = true;
    private bool microphoneCaptureEnded;
    private bool microphoneDemandedOnlyByPreview;
    private long microphoneReportFloor;
    private Instant? microphoneClosesAt;
    private IDisposable? microphoneCloseWake;

    private bool MicrophoneChooserShown => chooserVisit is not null && meterPageAvailable && windowVisible;

    private bool MicrophoneCaptureDemanded => microphone is not null && (MicrophoneDemandedBeyondPreview || OpenMicPreviewDemanded);

    private bool MicrophoneDemandedBeyondPreview => microphone is not null
        && (mode != OutgoingMode.Off || HeadphoneTestActive || MicrophoneChooserShown
            || preparingRoute is { TranslatingRequested: true } or { TestRequested: true });

    /// <summary>
    /// Whether the native window is shown, from any thread: while it is hidden or minimized, Audio's chooser no longer
    /// keeps the microphone open, whatever the page last said.
    /// </summary>
    internal void HandWindowVisible(bool visible) => thread.Post(() =>
    {
        windowVisible = visible;
        if (MicrophoneChooserShown)
        {
            DemandMicrophone();
        }

        Publish();
    });

    /// <summary>
    /// Opens the microphone's capture now, or retries a stream that is not running, and takes Audio's answer as the
    /// microphone's presence, before any report Audio made earlier. Whether the presence or running stream changed.
    /// </summary>
    private bool DemandMicrophone()
    {
        if (microphone is null || router is null || microphoneCaptureEnded)
        {
            return false;
        }

        MicrophoneAnswer answer;
        if (capture is null)
        {
            capture = router.OpenMicrophoneCapture();
            answer = router.MicrophoneNow();
        }
        else
        {
            answer = router.RetryMicrophone();
        }

        var presentBefore = runningMicrophoneId;
        var streamBefore = reportedMicrophoneStream;
        TakeOrderedMicrophoneReport(answer.Report, answer.Stream, answer.Order);
        OnMicrophoneStreamChanged(streamBefore);
        return presentBefore != runningMicrophoneId || streamBefore != reportedMicrophoneStream;
    }

    /// <summary>After each event: opens capture a demand needs, and closes it once nothing has demanded it for the rest period.</summary>
    private void KeepMicrophoneCaptureToDemand()
    {
        if (router is null || microphoneCaptureEnded)
        {
            return;
        }

        if (MicrophoneCaptureDemanded)
        {
            microphoneDemandedOnlyByPreview = !MicrophoneDemandedBeyondPreview;
            StopMicrophoneCloseWake();
            if (capture is null && DemandMicrophone())
            {
                Reconsider();
            }

            return;
        }

        if (capture is null)
        {
            return;
        }

        var now = clock.Now;
        // A microphone no longer chosen or no longer there has nothing to keep open; Test timing's own capture ends with it.
        if (microphone is null || runningMicrophoneId is null || microphoneClosesAt <= now || microphoneDemandedOnlyByPreview)
        {
            CloseMicrophoneCapture();
            Publish();
        }
        else if (microphoneClosesAt is null)
        {
            var due = now + MicrophoneRestBeforeClosing;
            microphoneClosesAt = due;
            // The posted event is empty: the thread keeps capture to demand after it, as after every event.
            microphoneCloseWake = clock.WakeAt(due, () => thread.Post(() => { }));
        }
    }

    // Directions is closing: the capture closes now and nothing after this event opens it again.
    private void EndMicrophoneCapture()
    {
        microphoneCaptureEnded = true;
        CloseMicrophoneCapture();
    }

    private void CloseMicrophoneCapture()
    {
        StopMicrophoneCloseWake();
        microphoneDemandedOnlyByPreview = false;
        var streamBefore = reportedMicrophoneStream;
        capture?.Dispose();
        capture = null;
        // Audio's report of the closed stream follows; until then no block of it is taken.
        reportedMicrophoneStream = null;
        OnMicrophoneStreamChanged(streamBefore);
    }

    private void StopMicrophoneCloseWake()
    {
        microphoneCloseWake?.Dispose();
        microphoneCloseWake = null;
        microphoneClosesAt = null;
    }

    private void OnMicrophonePresence(PresenceReport report, long? stream, long order, long place)
    {
        if (place >= microphoneChosenAt)
        {
            var previousStream = reportedMicrophoneStream;
            TakeOrderedMicrophoneReport(report, stream, order);
            OnMicrophoneStreamChanged(previousStream);
        }

        Reconsider();
    }

    // A report older than one already taken, such as one still queued behind an answer, says nothing new.
    private void TakeOrderedMicrophoneReport(PresenceReport report, long? stream, long order)
    {
        if (order <= microphoneReportFloor)
        {
            return;
        }

        microphoneReportFloor = order;
        TakeMicrophoneReport(report, stream);
    }

    private sealed partial class AudioIntake
    {
        void IAudioListener.MicrophonePresenceChanged(PresenceReport report, long? microphoneStream, long order)
        {
            if (part.thread.IsCurrent && part.answersDuringChoice is { } answers)
            {
                answers.Add((report, microphoneStream, order));
                return;
            }

            part.thread.Post(place => part.OnMicrophonePresence(report, microphoneStream, order, place));
        }
    }
}
