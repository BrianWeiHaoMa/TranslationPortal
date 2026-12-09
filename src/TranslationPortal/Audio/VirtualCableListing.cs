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
    /// <summary>
    /// The programs recording from the recording endpoint now, by name, each once and in order, empty when Windows lists
    /// none; null while that is unknown: before the first read, after a read Windows refused, and without the endpoint.
    /// </summary>
    public IReadOnlyList<string>? RecordingPrograms { get; init; }

    /// <summary>The recording endpoint's identifier, which the recording programs are read from; not part of the listing's value.</summary>
    internal string? RecordingEndpointId { get; init; }

    /// <summary>What <paramref name="active"/>, the endpoints Windows lists as active, holds of VB-CABLE.</summary>
    internal static VirtualCableListing Of(IReadOnlyList<AudioEndpoint> active)
    {
        var recording = VirtualCable.RecordingEndpoint(active);
        return new VirtualCableListing(active.Any(endpoint => endpoint.CableSide != VirtualCableSide.None), recording?.Name)
        {
            RecordingEndpointId = recording?.Id,
        };
    }

    public bool Equals(VirtualCableListing? other) =>
        other is not null
        && Listed == other.Listed
        && MicrophoneName == other.MicrophoneName
        && (RecordingPrograms is null ? other.RecordingPrograms is null : other.RecordingPrograms is not null && RecordingPrograms.SequenceEqual(other.RecordingPrograms));

    public override int GetHashCode() => HashCode.Combine(Listed, MicrophoneName, RecordingPrograms?.Count);
}

/// <summary>Audio's report of VB-CABLE's listing, beside its presence.</summary>
public sealed partial class AudioRouter
{
    private VirtualCableListing? listingReported;

    /// <summary>Reports VB-CABLE's listing at the start and whenever it changes. Under stateGate, so it keeps its place among the reports.</summary>
    private void ReportListing(VirtualCableListing listing)
    {
        listing = WithRecordingProgramsLocked(listing);
        var changed = listing != listingReported;

        // Kept even when equal, so it always names the endpoint now read from.
        listingReported = listing;
        if (changed)
        {
            outbox.Post(listener => listener.VirtualCableListed(listing));
        }
    }
}
