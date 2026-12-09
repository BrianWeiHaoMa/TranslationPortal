using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// A device chosen as Windows' default (Composition Audio, presence): the endpoint Windows names as its default of that
/// kind for sound other than communications, opened by its identifier; missing while Windows names none, names one of
/// VB-CABLE's endpoints, or names one whose stream does not run; and followed when Windows names another.
/// </summary>
public sealed class WindowsDefaultDeviceTests
{
    private const int Rate = 48_000;

    [Fact]
    public void A_microphone_following_Windows_opens_the_default_by_its_identifier_and_moves_when_the_default_moves()
    {
        var rig = new AudioRig();
        using var capture = rig.Router.OpenMicrophoneCapture();
        var first = rig.Edge.AddMicrophone("mic-1", "Headset Microphone");
        var second = rig.Edge.AddMicrophone("mic-2", "Desk Microphone");
        rig.Edge.SetDefault(EndpointFlow.Capture, second);

        rig.Router.ChooseMicrophone(DeviceChoice.WindowsDefault);
        Assert.Equal(["cable-playback", "mic-2"], rig.Edge.Opened);
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, DeviceChoice.WindowsDefault, true, "mic-2"), rig.Presence.Last());

        rig.Edge.SetDefault(EndpointFlow.Capture, first);
        rig.Edge.Advance(StandInAudioEdge.Period);

        Assert.Equal(["cable-playback", "mic-2", "mic-1"], rig.Edge.Opened);
        Assert.False(second.Stream!.IsRunning);
        Assert.True(first.Stream!.IsRunning);
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, DeviceChoice.WindowsDefault, true, "mic-1"), rig.Presence.Last());
        Assert.NotEmpty(rig.Blocks);
    }

    [Fact]
    public void A_move_of_the_default_between_two_listed_devices_is_published_as_a_new_listing()
    {
        var rig = new AudioRig();
        var first = rig.Edge.AddHeadphones("headphones-1", "Headphones (USB Audio)");
        var second = rig.Edge.AddHeadphones("speakers-1", "Speakers (Realtek)");
        rig.Edge.SetDefault(EndpointFlow.Render, first);
        Assert.Equal("headphones-1", rig.DeviceOptions!.WindowsDefault(AudioDevice.Headphones).Endpoint!.Id);

        rig.Edge.SetDefault(EndpointFlow.Render, second);

        Assert.Equal(new DeviceChoice("speakers-1", "Speakers (Realtek)"), rig.DeviceOptions!.WindowsDefault(AudioDevice.Headphones).Endpoint);
    }

    [Fact]
    public void A_default_that_is_VB_CABLE_is_missing_and_opens_nothing_on_the_cable()
    {
        var rig = new AudioRig();
        using var capture = rig.Router.OpenMicrophoneCapture();
        rig.Edge.AddMicrophone("mic-1", "Headset Microphone");
        rig.Edge.SetDefault(EndpointFlow.Capture, rig.Edge.CableRecording);
        rig.Edge.SetDefault(EndpointFlow.Render, rig.Cable);

        rig.Router.ChooseMicrophone(DeviceChoice.WindowsDefault);
        rig.Router.ChooseHeadphones(DeviceChoice.WindowsDefault);
        rig.Edge.Advance(StandInAudioEdge.Period);

        Assert.Equal(["cable-playback"], rig.Edge.Opened);
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, DeviceChoice.WindowsDefault, false), rig.Presence.Last(report => report.Device == AudioDevice.Microphone));
        Assert.Equal(new PresenceReport(AudioDevice.Headphones, DeviceChoice.WindowsDefault, false), rig.Presence.Last(report => report.Device == AudioDevice.Headphones));
        Assert.Equal(new WindowsDefaultDevice(null, IsVirtualCable: true), rig.DeviceOptions!.WindowsDefault(AudioDevice.Microphone));
        Assert.Equal(new WindowsDefaultDevice(null, IsVirtualCable: true), rig.DeviceOptions.WindowsDefault(AudioDevice.Headphones));
        Assert.Empty(rig.Blocks);
    }

    [Fact]
    public void With_no_default_or_a_default_that_will_not_open_the_choice_is_missing()
    {
        var rig = new AudioRig();
        using var capture = rig.Router.OpenMicrophoneCapture();
        var microphone = rig.Edge.AddMicrophone("mic-1", "Headset Microphone");

        rig.Router.ChooseMicrophone(DeviceChoice.WindowsDefault);
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, DeviceChoice.WindowsDefault, false), rig.Presence.Last());
        Assert.Equal(new WindowsDefaultDevice(null, IsVirtualCable: false), rig.DeviceOptions!.WindowsDefault(AudioDevice.Microphone));

        microphone.RefusesToOpen = true;
        rig.Edge.SetDefault(EndpointFlow.Capture, microphone);
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, DeviceChoice.WindowsDefault, false), rig.Presence.Last());
        Assert.Equal("mic-1", rig.DeviceOptions!.WindowsDefault(AudioDevice.Microphone).Endpoint!.Id);

        microphone.RefusesToOpen = false;
        rig.Edge.RaiseEndpointsChanged();
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, DeviceChoice.WindowsDefault, true, "mic-1"), rig.Presence.Last());
    }

    [Fact]
    public void Headphones_following_Windows_lose_the_clip_playing_when_the_default_moves_and_play_the_next_on_the_new_default()
    {
        var rig = new AudioRig();
        var first = rig.Edge.AddHeadphones("headphones-1", "Headphones (USB Audio)", StandInAudioEdge.Mono48k);
        var second = rig.Edge.AddHeadphones("speakers-1", "Speakers (Realtek)", StandInAudioEdge.Mono48k);
        rig.Edge.SetDefault(EndpointFlow.Render, first);
        rig.Router.ChooseHeadphones(DeviceChoice.WindowsDefault);
        rig.Router.PlayOnHeadphones(new Clip(1, Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));

        rig.Edge.SetDefault(EndpointFlow.Render, second);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));

        Assert.Equal(new ClipEvent(1, null, ClipEnd.LostWithEndpoint), rig.ClipEvents.Last());
        Assert.Equal(new PresenceReport(AudioDevice.Headphones, DeviceChoice.WindowsDefault, true, "speakers-1"), rig.Presence.Last());
        rig.Router.PlayOnHeadphones(new Clip(2, Signals.Constant(0.5f, TimeSpan.FromMilliseconds(200), Rate), Rate, 1));
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal(Rate / 5, second.Handed.Count(sample => sample == 0.5f));
        Assert.Equal(new ClipEvent(2, null, ClipEnd.PlayedWhole), rig.ClipEvents.Last());
    }

    [Fact]
    public void Whether_both_defaults_can_serve_is_read_fresh_from_Windows()
    {
        var rig = new AudioRig();
        var microphone = rig.Edge.AddMicrophone("mic-1", "Headset Microphone");
        var headphones = rig.Edge.AddHeadphones();
        rig.Edge.SetDefault(EndpointFlow.Capture, microphone, notify: false);
        Assert.False(rig.Router.WindowsDefaultsListed());

        rig.Edge.SetDefault(EndpointFlow.Render, headphones, notify: false);
        Assert.True(rig.Router.WindowsDefaultsListed());

        rig.Edge.SetDefault(EndpointFlow.Render, rig.Cable, notify: false);
        Assert.False(rig.Router.WindowsDefaultsListed());
    }
}
