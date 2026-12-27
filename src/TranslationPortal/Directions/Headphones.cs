namespace TranslationPortal.Directions;

internal readonly record struct HeadphoneOutput(string? EndpointId, long Revision);

/// <summary>
/// The running headphones as Directions knows them. A replacement stream can have the same endpoint identifier.
/// </summary>
internal sealed class Headphones
{
    private long? stream;
    private long revision;
    private long lastMissingRevision;

    /// <summary>Whether the chosen headphones are present: Windows lists them active and their stream runs.</summary>
    public bool IsPresent => RunningEndpointId is not null;

    public string? RunningEndpointId { get; private set; }

    public HeadphoneOutput Output => new(RunningEndpointId, revision);

    // Audio can report a clip loss before it reports the output missing. For that setback, count the lost output
    // as missing until Audio reports a change, without using a clip's outcome to change the routes' device state.
    public bool LostOutputStillReported(HeadphoneOutput? lostOutput) => IsPresent && lostOutput == Output;

    public bool WorkingOutputChanged(HeadphoneOutput? lostOutput) =>
        IsPresent && lostOutput is { EndpointId: not null } output
        && output.Revision < revision && output.Revision >= lastMissingRevision;

    public void Take(string? endpointId, long? streamNumber)
    {
        if (RunningEndpointId == endpointId && stream == streamNumber)
        {
            return;
        }

        RunningEndpointId = endpointId;
        stream = streamNumber;
        revision++;
        if (!IsPresent)
        {
            lastMissingRevision = revision;
        }
    }
}
