using NAudio.Wave;

namespace TranslationPortal.Audio.Edge;

/// <summary>How Windows' mix format stores one sample.</summary>
public enum SampleEncoding
{
    Float32,
    Int16,
    Int24,

    Int32,

    /// <summary>24 valid bits left-justified in a 32-bit container, its low 8 bits zero.</summary>
    Int24In32,
}

/// <summary>A shared-mode stream's format as Windows gives it: its rate, its channels, and how a sample is stored.</summary>
public sealed record EdgeSampleFormat(int SampleRate, int Channels, SampleEncoding Encoding)
{
    private static readonly Guid PcmSubtype = new("00000001-0000-0010-8000-00aa00389b71");
    private static readonly Guid FloatSubtype = new("00000003-0000-0010-8000-00aa00389b71");

    public int BytesPerSample => Encoding switch
    {
        SampleEncoding.Int16 => 2,
        SampleEncoding.Int24 => 3,
        _ => 4,
    };

    public int BytesPerFrame => BytesPerSample * Channels;

    /// <summary>What the edge delivers or takes: interleaved float frames at this rate and channel count.</summary>
    public AudioFormat Format => new(SampleRate, Channels);

    /// <summary>Windows' mix format as the edge reads it; throws <see cref="AudioEdgeException"/> for one it cannot.</summary>
    public static EdgeSampleFormat From(WaveFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        var encoding = format.Encoding;
        if (format is WaveFormatExtensible extensible)
        {
            encoding = extensible.SubFormat == FloatSubtype ? WaveFormatEncoding.IeeeFloat
                : extensible.SubFormat == PcmSubtype ? WaveFormatEncoding.Pcm
                : WaveFormatEncoding.Unknown;
        }

        SampleEncoding? sample = (encoding, format.BitsPerSample) switch
        {
            (WaveFormatEncoding.IeeeFloat, 32) => SampleEncoding.Float32,
            (WaveFormatEncoding.Pcm, 16) => SampleEncoding.Int16,
            (WaveFormatEncoding.Pcm, 24) => SampleEncoding.Int24,
            (WaveFormatEncoding.Pcm, 32) when format is WaveFormatExtensible { ValidBitsPerSample: 24 } => SampleEncoding.Int24In32,
            (WaveFormatEncoding.Pcm, 32) => SampleEncoding.Int32,
            _ => null,
        };
        if (sample is null || format.Channels < 1 || format.SampleRate < 1 || format.BlockAlign != format.Channels * format.BitsPerSample / 8)
        {
            throw new AudioEdgeException($"Windows' mix format is one the edge does not read: {format}.");
        }

        return new EdgeSampleFormat(format.SampleRate, format.Channels, sample.Value);
    }
}

/// <summary>Converts between Windows' stored samples and the interleaved floats the edge delivers or takes, sample for sample.</summary>
public static class SampleCodec
{
    /// <summary>Reads <paramref name="bytes"/>, whole frames in <paramref name="format"/>, into <paramref name="samples"/>, one float per sample.</summary>
    public static void Decode(EdgeSampleFormat format, ReadOnlySpan<byte> bytes, Span<float> samples)
    {
        var count = bytes.Length / format.BytesPerSample;
        if (samples.Length < count)
        {
            throw new ArgumentException("Too few samples for the bytes.", nameof(samples));
        }

        for (var index = 0; index < count; index++)
        {
            var at = bytes[(index * format.BytesPerSample)..];
            samples[index] = format.Encoding switch
            {
                SampleEncoding.Float32 => BitConverter.ToSingle(at),
                SampleEncoding.Int16 => BitConverter.ToInt16(at) / 32_768f,
                SampleEncoding.Int24 => ((at[2] << 24) | (at[1] << 16) | (at[0] << 8)) / 2_147_483_648f,
                _ => (float)(BitConverter.ToInt32(at) / 2_147_483_648d),
            };
        }
    }

    /// <summary>Writes <paramref name="samples"/> into <paramref name="bytes"/> in <paramref name="format"/>, clipping integers at full scale.</summary>
    public static void Encode(EdgeSampleFormat format, ReadOnlySpan<float> samples, Span<byte> bytes)
    {
        if (bytes.Length < samples.Length * format.BytesPerSample)
        {
            throw new ArgumentException("Too few bytes for the samples.", nameof(bytes));
        }

        for (var index = 0; index < samples.Length; index++)
        {
            var at = bytes[(index * format.BytesPerSample)..];
            var sample = samples[index];
            switch (format.Encoding)
            {
                case SampleEncoding.Float32:
                    BitConverter.TryWriteBytes(at, sample);
                    break;
                case SampleEncoding.Int16:
                    BitConverter.TryWriteBytes(at, (short)Scale(sample, 32_768d));
                    break;
                case SampleEncoding.Int24:
                    var value = (int)Scale(sample, 8_388_608d);
                    at[0] = (byte)value;
                    at[1] = (byte)(value >> 8);
                    at[2] = (byte)(value >> 16);
                    break;
                case SampleEncoding.Int24In32:
                    BitConverter.TryWriteBytes(at, (int)Scale(sample, 8_388_608d) << 8);
                    break;
                default:
                    BitConverter.TryWriteBytes(at, (int)Scale(sample, 2_147_483_648d));
                    break;
            }
        }
    }

    // The same scale as Decode, so a sample read and written back is unchanged; full scale is one step short of +1.
    private static double Scale(float sample, double fullScale) =>
        Math.Clamp(Math.Round((float.IsNaN(sample) ? 0 : sample) * (double)fullScale), -fullScale, fullScale - 1);
}
