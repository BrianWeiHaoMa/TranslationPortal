namespace TranslationPortal.Audio.Edge;

/// <summary>
/// Recognises VB-CABLE's two endpoints (P1). Windows names an endpoint "{its name} ({its device's interface name})",
/// as in <c>CABLE Output (VB-Audio Virtual Cable)</c>; the user can rename the first part in Windows' sound settings,
/// while the second is the name VB-CABLE's driver gives its device. So the cable is the device whose interface name is
/// exactly <see cref="DeviceName"/>: VB-Audio's other cables, such as <c>VB-Audio Hi-Fi Cable</c>, carry other names.
/// </summary>
public static class VirtualCable
{
    public const string DeviceName = "VB-Audio Virtual Cable";

    /// <summary>Which side of VB-CABLE an endpoint of this flow on a device with this interface name is.</summary>
    public static VirtualCableSide SideOf(EndpointFlow flow, string? deviceInterfaceName) =>
        !string.Equals(deviceInterfaceName, DeviceName, StringComparison.Ordinal) ? VirtualCableSide.None
        : flow == EndpointFlow.Render ? VirtualCableSide.Playback
        : VirtualCableSide.Recording;

    /// <summary>VB-CABLE's recording endpoint among <paramref name="active"/>, the one call apps list as the virtual microphone, or null.</summary>
    public static AudioEndpoint? RecordingEndpoint(IReadOnlyList<AudioEndpoint> active) =>
        active.FirstOrDefault(endpoint => endpoint.Flow == EndpointFlow.Capture && endpoint.CableSide == VirtualCableSide.Recording);
}
