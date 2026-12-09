using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The microphone's and the headphones' part of the view state: the saved choice, its match and presence, the options,
/// and Windows' default of that kind, with why a choice of it is missing (Composition Audio, presence; G21, G33).
/// </summary>
internal static class DeviceMessages
{
    public static JsonObject Device(AudioDevice kind, AudioDeviceView device) => new()
    {
        ["name"] = device.Name,
        ["endpointId"] = device.EndpointId,
        ["present"] = device.Present,
        ["options"] = new JsonArray([.. device.Options.Select(option => (JsonNode)new JsonObject
        {
            ["id"] = option.Id,
            ["name"] = option.Name,
        })]),
        ["windowsDefault"] = WindowsDefault(kind, device),
    };

    // "now" is what a choice of Windows' default would open; the missing words say why it opens nothing.
    private static JsonObject WindowsDefault(AudioDevice kind, AudioDeviceView device)
    {
        var missing = LackWords.WindowsDefault(kind, device);
        return new JsonObject
        {
            ["chosen"] = device.FollowsWindowsDefault,
            ["now"] = device.WindowsDefault?.Endpoint?.Name,
            ["usable"] = device.WindowsDefault?.Endpoint is not null,
            ["says"] = missing?.Says,
            ["remedy"] = missing?.Remedy,
        };
    }
}
