using System.Collections.Immutable;
using TranslationPortal.Audio;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>A user device's saved name, current Audio match and stream presence, and the options to choose from.</summary>
public sealed record AudioDeviceView(string? Name, string? EndpointId, bool Present, ImmutableArray<DeviceChoice> Options);

public sealed partial class DirectionsPart
{
    private AudioDeviceOptions deviceOptions = AudioDeviceOptions.Empty;

    private AudioDeviceView DeviceView(AudioDevice device, DeviceChoice? choice, string? runningEndpointId)
    {
        var endpoint = deviceOptions.Resolve(device, choice);
        return new AudioDeviceView(choice?.Name, endpoint?.Id, endpoint is not null && endpoint.Id == runningEndpointId, deviceOptions.For(device));
    }

    private IntentAnswer PlayHeadphoneTest()
    {
        if (router!.PlaySound(ProductSound.HeadphonesTest))
        {
            return IntentAnswer.Yes;
        }

        return document?.Headphones is { } chosen
            ? IntentAnswer.No($"The test sound could not play. Connect {chosen.Name}, or choose other headphones.")
            : IntentAnswer.No("Choose your headphones before playing the test sound.");
    }
}
