using NAudio.Wave;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;

namespace TranslationPortal.Tests.Audio.Edge;

/// <summary>
/// Windows' mix format may be float or 16-, 24-, or 32-bit integer, with any number of channels, at any rate: the edge
/// reads each, states what it delivers or takes, and converts sample for sample (Foundations: Audio).
/// </summary>
public sealed class SampleCodecTests
{
    private static readonly Guid Pcm = new("00000001-0000-0010-8000-00aa00389b71");

    public static TheoryData<WaveFormat, int, int, SampleEncoding> MixFormats => new()
    {
        { WaveFormat.CreateIeeeFloatWaveFormat(48_000, 2), 48_000, 2, SampleEncoding.Float32 },
        { new WaveFormatExtensible(48_000, 32, 2), 48_000, 2, SampleEncoding.Float32 },
        { new WaveFormat(44_100, 16, 1), 44_100, 1, SampleEncoding.Int16 },
        { new WaveFormatExtensible(44_100, 16, 2, Pcm, 16, 3), 44_100, 2, SampleEncoding.Int16 },
        { new WaveFormatExtensible(48_000, 24, 6, Pcm, 24, 0x3F), 48_000, 6, SampleEncoding.Int24 },
        { new WaveFormatExtensible(96_000, 32, 2, Pcm, 24, 3), 96_000, 2, SampleEncoding.Int24In32 },
        { new WaveFormatExtensible(48_000, 32, 2, Pcm, 32, 3), 48_000, 2, SampleEncoding.Int32 },
    };

    [Theory]
    [MemberData(nameof(MixFormats))]
    public void Each_mix_format_is_read_with_its_rate_channels_and_storage(WaveFormat mix, int rate, int channels, SampleEncoding encoding)
    {
        var format = EdgeSampleFormat.From(mix);

        Assert.Equal(new EdgeSampleFormat(rate, channels, encoding), format);
        Assert.Equal(new AudioFormat(rate, channels), format.Format);
        Assert.Equal(mix.BlockAlign, format.BytesPerFrame);
    }

    [Fact]
    public void A_mix_format_the_edge_cannot_read_is_refused()
    {
        Assert.Throws<AudioEdgeException>(() => EdgeSampleFormat.From(new WaveFormat(48_000, 8, 2)));
    }

    [Theory]
    [InlineData(SampleEncoding.Int16, new byte[] { 0x00, 0x40, 0x00, 0x80, 0xFF, 0x7F, 0x00, 0x00 }, new[] { 0.5f, -1f, 32_767f / 32_768f, 0f })]
    [InlineData(SampleEncoding.Int24, new byte[] { 0x00, 0x00, 0x40, 0x00, 0x00, 0x80, 0x00, 0x00, 0xC0 }, new[] { 0.5f, -1f, -0.5f })]
    [InlineData(SampleEncoding.Int32, new byte[] { 0x00, 0x00, 0x00, 0x40, 0x00, 0x00, 0x00, 0x80 }, new[] { 0.5f, -1f })]
    public void Integer_samples_read_as_their_fraction_of_full_scale(SampleEncoding encoding, byte[] bytes, float[] expected)
    {
        var format = new EdgeSampleFormat(48_000, 1, encoding);
        var samples = new float[expected.Length];

        SampleCodec.Decode(format, bytes, samples);

        Assert.Equal(expected, samples);
    }

    [Theory]
    [InlineData(SampleEncoding.Float32, 1, 0.0)]
    [InlineData(SampleEncoding.Int16, 2, 0.5 / 32_768)]
    [InlineData(SampleEncoding.Int24, 6, 0.5 / 8_388_608)]
    [InlineData(SampleEncoding.Int32, 2, 1.0 / 16_777_216)]
    [InlineData(SampleEncoding.Int24In32, 2, 0.5 / 8_388_608)]
    public void Interleaved_samples_survive_the_round_trip_in_order_within_its_precision(SampleEncoding encoding, int channels, double step)
    {
        var format = new EdgeSampleFormat(44_100, channels, encoding);
        var samples = Enumerable.Range(0, 120 * channels).Select(index => (float)Math.Sin(index * 0.37) * 0.9f).ToArray();
        var bytes = new byte[samples.Length * format.BytesPerSample];
        var back = new float[samples.Length];

        SampleCodec.Encode(format, samples, bytes);
        SampleCodec.Decode(format, bytes, back);

        for (var index = 0; index < samples.Length; index++)
        {
            Assert.InRange(back[index] - samples[index], -step, step);
        }
    }

    [Fact]
    public void Twenty_four_bits_in_a_32_bit_container_leave_its_padding_byte_zero()
    {
        var format = new EdgeSampleFormat(96_000, 2, SampleEncoding.Int24In32);
        var bytes = new byte[8];

        SampleCodec.Encode(format, [1f, 0.1f], bytes);

        Assert.Equal(0, bytes[0]);
        Assert.Equal(0, bytes[4]);
        Assert.Equal(0x7FFFFF00, BitConverter.ToInt32(bytes));
    }

    [Fact]
    public void Integer_samples_past_full_scale_clip_instead_of_wrapping()
    {
        var format = new EdgeSampleFormat(48_000, 1, SampleEncoding.Int24);
        var bytes = new byte[6];
        var back = new float[2];

        SampleCodec.Encode(format, [1.7f, -3f], bytes);
        SampleCodec.Decode(format, bytes, back);

        Assert.True(back[0] > 0.999f);
        Assert.True(back[1] < -0.999f);
    }
}
