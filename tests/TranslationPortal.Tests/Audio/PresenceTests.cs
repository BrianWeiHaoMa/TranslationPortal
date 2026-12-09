using TranslationPortal.Audio;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// A device is present while Windows lists it active and its stream runs; a chosen device is the active endpoint with
/// its stored identifier or, when none has it, the only one of its kind with its stored name (Composition Audio, S7).
/// </summary>
public sealed class PresenceTests
{
    [Fact]
    public void The_virtual_microphones_presence_is_reported_from_the_start_before_any_microphone_is_chosen()
    {
        var present = new AudioRig();
        var missing = new AudioRig(withCable: false);

        Assert.Equal([new PresenceReport(AudioDevice.VirtualMicrophone, null, true)], present.Presence);
        Assert.Equal(["cable-playback"], present.Edge.Opened);
        Assert.Equal([new PresenceReport(AudioDevice.VirtualMicrophone, null, false)], missing.Presence);
    }

    [Fact]
    public void The_virtual_microphone_going_and_returning_is_reported_and_so_is_its_stream_failing()
    {
        var rig = new AudioRig();

        rig.Cable!.Remove();
        rig.Cable.Return();
        rig.Cable.FailStream();

        Assert.Equal(
            [true, false, true, false],
            rig.Presence.Where(report => report.Device == AudioDevice.VirtualMicrophone).Select(report => report.IsPresent));
    }

    [Fact]
    public void The_virtual_microphone_is_missing_while_VB_CABLEs_recording_side_is_not_listed_active()
    {
        var rig = new AudioRig();

        rig.Edge.CableRecording!.Remove();
        rig.Edge.CableRecording.Return();

        Assert.Equal(
            [true, false, true],
            rig.Presence.Where(report => report.Device == AudioDevice.VirtualMicrophone).Select(report => report.IsPresent));
        Assert.True(rig.Cable!.Stream!.IsRunning);
    }

    [Fact]
    public void A_chosen_microphone_is_the_active_endpoint_with_its_identifier_and_opens_only_with_capture()
    {
        var rig = new AudioRig();
        rig.Edge.AddMicrophone("mic-a", "USB Microphone");
        rig.Edge.AddMicrophone("mic-b", "Headset Microphone");
        var choice = new DeviceChoice("mic-b", "USB Microphone");

        rig.Router.ChooseMicrophone(choice);

        Assert.Equal(new PresenceReport(AudioDevice.Microphone, choice, true, "mic-b"), rig.Presence.Last());
        Assert.DoesNotContain("mic-b", rig.Edge.Opened);
        using var capture = rig.Router.OpenMicrophoneCapture();
        Assert.Equal("mic-b", rig.Edge.Opened.Last());
    }

    [Fact]
    public void When_no_endpoint_has_the_identifier_the_only_active_one_of_its_kind_with_the_name_is_chosen()
    {
        var rig = new AudioRig();
        rig.Edge.AddMicrophone("mic-new-id", "USB Microphone");
        var choice = new DeviceChoice("mic-old-id", "USB Microphone");

        rig.Router.ChooseMicrophone(choice);
        using var capture = rig.Router.OpenMicrophoneCapture();

        Assert.Equal(new PresenceReport(AudioDevice.Microphone, choice, true, "mic-new-id"), rig.Presence.Last());
        Assert.Equal("mic-new-id", rig.Edge.Opened.Last());
    }

    [Fact]
    public void Two_endpoints_with_the_stored_name_and_none_with_the_identifier_is_missing()
    {
        var rig = new AudioRig();
        rig.Edge.AddMicrophone("mic-1", "USB Microphone");
        rig.Edge.AddMicrophone("mic-2", "USB Microphone");
        var choice = new DeviceChoice("mic-old-id", "USB Microphone");

        rig.Router.ChooseMicrophone(choice);

        Assert.Equal(new PresenceReport(AudioDevice.Microphone, choice, false), rig.Presence.Last());
        Assert.Equal(["cable-playback"], rig.Edge.Opened);
    }

    [Fact]
    public void A_playback_endpoint_with_the_stored_name_is_not_a_microphone()
    {
        var rig = new AudioRig();
        var choice = new DeviceChoice("mic-old-id", "CABLE Input (VB-Audio Virtual Cable)");

        rig.Router.ChooseMicrophone(choice);

        Assert.Equal(new PresenceReport(AudioDevice.Microphone, choice, false), rig.Presence.Last());
    }

    [Fact]
    public void A_listed_microphone_whose_stream_has_failed_is_missing_and_its_return_is_reported()
    {
        var rig = new AudioRig();
        var microphone = rig.ChooseMicrophone();
        var choice = new DeviceChoice("mic-1", "Headset Microphone");

        microphone.FailStream();
        Assert.True(microphone.IsActive);
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, choice, false), rig.Presence.Last());

        microphone.Remove();
        microphone.Return();

        // Present on the listing when chosen, then again with its running stream once capture opens.
        Assert.Equal(
            [true, true, false, true],
            rig.Presence.Where(report => report.Device == AudioDevice.Microphone).Select(report => report.IsPresent));
        Assert.True(microphone.Stream!.IsRunning);
    }

    [Fact]
    public void A_microphone_whose_stream_cannot_be_opened_is_missing()
    {
        var rig = new AudioRig();
        var microphone = rig.Edge.AddMicrophone("mic-1", "Headset Microphone");
        microphone.RefusesToOpen = true;
        var choice = new DeviceChoice("mic-1", "Headset Microphone");

        rig.Router.ChooseMicrophone(choice);
        using var capture = rig.Router.OpenMicrophoneCapture();

        Assert.Equal(new PresenceReport(AudioDevice.Microphone, choice, false), rig.Presence.Last());
    }

    [Fact]
    public void Choosing_another_microphone_is_answered_with_that_ones_presence_and_the_first_is_closed()
    {
        var rig = new AudioRig();
        var first = rig.ChooseMicrophone();
        var other = new DeviceChoice("mic-elsewhere", "Desk Microphone");

        rig.Router.ChooseMicrophone(other);

        Assert.Equal(new PresenceReport(AudioDevice.Microphone, other, false), rig.Presence.Last());
        Assert.True(first.Stream!.IsDisposed);

        rig.Edge.AddMicrophone("mic-elsewhere", "Desk Microphone");

        Assert.Equal(new PresenceReport(AudioDevice.Microphone, other, true, other.Id), rig.Presence.Last());
    }

    [Fact]
    public void The_same_choice_handed_again_is_answered_again_without_reopening()
    {
        var rig = new AudioRig();
        rig.ChooseMicrophone();
        var choice = new DeviceChoice("mic-1", "Headset Microphone");
        var opened = rig.Edge.Opened.Count;

        rig.Router.ChooseMicrophone(choice);

        Assert.Equal(new PresenceReport(AudioDevice.Microphone, choice, true, choice.Id), rig.Presence.Last());
        Assert.Equal(opened, rig.Edge.Opened.Count);
    }

    [Fact]
    public void No_microphone_chosen_closes_the_one_that_was_and_reports_nothing_more_about_it()
    {
        var rig = new AudioRig();
        var microphone = rig.ChooseMicrophone();
        var reports = rig.Presence.Count();

        rig.Router.ChooseMicrophone(null);
        microphone.Remove();

        Assert.True(microphone.Stream!.IsDisposed);
        Assert.Equal(reports, rig.Presence.Count());
    }
}
