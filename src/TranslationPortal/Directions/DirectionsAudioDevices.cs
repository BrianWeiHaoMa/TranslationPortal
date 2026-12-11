using System.Collections.Immutable;
using TranslationPortal.Audio;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// A user device's saved name (<see cref="WindowsDefaultName"/> for Windows' default), current Audio match and stream
/// presence, the options to choose from, whether the choice follows Windows' default, and what Windows names as that
/// default now.
/// </summary>
public sealed record AudioDeviceView(
    string? Name,
    string? EndpointId,
    bool Present,
    ImmutableArray<DeviceChoice> Options,
    bool FollowsWindowsDefault = false,
    WindowsDefaultDevice? WindowsDefault = null)
{
    /// <summary>How a choice of Windows' default is named, since it stores no device name (G23, G31).</summary>
    public const string WindowsDefaultName = "Windows default";
}

public sealed partial class DirectionsPart
{
    private AudioDeviceOptions deviceOptions = AudioDeviceOptions.Empty;

    private AudioDeviceView DeviceView(AudioDevice device, DeviceChoice? choice, string? runningEndpointId)
    {
        var endpoint = deviceOptions.Resolve(device, choice);
        var followsDefault = choice is { FollowsWindowsDefault: true };

        // Audio runs a default's stream only on the endpoint Windows names now, and can report it running before the
        // listing that names it arrives: a listed endpoint it runs is the present default, never a missing one.
        if (followsDefault && runningEndpointId is not null && deviceOptions.For(device).FirstOrDefault(listed => listed.Id == runningEndpointId) is { } running)
        {
            endpoint = running;
        }

        return new AudioDeviceView(
            followsDefault ? AudioDeviceView.WindowsDefaultName : choice?.Name,
            endpoint?.Id,
            endpoint is not null && endpoint.Id == runningEndpointId,
            deviceOptions.For(device),
            followsDefault,
            deviceOptions.WindowsDefault(device));
    }

    private IntentAnswer PlayHeadphoneTest()
    {
        if (router!.PlaySound(ProductSound.HeadphonesTest, gain: 1))
        {
            return IntentAnswer.Yes;
        }

        return document?.Headphones is { } chosen
            ? IntentAnswer.No(chosen.FollowsWindowsDefault
                ? "The test sound could not play. Make working headphones Windows' default playback device, or choose headphones in Audio."
                : $"The test sound could not play. Connect {chosen.Name}, or choose other headphones.")
            : IntentAnswer.No("Choose your headphones before playing the test sound.");
    }
}
