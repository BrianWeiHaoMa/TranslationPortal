using TranslationPortal.Audio;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

public sealed class MicrophoneDeviceTests
{
    [Theory]
    [InlineData("cable-recording")]
    [InlineData("identifier-no-longer-listed")]
    public void A_stored_cable_choice_opens_no_microphone_by_identifier_or_name(string identifier)
    {
        var rig = new AudioRig();
        using var capture = rig.Router.OpenMicrophoneCapture();
        var choice = new DeviceChoice(identifier, rig.Edge.CableRecording!.Endpoint.Name);

        rig.Router.ChooseMicrophone(choice);
        rig.Edge.Advance(StandInAudioEdge.Period);

        Assert.Empty(rig.DeviceOptions!.Microphones);
        Assert.Empty(rig.DeviceOptions.Headphones);
        Assert.Equal(["cable-playback"], rig.Edge.Opened);
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, choice, false), rig.Presence.Last());
        Assert.Empty(rig.Blocks);
    }

    [Fact]
    public void An_active_cable_identifier_does_not_fall_back_to_another_microphone_of_the_same_name()
    {
        var rig = new AudioRig();
        using var capture = rig.Router.OpenMicrophoneCapture();
        var cable = rig.Edge.CableRecording!.Endpoint;
        rig.Edge.AddMicrophone("physical-microphone", cable.Name);
        var choice = new DeviceChoice(cable.Id, cable.Name);

        rig.Router.ChooseMicrophone(choice);

        Assert.Equal(["cable-playback"], rig.Edge.Opened);
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, choice, false), rig.Presence.Last());
    }
}
