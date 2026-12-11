using NAudio.CoreAudioApi;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio.Edge;

/// <summary>
/// The real Windows edge, made on whatever PC runs the checks (on one with no sound device it lists nothing): it lists
/// what Windows lists without failing, refuses an endpoint nothing has, and releases what it holds (S7, R2, P1, S14).
/// </summary>
public sealed class WindowsAudioEdgeTests
{
    private const string NoSuchEndpoint = "{0.0.1.00000000}.{00000000-0000-0000-0000-000000000000}";

    [Fact]
    public void It_lists_the_endpoints_Windows_lists_without_failing_and_disposes_cleanly()
    {
        var edge = new WindowsAudioEdge(new SystemClock());

        var endpoints = edge.ActiveEndpoints();

        Assert.All(endpoints, endpoint => Assert.False(string.IsNullOrEmpty(endpoint.Id)));
        edge.Dispose();
        edge.Dispose();
    }

    [Theory]
    [InlineData(NoSuchEndpoint)]
    [InlineData("not an endpoint")]
    public void Opening_an_endpoint_nothing_has_is_refused_for_either_flow(string endpointId)
    {
        using var edge = new WindowsAudioEdge(new SystemClock());

        Assert.Throws<AudioEdgeException>(() => edge.OpenCapture(endpointId, new RecordingCaptureTarget()));
        Assert.Throws<AudioEdgeException>(() => edge.OpenRender(endpointId, new RecordingRenderSource()));
    }

    [Fact]
    public void Audio_started_on_Windows_reports_what_it_finds_and_shuts_down_with_nothing_reported_after()
    {
        var listener = new RecordingListener();
        var router = AudioRouter.StartOnWindows(new SystemClock(), listener);
        router.ChooseMicrophone(new DeviceChoice(NoSuchEndpoint, "Headset Microphone"));
        var heard = listener.Heard.Count;

        router.Shutdown();
        router.ChooseMicrophone(new DeviceChoice(NoSuchEndpoint, "Headset Microphone"));
        router.Shutdown();

        Assert.Contains(new PresenceReport(AudioDevice.Microphone, new DeviceChoice(NoSuchEndpoint, "Headset Microphone"), false), listener.Heard);
        Assert.Equal(heard, listener.Heard.Count);
    }

    [Fact]
    public void Audio_started_on_Windows_reports_headphones_it_cannot_find_missing_and_plays_nothing_on_them()
    {
        var listener = new RecordingListener();
        var router = AudioRouter.StartOnWindows(new SystemClock(), listener);
        var choice = new DeviceChoice(NoSuchEndpoint, "No Such Headphones");

        router.ChooseHeadphones(choice);
        var tookSound = router.PlaySound(ProductSound.HeadphonesTest, gain: 1);
        router.PlayOnHeadphones(new Clip(1, [0.5f, 0.5f], 48_000, 1));
        router.Shutdown();

        Assert.Contains(new PresenceReport(AudioDevice.Headphones, choice, false), listener.Heard);
        Assert.False(tookSound);
        Assert.Contains((1L, ClipEnd.LostWithEndpoint), listener.Heard);
    }

    [Theory]
    [InlineData(EndpointFlow.Render, "VB-Audio Virtual Cable", VirtualCableSide.Playback)]
    [InlineData(EndpointFlow.Capture, "VB-Audio Virtual Cable", VirtualCableSide.Recording)]
    [InlineData(EndpointFlow.Render, "VB-Audio Hi-Fi Cable", VirtualCableSide.None)]
    [InlineData(EndpointFlow.Capture, "VB-Audio Cable A", VirtualCableSide.None)]
    [InlineData(EndpointFlow.Capture, "Realtek(R) Audio", VirtualCableSide.None)]
    [InlineData(EndpointFlow.Render, null, VirtualCableSide.None)]
    public void VB_CABLE_is_recognised_by_its_devices_name_and_no_other_cable_is(EndpointFlow flow, string? device, VirtualCableSide side)
    {
        Assert.Equal(side, VirtualCable.SideOf(flow, device));
    }

    [Fact]
    public void This_NAudio_still_gives_the_way_to_the_clients_services_that_the_ducking_opt_outs_take()
    {
        // NAudio keeps IAudioClient::GetService internal; an NAudio without this property would refuse every render stream.
        var property = WasapiDucking.ClientProperty;

        Assert.NotNull(property);
        Assert.Equal("NAudio.CoreAudioApi.Interfaces.IAudioClient", property.PropertyType.FullName);
        Assert.Equal(typeof(AudioClient), property.DeclaringType);
    }

    private sealed class RecordingListener : IAudioListener
    {
        public List<object> Heard { get; } = [];

        public void MicrophoneCaptured(CapturedBlock block) => Heard.Add(block);

        public void MicrophoneLevelMeasured(MicrophoneReading reading) => Heard.Add(reading);

        public void PresenceChanged(PresenceReport report, long? microphoneStream) => Heard.Add(report);

        public void DeviceOptionsChanged(AudioDeviceOptions options)
        {
        }

        public void VirtualCableListed(VirtualCableListing listing) => Heard.Add(listing);

        public void ClipStarted(long clipId, Instant at) => Heard.Add((clipId, at));

        public void ClipEnded(long clipId, ClipEnd end) => Heard.Add((clipId, end));
    }
}
