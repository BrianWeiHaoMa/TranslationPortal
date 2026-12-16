using TranslationPortal.Audio;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

internal readonly record struct HeadphoneOutput(string? EndpointId, long Revision);

/// <summary>
/// The headphones as Directions knows them: the choice taken from each settings document and handed to Audio, and
/// whether Audio reports that choice present (Composition Audio, presence). They count as missing until Audio answers
/// for the choice; a report about an earlier choice, or handed before this one, changes nothing. Directions' thread only.
/// </summary>
internal sealed class Headphones(Func<long> nextPlace)
{
    private bool handed;
    private DeviceChoice? choice;
    private long choiceVersion;
    private long chosenAt;
    private long revision;
    private long lastMissingRevision;
    private bool choosing;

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

    /// <summary>
    /// Hands Audio the headphones <paramref name="document"/> names when they differ from those handed before, or when
    /// an explicit headphones choice re-selects the current missing headphones; unrelated settings saves leave Audio's
    /// retry backoff undisturbed.
    /// </summary>
    public void Choose(SettingsDocument document, long headphonesChoiceVersion, AudioRouter router)
    {
        var rechosen = handed && headphonesChoiceVersion != choiceVersion;
        if (handed && document.Headphones == choice && (!rechosen || IsPresent))
        {
            choiceVersion = headphonesChoiceVersion;
            return;
        }

        handed = true;
        choice = document.Headphones;
        choiceVersion = headphonesChoiceVersion;
        var previous = RunningEndpointId;
        RunningEndpointId = null;
        chosenAt = nextPlace();
        choosing = true;
        try
        {
            router.ChooseHeadphones(choice);
        }
        finally
        {
            choosing = false;
            RecordChange(previous);
        }
    }

    /// <summary>Take Audio's synchronous answer before reconsidering a live test against the new choice.</summary>
    public bool TakeDuringChoice(PresenceReport report)
    {
        if (!choosing || report.Choice != choice)
        {
            return false;
        }

        RunningEndpointId = report.EndpointId;
        return true;
    }

    /// <summary>A presence report about the headphones, handled at <paramref name="place"/> on Directions' thread.</summary>
    public void Take(PresenceReport report, long place)
    {
        if (place >= chosenAt && report.Choice == choice)
        {
            var previous = RunningEndpointId;
            RunningEndpointId = report.EndpointId;
            RecordChange(previous);
        }
    }

    private void RecordChange(string? previous)
    {
        if (previous == RunningEndpointId)
        {
            return;
        }

        revision++;
        if (!IsPresent)
        {
            lastMissingRevision = revision;
        }
    }
}
