using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// A microphone sample takes the gain set from the latest instant at or before its capture, and passes only once the
/// caller has confirmed the gain through that instant (Composition Audio; G6, G26).
/// </summary>
public sealed class MicrophoneGainTests
{
    private const int Rate = 48_000;

    private readonly AudioRig rig = new(StandInAudioEdge.Mono48k);

    [Fact]
    public void Before_any_gain_is_set_nothing_passes()
    {
        rig.ConfirmEachBlock = true;
        var microphone = rig.ChooseMicrophone();

        microphone.Feed(Signals.Constant(0.5f, TimeSpan.FromSeconds(0.3), Rate));
        rig.Edge.Advance(TimeSpan.FromSeconds(0.5));

        Assert.True(rig.Cable!.FramesHanded > 0);
        Assert.All(rig.Cable.Handed, sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void Nothing_passes_whose_instant_is_past_the_confirmed_instant()
    {
        var microphone = rig.ChooseMicrophone();
        rig.Router.SetMicrophoneGain(1, rig.Clock.Now);
        var ramp = Signals.Ramp(9_600);
        var first = microphone.Feed(ramp);
        rig.Edge.Advance(TimeSpan.FromSeconds(0.3));
        Assert.All(rig.Cable!.Handed, sample => Assert.Equal(0f, sample));

        rig.Router.ConfirmMicrophoneGainThrough(first.PlusFrames(4_799, Rate));
        rig.Edge.Advance(TimeSpan.FromSeconds(0.3));

        Assert.Equal(ramp[..4_800], Arrived());
    }

    [Fact]
    public void A_sample_takes_the_gain_set_from_the_latest_instant_at_or_before_its_capture()
    {
        var microphone = rig.ChooseMicrophone();
        var ramp = Signals.Ramp(14_400);
        var first = microphone.Feed(ramp);
        rig.Edge.Advance(TimeSpan.FromSeconds(0.4));

        // Set after the sound was captured and before it was confirmed: each sample's capture instant decides, not when it is written out.
        rig.Router.SetMicrophoneGain(1, first);
        rig.Router.SetMicrophoneGain(0.5, first.PlusFrames(4_800, Rate));
        rig.Router.SetMicrophoneGain(1, first.PlusFrames(9_600, Rate));
        rig.Router.ConfirmMicrophoneGainThrough(rig.Clock.Now);
        rig.Edge.Advance(TimeSpan.FromSeconds(0.4));

        var expected = ramp.Select((sample, frame) => frame is >= 4_800 and < 9_600 ? sample * 0.5f : sample).ToArray();
        Assert.Equal(expected, Arrived());
    }

    [Fact]
    public void Once_the_gain_is_0_nothing_captured_from_then_arrives_and_what_was_not_yet_handed_never_does()
    {
        var microphone = rig.ChooseMicrophone();
        rig.ConfirmEachBlock = true;
        rig.Router.SetMicrophoneGain(1, rig.Clock.Now);
        microphone.Feed(Signals.Constant(0.5f, TimeSpan.FromSeconds(1), Rate));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Contains(0.5f, rig.Cable!.Handed);

        // The caller falls behind: 100 ms more are captured, then confirmed but not yet handed, and 5 ms more are
        // captured but not yet delivered, when the gain becomes 0.
        rig.ConfirmEachBlock = false;
        rig.Edge.Advance(TimeSpan.FromMilliseconds(105));
        rig.Router.ConfirmMicrophoneGainThrough(rig.Clock.Now);
        var handedBefore = rig.Cable.Handed.Length;
        rig.Router.SetMicrophoneGain(0, rig.Clock.Now);
        rig.ConfirmEachBlock = true;
        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.All(rig.Cable.Handed[handedBefore..], sample => Assert.Equal(0f, sample));
    }

    [Fact]
    public void After_the_gain_returns_above_0_sound_captured_from_then_arrives()
    {
        var microphone = rig.ChooseMicrophone();
        rig.ConfirmEachBlock = true;
        rig.Router.SetMicrophoneGain(1, rig.Clock.Now);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(50));
        rig.Router.SetMicrophoneGain(0, rig.Clock.Now);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(50));
        rig.Router.SetMicrophoneGain(0.5, rig.Clock.Now);

        var ramp = Signals.Ramp(4_800);
        microphone.Feed(ramp);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(300));

        Assert.Equal(ramp.Select(sample => sample * 0.5f).ToArray(), Arrived());
    }

    [Fact]
    public void A_gain_set_from_an_instant_replaces_what_was_set_from_that_instant_or_later()
    {
        var microphone = rig.ChooseMicrophone();
        var ramp = Signals.Ramp(9_600);
        var first = microphone.Feed(ramp);
        rig.Edge.Advance(TimeSpan.FromSeconds(0.3));

        rig.Router.SetMicrophoneGain(0.5, first.PlusFrames(4_800, Rate));
        rig.Router.SetMicrophoneGain(0.25, first.PlusFrames(9_000, Rate));
        rig.Router.SetMicrophoneGain(1, first);
        rig.Router.ConfirmMicrophoneGainThrough(rig.Clock.Now);
        rig.Edge.Advance(TimeSpan.FromSeconds(0.3));

        Assert.Equal(ramp, Arrived());
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    public void A_gain_outside_0_to_1_is_refused(double gain)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Router.SetMicrophoneGain(gain, rig.Clock.Now));
    }

    /// <summary>Every handed sample from the first nonzero one to the last nonzero one.</summary>
    private float[] Arrived()
    {
        var handed = rig.Cable!.Handed;
        var start = Signals.FirstAbove(handed, 0);
        Assert.True(start >= 0, "Nothing arrived.");
        return handed[start..(Signals.LastAbove(handed, 0) + 1)];
    }
}
