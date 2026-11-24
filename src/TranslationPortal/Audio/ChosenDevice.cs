using System.Collections.Immutable;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

/// <summary>Which endpoint a stored device choice means now (Composition Audio, presence).</summary>
internal static class ChosenDevice
{
    /// <summary>
    /// The eligible endpoint with the stored identifier or, when none has it, the only eligible one with the stored
    /// name; null when there is neither, or two share the name.
    /// </summary>
    public static DeviceChoice? Find(ImmutableArray<DeviceChoice> active, DeviceChoice? choice)
    {
        if (choice is null)
        {
            return null;
        }

        var byId = active.FirstOrDefault(endpoint => endpoint.Id == choice.Id);
        if (byId is not null)
        {
            return byId;
        }

        var byName = active.Where(endpoint => endpoint.Name == choice.Name).Take(2).ToList();
        return byName.Count == 1 ? byName[0] : null;
    }
}
