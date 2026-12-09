using System.Collections.Immutable;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

/// <summary>
/// What Windows names as its default device of one kind for sound other than communications, as a choice of it finds it:
/// the endpoint when it is eligible, or none, because Windows names none or names one of VB-CABLE's endpoints.
/// </summary>
public sealed record WindowsDefaultDevice(DeviceChoice? Endpoint, bool IsVirtualCable);

/// <summary>The active endpoints eligible for either device choice, shared by the picker and the streams it controls.</summary>
public sealed record AudioDeviceOptions(ImmutableArray<DeviceChoice> Microphones, ImmutableArray<DeviceChoice> Headphones)
{
    internal static readonly AudioDeviceOptions Empty = new([], []);

    private ImmutableArray<(string Id, EndpointFlow Flow)> CableEndpoints { get; init; } = [];

    private string? DefaultCaptureId { get; init; }

    private string? DefaultRenderId { get; init; }

    public DeviceChoice? Resolve(AudioDevice device, DeviceChoice? choice) => choice switch
    {
        { FollowsWindowsDefault: true } => WindowsDefault(device).Endpoint,
        not null when CableEndpoints.Contains((choice.Id, Flow(device))) => null,
        _ => ChosenDevice.Find(For(device), choice),
    };

    /// <summary>Windows' default of this kind now: never VB-CABLE's endpoint, which counts as none (Composition Audio, presence).</summary>
    public WindowsDefaultDevice WindowsDefault(AudioDevice device)
    {
        var id = Flow(device) == EndpointFlow.Capture ? DefaultCaptureId : DefaultRenderId;
        return id is null
            ? new WindowsDefaultDevice(null, IsVirtualCable: false)
            : new WindowsDefaultDevice(For(device).FirstOrDefault(endpoint => endpoint.Id == id), CableEndpoints.Contains((id, Flow(device))));
    }

    internal ImmutableArray<DeviceChoice> For(AudioDevice device) =>
        Flow(device) == EndpointFlow.Capture ? Microphones : Headphones;

    // Windows' default can move between two endpoints it already listed: that is a change of listing too.
    internal bool SameListingAs(AudioDeviceOptions other) =>
        Microphones.SequenceEqual(other.Microphones)
        && Headphones.SequenceEqual(other.Headphones)
        && CableEndpoints.SequenceEqual(other.CableEndpoints)
        && DefaultCaptureId == other.DefaultCaptureId
        && DefaultRenderId == other.DefaultRenderId;

    internal static AudioDeviceOptions From(IReadOnlyList<AudioEndpoint> active, string? defaultCaptureId = null, string? defaultRenderId = null) =>
        new(Choices(active, EndpointFlow.Capture), Choices(active, EndpointFlow.Render))
        {
            // A choice that explicitly names an active cable endpoint does not fall back to a same-name device.
            CableEndpoints = [.. active.Where(endpoint => endpoint.CableSide != VirtualCableSide.None)
                .OrderBy(endpoint => endpoint.Id, StringComparer.Ordinal).Select(endpoint => (endpoint.Id, endpoint.Flow))],
            DefaultCaptureId = ListedDefault(active, EndpointFlow.Capture, defaultCaptureId),
            DefaultRenderId = ListedDefault(active, EndpointFlow.Render, defaultRenderId),
        };

    private static EndpointFlow Flow(AudioDevice device) => device switch
    {
        AudioDevice.Microphone => EndpointFlow.Capture,
        AudioDevice.Headphones => EndpointFlow.Render,
        _ => throw new ArgumentOutOfRangeException(nameof(device)),
    };

    // A default read apart from the listing counts only while the listing has it as active.
    private static string? ListedDefault(IReadOnlyList<AudioEndpoint> active, EndpointFlow flow, string? id) =>
        id is not null && active.Any(endpoint => endpoint.Id == id && endpoint.Flow == flow) ? id : null;

    // Neither side of the cable is a user device. In particular, capturing its recording side would feed back our output.
    private static ImmutableArray<DeviceChoice> Choices(IReadOnlyList<AudioEndpoint> active, EndpointFlow flow) =>
        [.. active
            .Where(endpoint => endpoint.CableSide == VirtualCableSide.None && endpoint.Flow == flow)
            .OrderBy(endpoint => endpoint.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(endpoint => endpoint.Id, StringComparer.Ordinal)
            .Select(endpoint => new DeviceChoice(endpoint.Id, endpoint.Name))];
}
