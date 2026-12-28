using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

internal readonly record struct VolumeMatchLevel(double Active, double Peak)
{
    // The positive rail of a 16-bit input decodes just below one.
    private const double Clipped = 32767d / 32768;

    // 200 ms of voiced speech.
    private const int MinimumWindows = 10;

    // Half a second at one pitch is a hum or a drone. A spoken pitch keeps moving.
    private const int SteadyWindows = 25;

    // Compare typical 20 ms windows of voiced speech at each signal's native rate. The peak is only a safety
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

        var windows = new double[(samples.Length - first) / width];
        for (var i = 0; i < windows.Length; i++)
        {
            double energy = 0;
            foreach (double sample in samples.AsSpan(first + i * width, width))
            {
                energy += sample * sample;
            }

            windows[i] = Math.Sqrt(energy / width);
        }

        // Loudness alone cannot tell speech from the room between words, so only windows with a voice's pitch count.
        var periods = PitchPeriods(samples, first, windows, width, sampleRate);
        // Short stretches of a hum also fill the gaps between words, so speech must be twice as loud as its long ones.
        double hum = 0;
        foreach (var run in Runs(periods, (start, _, next) => Math.Abs(next - start) <= 1).Where(run => run.Count >= SteadyWindows))
        {
            hum = Math.Max(hum, windows.AsSpan(run.Start, run.Count).ToArray().Average());
            Array.Clear(periods, run.Start, run.Count);
        }

        var levels = windows.Where((level, i) => periods[i] > 0 && level >= 2 * hum).Order().ToList();
        if (levels.Count < MinimumWindows)
        {
            return null;
        }

        // Use the third loudest window so neither long quiet margins nor one isolated click set the floor.
        var floor = levels[^3] / 10;
        var startIndex = levels.FindIndex(level => level >= floor);
        var count = levels.Count - startIndex;
        // Speech has a changing envelope.
        if (count < MinimumWindows || levels[startIndex + count / 10] >= levels[startIndex + count * 9 / 10] * 0.8)
        {
            return null;
        }

        // Voices keep a median within about 9 dB of their loud windows. A lower one belongs to a motor or another
        // pitched sound behind the speech.
        var active = levels[startIndex + count / 2];
        return active >= levels[^3] / 3.5 ? new(active, peak) : null;
    }

    // The period at which each window's waveform repeats, at 70 to 400 Hz, in steps of an eighth of a millisecond.
    // Zero means no voice.
    private static int[] PitchPeriods(float[] samples, int first, double[] windows, int width, int rate)
    {
        var step = Math.Max(1, rate / 8000);
        // Two and a half windows around each one hold several periods of a low voice.
        var reach = width * 5 / 4 / step;
        var band = VoiceBand(samples, first, step, reach, rate);
        var periods = new int[windows.Length];
        var correlations = new double[rate / 70 / step + 1];
        for (var i = 0; i < periods.Length; i++)
        {
            if (windows[i] >= 0.001)
            {
                var middle = (i * width + width / 2) / step;
                periods[i] = Period(band.AsSpan(Math.Max(0, middle - reach)..Math.Min(band.Length, middle + reach)), correlations, rate / 400 / step);
            }
        }

        // Filtered noise can repeat by chance, but not at a similar period for four windows.
        foreach (var run in Runs(periods, (_, before, next) => Math.Abs(next - before) <= Math.Max(1, before / 10)).Where(run => run.Count < 4))
        {
            Array.Clear(periods, run.Start, run.Count);
        }

        return periods;
    }

    // Neighbouring pitched windows whose periods continue one another, told from the run's first, the last and the next.
    private static List<(int Start, int Count)> Runs(int[] periods, Func<int, int, int, bool> continues)
    {
        var runs = new List<(int, int)>();
        for (var start = 0; start < periods.Length;)
        {
            var end = start + 1;
            while (end < periods.Length && periods[start] > 0 && periods[end] > 0
                && continues(periods[start], periods[end - 1], periods[end]))
            {
                end++;
            }

            runs.Add((start, end - start));
            start = end;
        }

        return runs;
    }

    private static int Period(ReadOnlySpan<double> frame, double[] correlations, int shortest)
    {
        var lowest = 1d;
        var best = 0;
        for (var lag = 1; lag < correlations.Length; lag++)
        {
            double cross = 0, energy = 0;
            // Every other sample is enough within the band.
            for (var i = lag; i < frame.Length; i += 2)
            {
                double earlier = frame[i - lag], later = frame[i];
                cross += earlier * later;
                energy += earlier * earlier + later * later;
            }

            var correlation = correlations[lag] = energy > 0 ? 2 * cross / energy : 0;
            // A repeat rises again after falling away. Slow rumble only falls. A clearly better peak
            // is needed to prefer a longer period, since every multiple of the true one repeats too.
            if (lag >= shortest && correlation > 0.65 && correlation > lowest + 0.3
                && (best == 0 || correlation > correlations[best] + 0.03))
            {
                best = lag;
            }

            lowest = Math.Min(lowest, correlation);
        }

        // Still rising at the longest lag is not a repeat within a voice's range.
        return best == correlations.Length - 1 ? 0 : best;
    }

    // Keep 200 to 1200 Hz, where the harmonics of every voice stand clear of rumble and hiss. It runs on past the end
    // by the silence the last window looks into, so quiet kept after the sentence changes nothing.
    private static double[] VoiceBand(float[] samples, int first, int step, int silence, int rate)
    {
        var low = 1 - Math.Exp(-2 * Math.PI * 1200 / rate);
        var high = 1 - Math.Exp(-2 * Math.PI * 200 / rate);
        double smooth1 = 0, smooth2 = 0, slow1 = 0, slow2 = 0;
        var band = new double[(samples.Length - first) / step + silence];
        for (var i = first; i < first + band.Length * step; i++)
        {
            smooth1 += low * ((i < samples.Length ? samples[i] : 0) - smooth1);
            smooth2 += low * (smooth1 - smooth2);
            slow1 += high * (smooth2 - slow1);
            var passed = smooth2 - slow1;
            slow2 += high * (passed - slow2);
            if ((i - first) % step == 0)
            {
                band[(i - first) / step] = passed - slow2;
            }
        }

        return band;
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
