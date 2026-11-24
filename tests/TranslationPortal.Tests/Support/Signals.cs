namespace TranslationPortal.Tests.Support;

/// <summary>Test signals and the measurements the Audio checks take of what reached an edge.</summary>
public static class Signals
{
    /// <summary>A sine of <paramref name="hertz"/> at <paramref name="amplitude"/>, interleaved over <paramref name="channels"/> equal channels.</summary>
    public static float[] Tone(double hertz, double amplitude, TimeSpan length, int sampleRate, int channels = 1)
    {
        var frames = (int)(length.Ticks * sampleRate / TimeSpan.TicksPerSecond);
        var samples = new float[frames * channels];
        for (var frame = 0; frame < frames; frame++)
        {
            var value = (float)(amplitude * Math.Sin(2 * Math.PI * hertz * frame / sampleRate));
            for (var channel = 0; channel < channels; channel++)
            {
                samples[(frame * channels) + channel] = value;
            }
        }

        return samples;
    }

    /// <summary>A constant value, interleaved over <paramref name="channels"/>.</summary>
    public static float[] Constant(float value, TimeSpan length, int sampleRate, int channels = 1) =>
        Enumerable.Repeat(value, (int)(length.Ticks * sampleRate / TimeSpan.TicksPerSecond) * channels).ToArray();

    /// <summary>Frames whose values are all distinct and nonzero (frame n is (n + 1) / 2^20), so each can be found where it arrives.</summary>
    public static float[] Ramp(int frames) =>
        Enumerable.Range(0, frames).Select(frame => (frame + 1) / 1_048_576f).ToArray();

    /// <summary>Mono samples interleaved over two equal channels.</summary>
    public static float[] Stereo(float[] mono) => mono.SelectMany(sample => new[] { sample, sample }).ToArray();

    /// <summary>One channel of interleaved samples.</summary>
    public static float[] Channel(float[] interleaved, int channels, int channel) =>
        Enumerable.Range(0, interleaved.Length / channels).Select(frame => interleaved[(frame * channels) + channel]).ToArray();

    /// <summary>The nonzero samples of a test signal, in order, without their frame positions.</summary>
    public static float[] NonSilent(IEnumerable<float> samples) => samples.Where(sample => sample != 0f).ToArray();

    /// <summary>The amplitude of the <paramref name="hertz"/> component of <paramref name="samples"/> (Goertzel).</summary>
    public static double AmplitudeAt(ReadOnlySpan<float> samples, double hertz, int sampleRate)
    {
        var coefficient = 2 * Math.Cos(2 * Math.PI * hertz / sampleRate);
        double previous = 0, beforePrevious = 0;
        foreach (var sample in samples)
        {
            var current = sample + (coefficient * previous) - beforePrevious;
            beforePrevious = previous;
            previous = current;
        }

        var power = (previous * previous) + (beforePrevious * beforePrevious) - (coefficient * previous * beforePrevious);
        return 2 * Math.Sqrt(Math.Max(power, 0)) / samples.Length;
    }

    /// <summary>The index of the first sample whose magnitude exceeds <paramref name="threshold"/>, or -1.</summary>
    public static int FirstAbove(ReadOnlySpan<float> samples, float threshold)
    {
        for (var index = 0; index < samples.Length; index++)
        {
            if (Math.Abs(samples[index]) > threshold)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>The index of the last sample whose magnitude exceeds <paramref name="threshold"/>, or -1.</summary>
    public static int LastAbove(ReadOnlySpan<float> samples, float threshold)
    {
        for (var index = samples.Length - 1; index >= 0; index--)
        {
            if (Math.Abs(samples[index]) > threshold)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>The ratio of two amplitudes in decibels.</summary>
    public static double Decibels(double amplitude, double reference) => 20 * Math.Log10(amplitude / reference);
}
