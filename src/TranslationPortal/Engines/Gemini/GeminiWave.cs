using System.Buffers.Binary;

namespace TranslationPortal.Engines;

internal static class GeminiWave
{
    internal const string MediaType = "audio/wav";
    internal const int CaptureRate = 16_000;
    internal const int VoiceRate = 24_000;
    internal const int HeaderSize = 44;
    internal const int SampleBytes = sizeof(short);

    private const ushort Pcm = 1;
    private const ushort Mono = 1;
    private const ushort BitsPerSample = 16;
    private const float SampleScale = 32768f;

    internal static byte[]? Encode(float[] samples, CancellationToken abandon)
    {
        var length = samples.Length * SampleBytes;
        var wav = new byte[HeaderSize + length];
        var nonzero = false;
        for (var offset = 0; offset < samples.Length; offset++)
        {
            if (offset % CaptureRate == 0)
            {
                abandon.ThrowIfCancellationRequested();
            }

            var value = samples[offset];
            if (!float.IsFinite(value))
            {
                throw new ArgumentException("Invalid captured sample.", nameof(samples));
            }

            var sample = (short)Math.Clamp(
                MathF.Round(Math.Clamp(value, -1f, 1f) * SampleScale), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(HeaderSize + offset * SampleBytes), sample);
            nonzero |= sample != 0;
        }

        if (!nonzero)
        {
            return null;
        }

        "RIFF"u8.CopyTo(wav);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4), wav.Length - 8);
        "WAVEfmt "u8.CopyTo(wav.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(20), Pcm);
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(22), Mono);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24), CaptureRate);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28), CaptureRate * SampleBytes);
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(32), SampleBytes);
        BinaryPrimitives.WriteUInt16LittleEndian(wav.AsSpan(34), BitsPerSample);
        "data"u8.CopyTo(wav.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40), length);
        return wav;
    }

    internal static SynthesizedClip? Decode(ReadOnlySpan<byte> wav, CancellationToken abandon)
    {
        var data = ReadVoiceData(wav);
        if (data.IsEmpty)
        {
            return null;
        }

        var samples = new float[data.Length / SampleBytes];
        var nonzero = false;
        for (var offset = 0; offset < samples.Length; offset++)
        {
            if (offset % VoiceRate == 0)
            {
                abandon.ThrowIfCancellationRequested();
            }

            var sample = BinaryPrimitives.ReadInt16LittleEndian(data[(offset * SampleBytes)..]);
            samples[offset] = sample / SampleScale;
            nonzero |= sample != 0;
        }

        return nonzero ? new SynthesizedClip(samples, VoiceRate) : null;
    }

    internal static bool IsVoiceWave(ReadOnlySpan<byte> wav) => !ReadVoiceData(wav).IsEmpty;

    private static ReadOnlySpan<byte> ReadVoiceData(ReadOnlySpan<byte> wav)
    {
        if (wav.Length < HeaderSize || !wav[..4].SequenceEqual("RIFF"u8) || !wav[8..12].SequenceEqual("WAVE"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(wav[4..]) != wav.Length - 8)
        {
            return default;
        }

        var formatSeen = false;
        var dataSeen = false;
        ReadOnlySpan<byte> voice = default;
        var chunks = wav[12..];
        while (!chunks.IsEmpty)
        {
            if (chunks.Length < 8)
            {
                return default;
            }

            var size = BinaryPrimitives.ReadUInt32LittleEndian(chunks[4..]);
            var next = 8L + size + (size & 1);
            if (next > chunks.Length)
            {
                return default;
            }

            var kind = chunks[..4];
            var content = chunks.Slice(8, (int)size);
            if (kind.SequenceEqual("fmt "u8))
            {
                if (formatSeen || !IsVoiceFormat(content))
                {
                    return default;
                }

                formatSeen = true;
            }
            else if (kind.SequenceEqual("data"u8))
            {
                if (!formatSeen || dataSeen || size % SampleBytes != 0)
                {
                    return default;
                }

                dataSeen = true;
                voice = content;
            }

            chunks = chunks[(int)next..];
        }

        return voice;
    }

    private static bool IsVoiceFormat(ReadOnlySpan<byte> format) =>
        format.Length >= 16 &&
        BinaryPrimitives.ReadUInt16LittleEndian(format) == Pcm &&
        BinaryPrimitives.ReadUInt16LittleEndian(format[2..]) == Mono &&
        BinaryPrimitives.ReadUInt32LittleEndian(format[4..]) == VoiceRate &&
        BinaryPrimitives.ReadUInt32LittleEndian(format[8..]) == VoiceRate * SampleBytes &&
        BinaryPrimitives.ReadUInt16LittleEndian(format[12..]) == SampleBytes &&
        BinaryPrimitives.ReadUInt16LittleEndian(format[14..]) == BitsPerSample;
}
