using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>
/// The microphone's sound reaches the caller as short, contiguous blocks of mono 16 kHz samples stamped with capture
/// instants on the one clock, the same instants the pass-through route is gated by (Composition Audio, R7, G8).
/// </summary>
public sealed class CapturedSoundTests
{
    [Theory]
    [InlineData(48_000, 2)]
    [InlineData(44_100, 1)]
    public void Blocks_are_short_contiguous_mono_16_kHz_and_start_at_the_first_captured_instant(int rate, int channels)
    {
        var rig = new AudioRig();
        var microphone = rig.ChooseMicrophone(new AudioFormat(rate, channels));

        rig.Edge.Advance(TimeSpan.FromSeconds(1));

        Assert.NotEmpty(rig.Blocks);
        Assert.Equal(microphone.InstantOfFrame(0), rig.Blocks[0].First);
        Assert.All(rig.Blocks, block => Assert.InRange(block.Samples.Length, 1, 480));
        for (var index = 1; index < rig.Blocks.Count; index++)
        {
            Assert.Equal(rig.Blocks[index - 1].End, rig.Blocks[index].First);
        }

        var captured = rig.Blocks.Sum(block => block.Samples.Length);
        Assert.InRange(captured, 16_000 - 160, 16_000);
    }

    [Theory]
    [InlineData(48_000)]
    [InlineData(44_100)]
    public void Sound_fed_from_a_known_instant_appears_in_the_blocks_at_that_instant(int rate)
    {
        var rig = new AudioRig();
        var microphone = rig.ChooseMicrophone(new AudioFormat(rate, 1));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(123));

        var fedAt = microphone.Feed(Signals.Constant(0.5f, TimeSpan.FromMilliseconds(200), rate));
        rig.Edge.Advance(TimeSpan.FromMilliseconds(500));

        var samples = rig.Blocks.SelectMany(block => block.Samples).ToArray();
        var onset = Signals.FirstAbove(samples, 0.25f);
        var onsetAt = rig.Blocks[0].First.PlusFrames(onset, CapturedBlock.SampleRate);
        Assert.InRange(Math.Abs((onsetAt - fedAt).TotalMilliseconds), 0, 0.2);
        Assert.InRange(samples[onset + 1_600], 0.49f, 0.51f);
    }

    [Fact]
    public void Blocks_reach_the_caller_only_while_the_capture_is_open()
    {
        var rig = new AudioRig();
        rig.ChooseMicrophone(openCapture: false);
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Empty(rig.Blocks);

        var capture = rig.Router.OpenMicrophoneCapture();
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));
        var whileOpen = rig.Blocks.Count;
        capture.Dispose();
        rig.Edge.Advance(TimeSpan.FromMilliseconds(100));

        Assert.True(whileOpen > 0);
        Assert.Equal(whileOpen, rig.Blocks.Count);
    }

    [Fact]
    public void Confirming_through_a_blocks_last_instant_passes_exactly_the_pass_through_samples_captured_by_then()
    {
        var rig = new AudioRig(StandInAudioEdge.Mono48k);
        var microphone = rig.ChooseMicrophone();
        rig.Router.SetMicrophoneGain(1, rig.Clock.Now);
        var ramp = Signals.Ramp(48_000);
        var fedAt = microphone.Feed(ramp);
        rig.Edge.Advance(TimeSpan.FromSeconds(1.2));

        var cut = rig.Blocks.First(block => block.First > fedAt + TimeSpan.FromMilliseconds(500));
        rig.Router.ConfirmMicrophoneGainThrough(cut.Last);
        rig.Edge.Advance(TimeSpan.FromSeconds(1.2));

        var handed = rig.Cable!.Handed;
        var start = Signals.FirstAbove(handed, 0);
        var arrived = handed[start..(Signals.LastAbove(handed, 0) + 1)];
        var throughFrame = (int)((cut.Last - fedAt).Ticks * 48_000 / TimeSpan.TicksPerSecond);
        Assert.Equal(ramp[..(throughFrame + 1)], arrived);
    }

    [Fact]
    public void The_capture_opened_twice_at_once_is_refused()
    {
        var rig = new AudioRig();
        using var capture = rig.Router.OpenMicrophoneCapture();

        Assert.Throws<InvalidOperationException>(() => rig.Router.OpenMicrophoneCapture());
    }
}
