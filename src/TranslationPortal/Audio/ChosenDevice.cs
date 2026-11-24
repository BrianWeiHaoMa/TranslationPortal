using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

/// <summary>Which endpoint a stored device choice means now (Composition Audio, presence).</summary>
internal static class ChosenDevice
{
    /// <summary>
    /// The active endpoint of the flow with the stored identifier or, when none has it, the only active one of that flow
    /// with the stored name; null when there is neither, or two share the name.
    /// </summary>
    public static AudioEndpoint? Find(IReadOnlyList<AudioEndpoint> active, DeviceChoice choice, EndpointFlow flow)
    {
        var ofFlow = active.Where(endpoint => endpoint.Flow == flow).ToList();
        var byId = ofFlow.FirstOrDefault(endpoint => endpoint.Id == choice.Id);
        if (byId is not null)
        {
            return byId;
        }

        var byName = ofFlow.Where(endpoint => endpoint.Name == choice.Name).ToList();
        return byName.Count == 1 ? byName[0] : null;
    }
}
