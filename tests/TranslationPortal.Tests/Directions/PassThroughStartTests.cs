using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// A run this PC starts in pass-through (G6, G21, G25, G30): pass-through from the first view, quietly, when the
/// microphone and the virtual microphone are there; otherwise off, quietly, holding no microphone, and staying off when
/// the missing device arrives; and listening locked until the user's own first switch, whatever the mode it starts in.
/// </summary>
public sealed class PassThroughStartTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    public enum Missing
    {
        Microphone,
        VirtualMicrophone,
        StreamThatWillNotOpen,
    }

    [Fact]
    public void With_everything_there_the_first_view_is_pass_through_carrying_the_microphone_and_no_sound_plays()
    {
        using var folder = new ScratchFolder();
        SaveChoices(folder.Path);
        StandInEndpoint? microphone = null;
        StandInEndpoint? headphones = null;
        using var rig = new DirectionsRig(folder.Path, startInPassThrough: true, beforeStart: edge =>
        {
            microphone = edge.AddMicrophone(DirectionsRig.MicrophoneId, DirectionsRig.MicrophoneName, StandInAudioEdge.Stereo48k);
            headphones = edge.AddHeadphones();
        });

        Assert.All(rig.Views, view => Assert.Equal(OutgoingMode.PassThrough, view.Mode));
        Assert.Null(rig.View.Setback);
        Assert.True(Assert.Single(microphone!.Streams).IsRunning);

        rig.Advance(0.1 * Second);
        var signal = Signals.Stereo(Signals.Ramp(48_000));
        microphone.Feed(signal);
        rig.Advance(2 * Second);

        var handed = rig.Cable!.HandedToEveryStream;
        var first = Array.IndexOf(handed, signal[0]);
        Assert.True(first >= 0, "Nothing of the microphone reached the virtual microphone.");
        Assert.Equal(signal, handed[first..(first + signal.Length)]);
        Assert.All(headphones!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
    }

    [Theory]
    [InlineData(Missing.Microphone)]
    [InlineData(Missing.VirtualMicrophone)]
    [InlineData(Missing.StreamThatWillNotOpen)]
    public void Without_what_pass_through_needs_the_run_starts_quietly_in_off_holding_no_microphone_and_stays_off(Missing missing)
    {
        using var folder = new ScratchFolder();
        SaveChoices(folder.Path);
        StandInEndpoint? microphone = null;
        StandInEndpoint? headphones = null;
        using var rig = new DirectionsRig(folder.Path, withCable: missing != Missing.VirtualMicrophone, startInPassThrough: true, beforeStart: edge =>
        {
            if (missing != Missing.Microphone)
            {
                microphone = edge.AddMicrophone(DirectionsRig.MicrophoneId, DirectionsRig.MicrophoneName, StandInAudioEdge.Stereo48k);
                microphone.RefusesToOpen = missing == Missing.StreamThatWillNotOpen;
            }

            headphones = edge.AddHeadphones();
        });

        // Before any time passes: no stream is left open by the start's own check.
        Assert.All(rig.Views, view => Assert.Equal(OutgoingMode.Off, view.Mode));
        Assert.All(rig.Views, view => Assert.Null(view.Setback));
        Assert.All(microphone?.Streams ?? [], stream => Assert.False(stream.IsRunning));

        // The missing device arrives: the run stays off, since only the user changes the mode from here (G6).
        switch (missing)
        {
            case Missing.Microphone:
                microphone = rig.AddMicrophone();
                break;
            case Missing.VirtualMicrophone:
                rig.Edge.AddVirtualCable(StandInAudioEdge.Stereo48k);
                break;
            case Missing.StreamThatWillNotOpen:
                microphone!.RefusesToOpen = false;
                break;
        }

        rig.Advance(30 * Second);
        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Null(rig.View.Setback);
        Assert.All(microphone!.Streams, stream => Assert.False(stream.IsRunning));
        Assert.All(headphones!.HandedToEveryStream, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void Without_the_choice_a_run_starts_in_off()
    {
        using var folder = new ScratchFolder();
        SaveChoices(folder.Path);
        StandInEndpoint? microphone = null;
        using var rig = new DirectionsRig(folder.Path, beforeStart: edge =>
            microphone = edge.AddMicrophone(DirectionsRig.MicrophoneId, DirectionsRig.MicrophoneName, StandInAudioEdge.Stereo48k));

        Assert.All(rig.Views, view => Assert.Equal(OutgoingMode.Off, view.Mode));
        Assert.Empty(microphone!.Streams);
    }

    public enum FirstSwitch
    {
        OutgoingToOff,
        OutgoingToTranslating,
        IncomingOn,
    }

    [Theory]
    [InlineData(FirstSwitch.OutgoingToOff)]
    [InlineData(FirstSwitch.OutgoingToTranslating)]
    [InlineData(FirstSwitch.IncomingOn)]
    public void Listening_waits_for_the_users_first_switch_after_a_pass_through_start(FirstSwitch firstSwitch)
    {
        using var folder = new ScratchFolder();
        SaveChoices(folder.Path, listening: true);
        using var rig = StartedWithListeningReady(folder.Path, out var discord);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);
        rig.Advance(Second);
        Assert.False(rig.View.Incoming.ListeningActive);
        Assert.Null(discord.LoopbackEndpoint);

        // A switch to the mode already in force changes nothing and is no switch.
        Assert.True(rig.Switch(OutgoingMode.PassThrough).Accepted);
        rig.Advance(Second);
        Assert.Null(discord.LoopbackEndpoint);

        switch (firstSwitch)
        {
            case FirstSwitch.OutgoingToOff:
                Assert.True(rig.Switch(OutgoingMode.Off).Accepted);
                rig.WaitForView(view => view.Incoming.ListeningActive);
                break;
            case FirstSwitch.OutgoingToTranslating:
                Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
                rig.WaitForView(view => view.Mode == OutgoingMode.Translating);
                break;
            case FirstSwitch.IncomingOn:
                Assert.True(rig.SwitchIncoming(true).Accepted);
                rig.WaitForView(view => view.Incoming.On);
                break;
        }

        rig.Settle();
        Assert.NotNull(discord.LoopbackEndpoint);
        if (firstSwitch != FirstSwitch.IncomingOn)
        {
            Assert.True(rig.View.Incoming.ListeningActive);
        }
    }

    [Fact]
    public async Task A_quit_after_a_pass_through_start_leaves_listening_locked()
    {
        using var folder = new ScratchFolder();
        SaveChoices(folder.Path, listening: true);
        using var rig = StartedWithListeningReady(folder.Path, out var discord);
        Assert.Equal(OutgoingMode.PassThrough, rig.View.Mode);

        await rig.Directions.ShutDown().WaitAsync(EventWait.Limit);
        rig.Advance(Second);

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.False(rig.View.Incoming.ListeningActive);
        Assert.Null(discord.LoopbackEndpoint);
    }

    // A run before this one saved the microphone, the headphones, a profile and the call app, as the user chose them.
    private static void SaveChoices(string folder, bool listening = false)
    {
        using var earlier = new DirectionsRig(folder);
        earlier.MakeEverythingPresent();
        earlier.MakeIncomingReady(silenceModeSounds: listening);
        if (listening)
        {
            Assert.True(earlier.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
            Assert.True(earlier.Settings.SetListening(true).IsSaved);
        }

        earlier.Settle();
    }

    private static DirectionsRig StartedWithListeningReady(string folder, out StandInProcess discord)
    {
        var rig = new DirectionsRig(folder, startInPassThrough: true, beforeStart: edge =>
        {
            edge.AddMicrophone(DirectionsRig.MicrophoneId, DirectionsRig.MicrophoneName, StandInAudioEdge.Stereo48k);
            edge.AddHeadphones();
        })
        { AcknowledgeEachEntry = true };
        rig.Local.SetReady(true);
        discord = rig.AddCallApp(format: DirectionsRig.Mono16k);
        rig.Settle();
        return rig;
    }
}
