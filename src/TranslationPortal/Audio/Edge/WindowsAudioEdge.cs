using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio.Edge;

/// <summary>
/// Audio's edge on Windows: WASAPI in shared mode through NAudio (Foundations: Audio). It lists the endpoints Windows
/// lists as active, raises <see cref="EndpointsChanged"/> on a thread of its own whenever Windows reports one added,
/// removed, enabled, disabled, or renamed (S7), or its console-role default changes, and also once a stream it opened has failed, since Windows may list its endpoint
/// active again before that failure shows. It opens streams on an endpoint's identifier, and never sets a volume, a
/// mute, or a default device (R2). Disposing it ends its subscription; the streams it opened are their opener's to dispose.
/// </summary>
public sealed class WindowsAudioEdge : IAudioEdge, IDisposable
{
    private static readonly TimeSpan Buffer = TimeSpan.FromMilliseconds(20);

    private readonly IClock clock;
    private readonly MMDeviceEnumerator enumerator;
    private readonly MMDeviceNotificationClient notifications;
    private readonly EndpointNotices notices;
    private readonly EndpointNotices processNotices;
    private readonly WindowsProcessSnapshot processes = new();
    private bool disposed;

    public WindowsAudioEdge(IClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        this.clock = clock;
        notices = new EndpointNotices(() => EndpointsChanged?.Invoke());
        processNotices = new EndpointNotices(() => ProcessesChanged?.Invoke());
        enumerator = new MMDeviceEnumerator();

        // Raised on Windows' notification thread, which only marks a notice pending (S7).
        notifications = enumerator.CreateNotificationClient(useSynchronizationContext: false);
        notifications.DeviceAdded += (_, _) => notices.Notify();
        notifications.DeviceRemoved += (_, _) => notices.Notify();
        notifications.DeviceStateChanged += (_, _) => notices.Notify();

        // Only the console role: the communications default is never followed (Composition Audio, presence).
        notifications.DefaultDeviceChanged += (_, change) =>
        {
            if (change.Role == Role.Console)
            {
                notices.Notify();
            }
        };
        notifications.PropertyValueChanged += (_, change) =>
        {
            if (change.PropertyKey.Equals(PropertyKeys.PKEY_Device_FriendlyName)
                || change.PropertyKey.Equals(PropertyKeys.PKEY_DeviceInterface_FriendlyName))
            {
                notices.Notify();
            }
        };
    }

    public event Action? EndpointsChanged;

    public event Action? ProcessesChanged;

    public IClock Clock => clock;

    public int CurrentProcessId => Environment.ProcessId;

    public IReadOnlyList<RunningProcess>? RunningProcesses() => disposed ? null : processes.Capture();

    public IReadOnlyList<CaptureSession>? CaptureSessions(string endpointId) =>
        disposed ? null : WindowsCaptureSessions.Read(enumerator, endpointId);

    public IEdgeStream OpenProcessLoopback(ProcessIdentity process, ICaptureTarget target)
    {
        ObjectDisposedException.ThrowIf(disposed, this);

        // Dispatch on processNotices' own thread, never synchronously on NAudio's recorder thread (where Dispose joins).
        return new WindowsProcessLoopback(process, target, clock, processNotices.Notify);
    }

    public IReadOnlyList<AudioEndpoint> ActiveEndpoints()
    {
        var endpoints = new List<AudioEndpoint>();
        MMDeviceCollection devices;
        try
        {
            devices = enumerator.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active);
        }
        catch (COMException)
        {
            // What Windows cannot list counts as missing (the G21 entry).
            return endpoints;
        }

        using (devices)
        {
            foreach (var device in devices)
            {
                using (device)
                {
                    try
                    {
                        var flow = device.DataFlow == DataFlow.Capture ? EndpointFlow.Capture : EndpointFlow.Render;
                        endpoints.Add(new AudioEndpoint(device.ID, device.FriendlyName, flow, VirtualCable.SideOf(flow, device.DeviceFriendlyName)));
                    }
                    catch (COMException)
                    {
                        // An endpoint that went while being listed is not listed.
                    }
                }
            }
        }

        return endpoints;
    }

    public string? DefaultEndpointId(EndpointFlow flow)
    {
        if (disposed)
        {
            return null;
        }

        try
        {
            if (!enumerator.TryGetDefaultAudioEndpoint(flow == EndpointFlow.Capture ? DataFlow.Capture : DataFlow.Render, Role.Console, out var device))
            {
                return null;
            }

            using (device)
            {
                return device.State == DeviceState.Active ? device.ID : null;
            }
        }
        catch (COMException)
        {
            // What Windows cannot tell counts as missing (the G21 entry).
            return null;
        }
    }

    public IEdgeStream OpenCapture(string endpointId, ICaptureTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return new WasapiStream(Activate(endpointId, DataFlow.Capture), new WasapiCapture(target, clock), Buffer, "Audio capture", notices.Notify);
    }

    public IEdgeStream OpenRender(string endpointId, IRenderSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new WasapiStream(Activate(endpointId, DataFlow.Render), new WasapiRender(source, clock), Buffer, "Audio render", notices.Notify);
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        notifications.Dispose();
        notices.Dispose();
        processNotices.Dispose();
        enumerator.Dispose();
    }

    /// <summary>An audio client on the active endpoint of this flow with this identifier, never one found through a role.</summary>
    private AudioClient Activate(string endpointId, DataFlow flow)
    {
        ArgumentNullException.ThrowIfNull(endpointId);
        ObjectDisposedException.ThrowIf(disposed, this);
        try
        {
            using var device = enumerator.GetDevice(endpointId);
            if (device.State != DeviceState.Active || device.DataFlow != flow)
            {
                throw new AudioEdgeException($"No active {flow} endpoint {endpointId}.");
            }

            return device.CreateAudioClient();
        }
        catch (COMException failure)
        {
            throw new AudioEdgeException($"No active {flow} endpoint {endpointId}: {failure.Message}");
        }
    }
}
