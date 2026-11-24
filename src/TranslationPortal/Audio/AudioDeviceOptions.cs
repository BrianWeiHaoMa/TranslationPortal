using System.Collections.Immutable;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

/// <summary>The active endpoints eligible for either device choice, shared by the picker and the streams it controls.</summary>
public sealed record AudioDeviceOptions(ImmutableArray<DeviceChoice> Microphones, ImmutableArray<DeviceChoice> Headphones)
{
    internal static readonly AudioDeviceOptions Empty = new([], []);

    private ImmutableArray<(string Id, EndpointFlow Flow)> CableEndpoints { get; init; } = [];

    public DeviceChoice? Resolve(AudioDevice device, DeviceChoice? choice) =>
        choice is not null && CableEndpoints.Contains((choice.Id, Flow(device))) ? null : ChosenDevice.Find(For(device), choice);

    internal ImmutableArray<DeviceChoice> For(AudioDevice device) =>
        Flow(device) == EndpointFlow.Capture ? Microphones : Headphones;

    internal bool SameListingAs(AudioDeviceOptions other) =>
        Microphones.SequenceEqual(other.Microphones)
        && Headphones.SequenceEqual(other.Headphones)
        && CableEndpoints.SequenceEqual(other.CableEndpoints);

    internal static AudioDeviceOptions From(IReadOnlyList<AudioEndpoint> active) =>
        new(Choices(active, EndpointFlow.Capture), Choices(active, EndpointFlow.Render))
        {
            // A choice that explicitly names an active cable endpoint does not fall back to a same-name device.
            CableEndpoints = [.. active.Where(endpoint => endpoint.CableSide != VirtualCableSide.None)
                .OrderBy(endpoint => endpoint.Id, StringComparer.Ordinal).Select(endpoint => (endpoint.Id, endpoint.Flow))],
        };

    private static EndpointFlow Flow(AudioDevice device) => device switch
    {
        AudioDevice.Microphone => EndpointFlow.Capture,
        AudioDevice.Headphones => EndpointFlow.Render,
        _ => throw new ArgumentOutOfRangeException(nameof(device)),
    };

    // Neither side of the cable is a user device. In particular, capturing its recording side would feed back our output.
    private static ImmutableArray<DeviceChoice> Choices(IReadOnlyList<AudioEndpoint> active, EndpointFlow flow) =>
        [.. active
            .Where(endpoint => endpoint.CableSide == VirtualCableSide.None && endpoint.Flow == flow)
            .OrderBy(endpoint => endpoint.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(endpoint => endpoint.Id, StringComparer.Ordinal)
            .Select(endpoint => new DeviceChoice(endpoint.Id, endpoint.Name))];
}
