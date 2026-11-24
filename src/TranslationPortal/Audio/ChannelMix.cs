namespace TranslationPortal.Audio;

/// <summary>Moving interleaved frames between channel counts: mixed down to mono, or mono copied to every channel.</summary>
internal static class ChannelMix
{
    public static float[] ToMono(ReadOnlySpan<float> frames, int channels)
    {
        var mono = new float[frames.Length / channels];
        for (var frame = 0; frame < mono.Length; frame++)
        {
            float sum = 0;
            for (var channel = 0; channel < channels; channel++)
            {
                sum += frames[(frame * channels) + channel];
            }

            mono[frame] = sum / channels;
        }

        return mono;
    }

    public static float[] Spread(IReadOnlyList<float> mono, int channels)
    {
        var frames = new float[mono.Count * channels];
        for (var frame = 0; frame < mono.Count; frame++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                frames[(frame * channels) + channel] = mono[frame];
            }
        }

        return frames;
    }
}
