using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

public sealed partial class AudioRouter
{
    private AudioDeviceOptions listedDevices = AudioDeviceOptions.Empty;

    /// <summary>Resolves a new choice by ID against what Windows lists now, while Audio still owns its edge.</summary>
    internal DeviceChoice? FindListedDevice(AudioDevice device, string endpointId)
    {
        lock (deviceGate)
        {
            // Notification delivery can lag a removal or rename. A save validates against a fresh enumeration.
            return IsShutDown() ? null : AudioDeviceOptions.From(edge.ActiveEndpoints()).For(device)
                .FirstOrDefault(choice => choice.Id == endpointId);
        }
    }

    // Publish after reconciling streams, so a synchronous failure at startup cannot drain this callback.
    private void ReportDeviceOptions(AudioDeviceOptions next)
    {
        lock (stateGate)
        {
            if (!next.SameListingAs(listedDevices))
            {
                listedDevices = next;
                outbox.Post(listener => listener.DeviceOptionsChanged(next));
            }
        }
    }

    // Under stateGate, report a change in the running endpoint even when the stored choice and readiness are unchanged.
    private void ReportDevicePresence(
        AudioDevice device, DeviceChoice? choice, string? runningId, bool answer, ref PresenceReport? previous,
        long? microphoneStream = null)
    {
        if (choice is null)
        {
            return;
        }

        var report = new PresenceReport(device, choice, runningId is not null, runningId);
        if (answer || previous != report)
        {
            previous = report;
            outbox.Post(listener => listener.PresenceChanged(report, microphoneStream));
        }
    }
}
