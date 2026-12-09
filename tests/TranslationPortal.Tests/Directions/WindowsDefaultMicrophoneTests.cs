using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Directions;

/// <summary>
/// Open mic on Windows' default microphone (Composition Audio, presence; G9, G21): a move of the default to another
/// working microphone keeps translating and captures from the new one, and a move to one that will not open turns the
/// direction off.
/// </summary>
public sealed class WindowsDefaultMicrophoneTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private const int Onset = 512;

    [Fact]
    public void Open_mic_keeps_translating_across_a_move_of_the_default_and_hears_the_new_microphone()
    {
        using var rig = new DirectionsRig();
        var first = StartOpenMic(rig);
        var second = rig.AddMicrophone("mic-2", "Desk Microphone", DirectionsRig.Mono16k);
        first.Feed(SpeechSamples.Vowels(20_000));
        rig.Advance(Ms(400));
        Assert.True(rig.View.MicrophoneMeter.Capturing);

        var before = rig.Views.Count;
        rig.Edge.SetDefault(EndpointFlow.Capture, second);
        rig.Settle();

        // No view in between says the microphone went missing.
        Assert.All(rig.Views.Skip(before), view => Assert.True(view.Microphone.Present));
        Assert.Equal("mic-2", rig.View.Microphone.EndpointId);
        Assert.Equal(OutgoingMode.Translating, rig.View.Mode);
        Assert.NotEqual(UtteranceOutcome.Voiced, rig.Entry(1).Outcome);
        var next = SpeechSamples.Vowels(20_000);
        second.Feed(next);
        rig.Advance(Ms(1200));
        Assert.Equal(next[Onset..(Onset + Rate)], rig.Given<RecognizeGiven>().Last().Samples);
    }

    [Fact]
    public void A_move_of_the_default_to_a_microphone_that_will_not_open_turns_the_direction_off()
    {
        using var rig = new DirectionsRig();
        StartOpenMic(rig);
        var broken = rig.AddMicrophone("mic-2", "Desk Microphone", DirectionsRig.Mono16k);
        broken.RefusesToOpen = true;

        rig.Edge.SetDefault(EndpointFlow.Capture, broken);
        rig.Settle();

        Assert.Equal(OutgoingMode.Off, rig.View.Mode);
        Assert.Equal(new OutgoingSetback(OutgoingMode.Translating, false, OutgoingLacks.Microphone), rig.View.Setback);
    }

    private static StandInEndpoint StartOpenMic(DirectionsRig rig)
    {
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        rig.Edge.SetDefault(EndpointFlow.Capture, microphone);
        Assert.True(rig.Settings.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(rig.Settings.SetOpenMicPauseMilliseconds(201).IsSaved);
        Assert.True(rig.Settings.SetOpenMicMaximumMilliseconds(1000).IsSaved);
        rig.Settle();
        Assert.True(rig.Switch(OutgoingMode.Translating).Accepted);
        return microphone;
    }

    private static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);
}
