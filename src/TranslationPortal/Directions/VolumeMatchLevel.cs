using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

internal readonly record struct VolumeMatchLevel(double Active, double Peak)
{
    // The positive rail of a 16-bit input decodes just below one.
    private const double Clipped = 32767d / 32768;

    // Compare typical 20 ms speech windows at each signal's native rate. The peak is only a safety
    // check, so one breath or click cannot set the suggested gain.
    internal static VolumeMatchLevel? Measure(float[] samples, int sampleRate)
    {
        var width = sampleRate / 50;
        if (width < 1)
        {
            return null;
        }

        double peak = 0;
        var first = -1;
        for (var i = 0; i < samples.Length; i++)
        {
            var magnitude = Math.Abs(samples[i]);
            if (!float.IsFinite(magnitude))
            {
                return null;
            }

            peak = Math.Max(peak, magnitude);
            if (first < 0 && magnitude >= 0.001)
            {
                first = i;
            }
        }

        if (first < 0)
        {
            return null;
        }

        var levels = new List<double>();
        var voiced = 0;
        for (var start = first; start <= samples.Length - width; start += width)
        {
            double energy = 0;
            var window = samples.AsSpan(start, width);
            foreach (double sample in window)
            {
                energy += sample * sample;
            }

            var rms = Math.Sqrt(energy / width);
            if (rms >= 0.001)
            {
                levels.Add(rms);
                if (voiced < 5 && HasPitch(window, sampleRate))
                {
                    voiced++;
                }
            }
        }

        // Ignore quiet below a tenth of a strong window, then require 200 ms of activity
        // with a changing envelope. Steady background noise alone is not a reference.
        if (levels.Count < 10 || voiced < 5)
        {
            return null;
        }

        levels.Sort();
        // Use the third loudest window so neither long quiet margins nor one isolated click set the floor.
        var floor = levels[^3] / 10;
        var startIndex = levels.FindIndex(level => level >= floor);
        var count = levels.Count - startIndex;
        if (count < 10 || levels[startIndex + count / 10] >= levels[startIndex + count * 9 / 10] * 0.8)
        {
            return null;
        }

        return new(levels[startIndex + count / 2], peak);
    }

    // Filtered noise can have both a changing envelope and strong adjacent-sample correlation.
    // Look for a repeating waveform over a voice period (roughly 80–400 Hz) in part of the sentence.
    private static bool HasPitch(ReadOnlySpan<float> window, int rate)
    {
        if (!window.ContainsAnyExceptInRange(0f, 1f) || !window.ContainsAnyExceptInRange(-1f, 0f))
        {
            return false;
        }

        var stride = Math.Max(1, rate / 8000);
        for (var lag = Math.Max(1, rate / 400); lag <= rate / 80; lag += stride)
        {
            double cross = 0, energy = 0;
            for (var i = lag; i < window.Length; i += stride)
            {
                double earlier = window[i - lag], later = window[i];
                cross += earlier * later;
                energy += earlier * earlier + later * later;
            }

            if (2 * cross > 0.65 * energy)
            {
                return true;
            }
        }

        return false;
    }

    internal double? Match(VolumeMatchLevel voice, double original, float inputPeak)
    {
        var gain = Active * (original == 0 ? 1 : original) / voice.Active;
        // The cable can preserve individual channels whose peaks cancel in the mono handoff.
        var peak = Math.Max(inputPeak, Peak);
        // Only the mic clips at full scale: a voice model's float samples can pass 1 and still play clean at the gain.
        // Allow 3 dB of headroom for interpolation overshoot when both signals can play together.
        var safeMix = original == 0 ? voice.Peak * gain <= 1 : peak * original + voice.Peak * gain <= Math.Sqrt(0.5);
        return peak < Clipped && gain is >= SettingsRules.MinOutgoingVoiceVolume and <= 1 && safeMix
            ? gain : null;
    }
}
