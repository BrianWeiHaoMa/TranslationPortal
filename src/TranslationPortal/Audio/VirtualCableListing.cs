using TranslationPortal.Audio.Edge;

namespace TranslationPortal.Audio;

/// <summary>
/// What Windows lists of VB-CABLE (G20, P1): whether it lists either of its endpoints active, and the name it gives the
/// recording endpoint, which call apps list as the virtual microphone, while it lists that one (null otherwise, which
/// Audio's presence of the virtual microphone also reads). Windows lists neither when VB-CABLE is not installed and when
/// both are disabled, which nothing here tells apart.
/// </summary>
public sealed record VirtualCableListing(bool Listed, string? MicrophoneName)
{
    /// <summary>What <paramref name="active"/>, the endpoints Windows lists as active, holds of VB-CABLE.</summary>
    internal static VirtualCableListing Of(IReadOnlyList<AudioEndpoint> active)
    {
        var recording = active.FirstOrDefault(endpoint => endpoint.Flow == EndpointFlow.Capture && endpoint.CableSide == VirtualCableSide.Recording);
        return new VirtualCableListing(active.Any(endpoint => endpoint.CableSide != VirtualCableSide.None), recording?.Name);
    }
}

/// <summary>Audio's report of VB-CABLE's listing, beside its presence.</summary>
public sealed partial class AudioRouter
{
    private VirtualCableListing? listingReported;

    /// <summary>Reports VB-CABLE's listing at the start and whenever it changes. Under stateGate, so it keeps its place among the reports.</summary>
    private void ReportListing(VirtualCableListing listing)
    {
        if (listing != listingReported)
        {
            listingReported = listing;
            outbox.Post(listener => listener.VirtualCableListed(listing));
        }
    }
}
