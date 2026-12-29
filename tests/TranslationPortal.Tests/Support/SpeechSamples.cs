using TranslationPortal.Audio;

namespace TranslationPortal.Tests.Support;

internal static class SpeechSamples
{
    private static readonly (int First, int Second, int Third)[] Formants =
        [(800, 1250, 2700), (310, 2180, 3010), (500, 950, 2560), (570, 840, 2400), (420, 2020, 2730)];

    /// <summary>A nonpersonal waveform made by synthesizing a sequence of vowels at 16 kHz.</summary>
    public static float[] Vowels(int count)
    {
        const int samplesPerVowel = 2416;
        var samples = new float[count];
        var phase = 0d;
        for (var index = 0; index < count; index++)
        {
            var vowel = index / samplesPerVowel;
            var position = index % samplesPerVowel;
            var fraction = (double)position / samplesPerVowel;
            var blend = Math.Min(1, 9 * fraction);
            var previous = Formants[(vowel + Formants.Length - 1) % Formants.Length];
            var current = Formants[vowel % Formants.Length];
            var first = previous.First + blend * (current.First - previous.First);
            var second = previous.Second + blend * (current.Second - previous.Second);
            var third = previous.Third + blend * (current.Third - previous.Third);
            var pitch = 105 + 19 * Math.Sin(0.8 * vowel + 2 * fraction)
                + 4 * Math.Sin(32d * position / CapturedBlock.SampleRate);
            phase += 2 * Math.PI * pitch / CapturedBlock.SampleRate;
            var sound = 0d;
            for (var harmonic = 1; harmonic < (int)(4700 / pitch); harmonic++)
            {
                var frequency = pitch * harmonic;
                var spectrum = Resonance(frequency, first, 80) + 0.65 * Resonance(frequency, second, 100)
                    + 0.45 * Resonance(frequency, third, 160);
                sound += Math.Sin(harmonic * phase) * spectrum / Math.Pow(harmonic, 0.8);
            }

            var envelope = Math.Sin(Math.PI * fraction);
            var amplitude = 0.24 * (0.29 + 0.71 * envelope * envelope);
            samples[index] = (float)(amplitude * Math.Clamp(sound, -1, 1));
        }

        return samples;
    }

    /// <summary>
    /// A cough made at 16 kHz: a burst of throat noise that falls into a voiced tail, through three resonances, 0.42 s long.
    /// </summary>
    public static float[] Cough(int seed)
    {
        var random = new Random(seed);
        var source = new double[6_720];
        for (var i = 0; i < source.Length; i++)
        {
            var at = (double)i / CapturedBlock.SampleRate;
            var envelope = at < 0.012 ? at / 0.012
                : Math.Exp(-(at - 0.012) / 0.07) + (at > 0.1 ? 0.5 * Math.Exp(-(at - 0.1) / 0.12) : 0);
            var voice = at > 0.05 ? 1.5 * (1 - 2 * (at * (190 - 120 * at) % 1)) : 0;
            source[i] = envelope * (random.NextDouble() + random.NextDouble() + random.NextDouble() - 1.5 + voice);
        }

        var samples = new float[source.Length];
        foreach (var (centre, width, gain) in new[] { (720, 160, 1.0), (1250, 200, 0.7), (2700, 320, 0.4) })
        {
            var radius = Math.Exp(-Math.PI * width / CapturedBlock.SampleRate);
            var turn = 2 * radius * Math.Cos(2 * Math.PI * centre / CapturedBlock.SampleRate);
            var (last, before) = (0d, 0d);
            for (var i = 0; i < source.Length; i++)
            {
                (last, before) = ((1 - radius) * source[i] + turn * last - radius * radius * before, last);
                samples[i] += (float)(gain * last);
            }
        }

        return samples;
    }

    private static double Resonance(double frequency, double formant, int width)
    {
        var distance = (frequency - formant) / width;
        return 1 / (1 + distance * distance);
    }
}
