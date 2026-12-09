using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

/// <summary>The chosen microphone's presence as of one moment, ordered among Audio's microphone reports.</summary>
/// <param name="Order">Every microphone report numbered at or below it is older than this answer.</param>
internal sealed record MicrophoneAnswer(PresenceReport Report, long? Stream, long Order);

/// <summary>
/// The microphone's stream follows the caller's capture (Composition Audio, Captured sound): Audio opens it only while
/// the caller keeps capture open and closes it at once when the caller lets go, so a resting app holds no microphone.
/// While no capture is open, the chosen microphone is present while Windows lists its endpoint active and no attempt to
/// open or start a stream on that endpoint has failed since it became the one meant; opening capture retries it (Presence).
/// </summary>
public sealed partial class AudioRouter
{
    private string? meantMicrophoneId;
    private string? failedMicrophoneId;
    private long microphoneReportOrder;

    /// <summary>
    /// With capture open, opens the chosen microphone's stream again unless one runs, whatever failed before; then
    /// answers with the microphone's presence as of now. The caller holds capture open.
    /// </summary>
    internal MicrophoneAnswer RetryMicrophone()
    {
        lock (deviceGate)
        {
            ReconcileMicrophoneNow();
        }

        outbox.Drain();
        return MicrophoneNow();
    }

    /// <summary>The chosen microphone's presence as of now, numbered so the caller can drop any report made before it.</summary>
    internal MicrophoneAnswer MicrophoneNow()
    {
        lock (stateGate)
        {
            var (present, endpointId, stream) = MicrophoneStateLocked();
            return new MicrophoneAnswer(new PresenceReport(AudioDevice.Microphone, chosen, present, endpointId), stream, microphoneReportOrder);
        }
    }

    // Under deviceGate: reconciles the microphone alone against what Windows lists now.
    private void ReconcileMicrophoneNow()
    {
        if (IsShutDown())
        {
            return;
        }

        var devices = AudioDeviceOptions.From(edge.ActiveEndpoints(), edge.DefaultEndpointId(EndpointFlow.Capture), edge.DefaultEndpointId(EndpointFlow.Render));
        DeviceChoice? choice;
        lock (stateGate)
        {
            choice = chosen;
        }

        ReconcileMicrophone(devices, choice, answer: false);
    }

    /// <summary>
    /// Under deviceGate: closes a stream that failed, whose endpoint is no longer the one meant, or that no capture holds
    /// open, and while capture is open opens the endpoint meant now; then reports the microphone's presence.
    /// </summary>
    private void ReconcileMicrophone(AudioDeviceOptions devices, DeviceChoice? choice, bool answer)
    {
        var meant = devices.Resolve(AudioDevice.Microphone, choice);
        CaptureLink? oldMicrophone = null;
        bool open;
        lock (stateGate)
        {
            meantMicrophoneId = meant?.Id;
            // A failure belongs to the endpoint that failed while it stays the one meant.
            if (failedMicrophoneId != meantMicrophoneId)
            {
                failedMicrophoneId = null;
            }

            open = captureOpen;
            if (microphone is not null && (!open || microphone.Failed || microphone.EndpointId != meant?.Id))
            {
                oldMicrophone = microphone;
                microphone = null;
            }
        }

        oldMicrophone?.Stream?.Dispose();
        if (open && meant is not null && CurrentMicrophone() is null)
        {
            OpenMicrophone(meant.Id);
        }

        lock (stateGate)
        {
            ReportMicrophone(answer);
        }
    }

    private void OpenMicrophone(string endpointId)
    {
        var link = new CaptureLink(this, endpointId, ++lastMicrophoneStream);
        if (Open(() => edge.OpenCapture(endpointId, link)) is not { } stream)
        {
            lock (stateGate)
            {
                failedMicrophoneId = endpointId;
            }

            return;
        }

        lock (stateGate)
        {
            link.Stream = stream;
            microphone = link;
        }

        StartOrClose(link);
        lock (stateGate)
        {
            if (!link.Failed)
            {
                link.Started = true;
                failedMicrophoneId = null;
            }
        }
    }

    // The caller let go of capture: the stream closes now, and presence falls back to what Windows lists.
    private void CloseMicrophoneCapture()
    {
        CaptureLink? oldMicrophone;
        lock (deviceGate)
        {
            lock (stateGate)
            {
                captureOpen = false;
                (oldMicrophone, microphone) = (microphone, null);
                ReportMicrophone(answer: false);
            }

            oldMicrophone?.Stream?.Dispose();
        }

        outbox.Drain();
    }

    // Under stateGate.
    private (bool Present, string? EndpointId, long? Stream) MicrophoneStateLocked()
    {
        if (captureOpen)
        {
            return microphone is { Failed: false, Started: true } running ? (true, running.EndpointId, running.StreamNumber) : (false, null, null);
        }

        return meantMicrophoneId is { } meant && meant != failedMicrophoneId ? (true, meant, null) : (false, null, null);
    }

    // Under stateGate: reports a change of presence, endpoint or running stream, or answers a new choice.
    private void ReportMicrophone(bool answer)
    {
        if (chosen is null)
        {
            return;
        }

        var (present, endpointId, stream) = MicrophoneStateLocked();
        var report = new PresenceReport(AudioDevice.Microphone, chosen, present, endpointId);
        if (answer || microphoneReported != report || microphoneStreamReported != stream)
        {
            microphoneReported = report;
            var order = ++microphoneReportOrder;
            outbox.Post(listener => listener.MicrophonePresenceChanged(report, stream, order));
        }

        microphoneStreamReported = stream;
    }
}
