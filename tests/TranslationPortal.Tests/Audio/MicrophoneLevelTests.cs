using TranslationPortal.Audio;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Audio;

public sealed class MicrophoneLevelTests
{
    [Fact]
    public void The_raw_level_is_the_absolute_peak_across_channels_bounded_to_one()
    {
        var rig = new AudioRig();
        var mic = rig.ChooseMicrophone(StandInAudioEdge.Stereo48k);
        var period = TimeSpan.FromMilliseconds(10);
        var onePeriod = new float[480 * mic.Format.Channels];

        rig.Edge.Advance(period);
        Assert.Equal(0f, LastPeak(rig));

        // One negative sample on one channel. A mean, mono mix or post-gain reading cannot yield its magnitude.
        onePeriod[47] = -0.5f;
        mic.Feed(onePeriod);
        rig.Edge.Advance(period);
        Assert.Equal(0.5f, LastPeak(rig));

        onePeriod[47] = 1f;
        mic.Feed(onePeriod);
        rig.Edge.Advance(period);
        Assert.Equal(1f, LastPeak(rig));

        onePeriod[47] = -1.2f;
        mic.Feed(onePeriod);
        rig.Edge.Advance(period);
        Assert.Equal(1f, LastPeak(rig));
        Assert.All(rig.Cable!.Handed, sample => Assert.Equal(0f, sample));
    }

    private static float LastPeak(AudioRig rig) => rig.Events.Select(heard => heard.Event).OfType<MicrophoneReading>().Last().Peak;
}
