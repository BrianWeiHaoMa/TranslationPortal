using TranslationPortal.Audio;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// Audio's report of what Windows lists of VB-CABLE (G20, P1): the name Windows gives its recording endpoint, as call
/// apps list it, and whether either endpoint is listed at all, from the start and at every change.
/// </summary>
public sealed class VirtualCableListingTests
{
    [Fact]
    public void At_the_start_Audio_reports_the_recording_endpoints_name_or_that_no_vb_cable_is_listed()
    {
        var present = new AudioRig();
        var absent = new AudioRig(withCable: false);

        Assert.Equal([new VirtualCableListing(true, "CABLE Output (VB-Audio Virtual Cable)")], present.Listings);
        Assert.Equal([new VirtualCableListing(false, null)], absent.Listings);
    }

    [Fact]
    public void The_name_reported_is_the_one_windows_gives_the_recording_endpoint_and_follows_the_cable_coming_and_going()
    {
        var rig = new AudioRig(withCable: false);

        var playback = rig.Edge.AddVirtualCable(recordingName: "Call microphone (VB-Audio Virtual Cable)");
        Assert.Equal(new VirtualCableListing(true, "Call microphone (VB-Audio Virtual Cable)"), rig.Listings[^1]);

        // The recording side disabled: VB-CABLE is still listed, with no recording endpoint to name.
        rig.Edge.CableRecording!.Remove();
        Assert.Equal(new VirtualCableListing(true, null), rig.Listings[^1]);

        playback.Remove();
        Assert.Equal(new VirtualCableListing(false, null), rig.Listings[^1]);

        rig.Edge.CableRecording.Return();
        playback.Return();
        Assert.Equal(new VirtualCableListing(true, "Call microphone (VB-Audio Virtual Cable)"), rig.Listings[^1]);
    }

    [Fact]
    public void A_listing_is_reported_once_per_change()
    {
        var rig = new AudioRig();

        rig.ChooseMicrophone();
        rig.Edge.AddMicrophone("mic-2", "Desk Microphone");

        Assert.Single(rig.Listings);
    }
}
