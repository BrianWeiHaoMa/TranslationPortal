using TranslationPortal.Audio;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// The headphones as Directions knows them: the choice taken from each settings document and handed to Audio, and
/// whether Audio reports that choice present (Composition Audio, presence). They count as missing until Audio answers
/// for the choice; a report about an earlier choice, or handed before this one, changes nothing. Directions' thread only.
/// </summary>
internal sealed class Headphones(Func<long> nextPlace)
{
    private bool handed;
    private DeviceChoice? choice;
    private long chosenAt;
    private bool choosing;

    /// <summary>Whether the chosen headphones are present: Windows lists them active and their stream runs.</summary>
    public bool IsPresent => RunningEndpointId is not null;

    public string? RunningEndpointId { get; private set; }

    /// <summary>Hands Audio the headphones <paramref name="document"/> names, when they differ from those handed before.</summary>
    public void Choose(SettingsDocument document, AudioRouter router)
    {
        if (handed && document.Headphones == choice)
        {
            return;
        }

        handed = true;
        choice = document.Headphones;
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
            RunningEndpointId = report.EndpointId;
        }
    }
}
