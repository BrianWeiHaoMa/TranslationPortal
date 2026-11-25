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

    private static double Resonance(double frequency, double formant, int width)
    {
        var distance = (frequency - formant) / width;
        return 1 / (1 + distance * distance);
    }
}
