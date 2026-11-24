using TranslationPortal.Audio.Edge;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

/// <summary>In pass-through the virtual microphone carries the user's microphone unchanged (G6).</summary>
public sealed class PassThroughTests
{
    [Fact]
    public void A_signal_already_in_the_endpoints_format_arrives_sample_for_sample()
    {
        var rig = new AudioRig(StandInAudioEdge.Stereo48k) { ConfirmEachBlock = true };
        var microphone = rig.ChooseMicrophone(StandInAudioEdge.Stereo48k);
        rig.Router.SetMicrophoneGain(1, rig.Clock.Now);
        var random = new Random(7);
        var signal = Enumerable.Range(0, 48_000).Select(_ => (float)((random.NextDouble() * 1.6) - 0.8)).ToArray();

        microphone.Feed(signal);
        rig.Edge.Advance(TimeSpan.FromSeconds(0.6));

        var handed = rig.Cable!.Handed;
        var first = Array.IndexOf(handed, signal[0]);
        Assert.True(first >= 0, "The signal never arrived.");
        Assert.Equal(0, first % 2);
        Assert.Equal(signal, handed[first..(first + signal.Length)]);
        Assert.All(handed[..first], sample => Assert.Equal(0f, sample));
        Assert.All(handed[(first + signal.Length)..], sample => Assert.Equal(0f, sample));
    }

    [Theory]
    [InlineData(48_000)]
    [InlineData(44_100)]
    public void A_10_kHz_tone_arrives_at_about_its_level_on_every_channel(int microphoneRate)
    {
        var rig = new AudioRig(StandInAudioEdge.Stereo48k) { ConfirmEachBlock = true };
        var microphone = rig.ChooseMicrophone(new AudioFormat(microphoneRate, 1));
        rig.Router.SetMicrophoneGain(1, rig.Clock.Now);

        microphone.Feed(Signals.Tone(10_000, 0.5, TimeSpan.FromSeconds(0.5), microphoneRate));
        rig.Edge.Advance(TimeSpan.FromSeconds(0.7));

        var handed = rig.Cable!.Handed;
        for (var channel = 0; channel < 2; channel++)
        {
            var samples = Signals.Channel(handed, 2, channel);
            var first = Signals.FirstAbove(samples, 0.1f);
            Assert.True(first >= 0, "The tone never arrived.");
            var middle = samples.AsSpan(first + 2_400, 9_600);
            Assert.InRange(Signals.Decibels(Signals.AmplitudeAt(middle, 10_000, 48_000), 0.5), -1, 1);
            Assert.True(Signals.AmplitudeAt(middle, 6_000, 48_000) < 0.01, "The tone arrived folded down, as through a 16 kHz route.");
        }
    }
}
