using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// The microphone's stream follows the caller's capture (Captured sound, Presence): none runs while no capture is open,
/// yet a listed microphone is present until an attempt to open or start it fails; that failure holds while the endpoint
/// stays the one meant, and opening capture again retries it.
/// </summary>
public sealed class IdleMicrophoneStreamTests
{
    private static readonly DeviceChoice Choice = new("mic-1", "Headset Microphone");

    [Fact]
    public void A_chosen_microphone_without_capture_is_present_and_opens_no_stream()
    {
        var rig = new AudioRig();
        var microphone = rig.ChooseMicrophone(openCapture: false);

        Assert.Empty(microphone.Streams);
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, Choice, true, "mic-1"), rig.Presence.Last());
        Assert.Equal((true, (long?)null), Now(rig));
    }

    [Fact]
    public void Letting_go_of_capture_closes_the_stream_at_once_and_keeps_the_microphone_present()
    {
        var rig = new AudioRig();
        var microphone = rig.ChooseMicrophone();
        Assert.True(microphone.Stream!.IsRunning);

        rig.Capture!.Dispose();

        Assert.True(microphone.Stream.IsDisposed);
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, Choice, true, "mic-1"), rig.Presence.Last());
        microphone.Remove();
        microphone.Return();
        Assert.Single(microphone.Streams);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failed_open_or_start_holds_while_closed_and_the_next_capture_retries_the_same_endpoint(bool failStart)
    {
        var rig = new AudioRig();
        var microphone = rig.ChooseMicrophone(openCapture: false);
        Refuse(microphone, failStart, true);

        var capture = rig.Router.OpenMicrophoneCapture();
        Assert.Equal((false, (long?)null), Now(rig));
        capture.Dispose();
        Assert.Equal(new PresenceReport(AudioDevice.Microphone, Choice, false), rig.Presence.Last());
        Assert.Equal((false, (long?)null), Now(rig));

        Refuse(microphone, failStart, false);
        using var again = rig.Router.OpenMicrophoneCapture();
        Assert.True(microphone.Stream!.IsRunning);
        Assert.True(Now(rig).Present);
    }

    [Fact]
    public void A_retry_with_capture_open_reopens_a_stream_that_failed_on_a_listed_endpoint()
    {
        var rig = new AudioRig();
        var microphone = rig.ChooseMicrophone();
        microphone.FailStream();
        Assert.False(Now(rig).Present);

        var answer = rig.Router.RetryMicrophone();

        Assert.True(answer.Report.IsPresent);
        Assert.Equal(2, microphone.Streams.Count);
        Assert.Equal(answer.Stream, Now(rig).Stream);
        Assert.True(microphone.Stream!.IsRunning);
    }

    [Fact]
    public void A_failure_ends_when_the_endpoint_meant_changes()
    {
        var rig = new AudioRig();
        var first = rig.Edge.AddMicrophone("mic-1", "Headset Microphone");
        var second = rig.Edge.AddMicrophone("mic-2", "Desk Microphone");
        rig.Edge.SetDefault(EndpointFlow.Capture, first);
        rig.Router.ChooseMicrophone(DeviceChoice.WindowsDefault);
        first.RefusesToOpen = true;
        rig.Router.OpenMicrophoneCapture().Dispose();
        Assert.False(Now(rig).Present);

        rig.Edge.SetDefault(EndpointFlow.Capture, second);

        Assert.True(Now(rig).Present);
        Assert.Empty(second.Streams);
    }

    [Fact]
    public void An_answer_is_numbered_after_every_report_made_before_it()
    {
        var rig = new AudioRig();
        var microphone = rig.ChooseMicrophone(openCapture: false);
        var before = rig.Router.MicrophoneNow().Order;
        using var capture = rig.Router.OpenMicrophoneCapture();
        microphone.FailStream();

        var answer = rig.Router.RetryMicrophone();

        Assert.True(answer.Order >= before + 3);
        Assert.Equal(answer.Order, rig.Router.MicrophoneNow().Order);
    }

    private static (bool Present, long? Stream) Now(AudioRig rig)
    {
        var answer = rig.Router.MicrophoneNow();
        return (answer.Report.IsPresent, answer.Stream);
    }

    private static void Refuse(StandInEndpoint microphone, bool failStart, bool refuse)
    {
        if (failStart)
        {
            microphone.RefusesToStart = refuse;
        }
        else
        {
            microphone.RefusesToOpen = refuse;
        }
    }
}
