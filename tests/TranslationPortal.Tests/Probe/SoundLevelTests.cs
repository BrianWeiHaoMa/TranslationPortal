using TranslationPortal.Probe;

namespace TranslationPortal.Tests.Probe;

/// <summary>The probe's level: peak and mean square, from float or 16-bit samples, combined across measurements.</summary>
public sealed class SoundLevelTests
{
    [Fact]
    public void Sixteen_bit_samples_are_measured_at_their_float_values_and_levels_combine()
    {
        var level = new SoundLevel();
        level.AddPcm16([0x00, 0x40, 0x00, 0xC0]);
        level.AddSilence(2);

        Assert.Equal(0.5f, level.Peak);
        Assert.Equal(4, level.Samples);
        Assert.Equal(0.125, level.MeanSquare, 6);

        var whole = new SoundLevel();
        whole.Combine(level);
        whole.Add([1f, -1f]);
        Assert.Equal(1f, whole.Peak);
        Assert.Equal(6, whole.Samples);
        Assert.Equal((0.5 + 2) / 6, whole.MeanSquare, 6);

        var taken = whole.Reset();
        Assert.Equal(6, taken.Samples);
        Assert.Equal(0, whole.Samples);
    }
}
