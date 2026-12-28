using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

// A direct answer can overtake queued reports. Remember a real loss even if a retry has already recovered.
internal sealed record DeviceAnswer(PresenceReport Report, long? Stream, long Order, long LastMissingOrder)
{
    // A default can move away and back while the microphone has no stream to distinguish the two visits.
    internal long LastEndpointChange { get; init; }

    public static DeviceAnswer Unchosen(AudioDevice device) => new(new PresenceReport(device, null, false), null, 0, 0);
}

public sealed partial class AudioRouter
{
    private AudioDeviceOptions listedDevices = AudioDeviceOptions.Empty;
    private DeviceAnswer microphoneAnswer = DeviceAnswer.Unchosen(AudioDevice.Microphone);
    private DeviceAnswer headphonesAnswer = DeviceAnswer.Unchosen(AudioDevice.Headphones);

    internal DeviceAnswer MicrophoneNow()
    {
        lock (stateGate)
        {
            return microphoneAnswer;
        }
    }

    internal DeviceAnswer HeadphonesNow()
    {
        lock (stateGate)
        {
            return headphonesAnswer;
        }
    }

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

    /// <summary>Whether Windows' defaults, as listed now, give both an eligible microphone and eligible headphones.</summary>
    internal bool WindowsDefaultsListed()
    {
        lock (deviceGate)
        {
            if (IsShutDown())
            {
                return false;
            }

            var listed = SnapshotDevices();
            return listed.WindowsDefault(AudioDevice.Microphone).Endpoint is not null && listed.WindowsDefault(AudioDevice.Headphones).Endpoint is not null;
        }
    }

    // One home for enumerating active devices with Windows' console-role defaults (under deviceGate).
    private AudioDeviceOptions SnapshotDevices(IReadOnlyList<AudioEndpoint>? active = null) =>
        AudioDeviceOptions.From(active ?? edge.ActiveEndpoints(), edge.DefaultEndpointId(EndpointFlow.Capture), edge.DefaultEndpointId(EndpointFlow.Render));

    internal bool RefreshCallAppCapture(CallAppCapture lease)
    {
        ProcessesChanged();
        lock (stateGate)
        {
            return callAppSession is { Active: true, Ended: false } active && active.StreamNumber == lease.Stream;
        }
    }

    /// <summary>Resolves a new call-app choice by path against what Windows lists as selectable now, while Audio still owns its edge.</summary>
    internal (CallAppChoice? Choice, bool Unverified, CallAppChoice? Previous) FindListedCallApp(string path)
    {
        bool Matches(CallAppChoice choice) => string.Equals(choice.Path, path, StringComparison.OrdinalIgnoreCase);
        CallAppChoice? previous;
        lock (stateGate)
        {
            previous = listedCallApps?.Selectable.FirstOrDefault(Matches);
        }

        // Process-list delivery can lag a change. Refresh both choosers and capture before validating a stale pick.
        ProcessesChanged();
        lock (stateGate)
        {
            if (shutDown || listedCallApps is null)
            {
                return default;
            }

            return (listedCallApps.Selectable.FirstOrDefault(Matches),
                listedCallApps.VerificationFailed || listedCallApps.Unverified.Any(Matches), previous);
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

    // Under stateGate, publish the same completed reconciliation to synchronous callers and the listener.
    private void ReportDevicePresence(
        ref DeviceAnswer previous, DeviceChoice? choice, string? endpointId, long? stream, bool answer)
    {
        var report = new PresenceReport(previous.Report.Device, choice, endpointId is not null, endpointId);
        if (!answer && previous.Report == report && previous.Stream == stream)
        {
            return;
        }

        var order = previous.Order + 1;
        var next = new DeviceAnswer(report, stream, order, report.IsPresent ? previous.LastMissingOrder : order)
        {
            LastEndpointChange = previous.Report.EndpointId == endpointId ? previous.LastEndpointChange : order,
        };
        previous = next;
        if (choice is not null)
        {
            outbox.Post(listener => listener.DevicePresenceChanged(next));
        }
    }
}
