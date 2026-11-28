using TranslationPortal.Audio;

namespace TranslationPortal.Directions;

/// <summary>
/// Brings captured call-app blocks to a standard level before speech detection (Composition Directions), so quiet call
/// audio inside E6 is detected while pure silence or a quiet noise floor is never amplified into false speech.
/// Directions' thread only (R1).
/// </summary>
internal sealed class CallAppLevelNormalizer
{
    // -60 dBFS RMS gate keeps -90 dBFS quiet-call floors and digital silence untouched while admitting quiet speech.
    private const float NoiseFloorRms = 0.001f;
    private const float TargetRms = 0.15f;
    private const float MaxPeak = 0.95f;
    private const float MinGain = 0.25f;
    private const float MaxGain = 32.0f;
    private const float BoostBlend = 0.65f;
    private const float CutBlend = 0.85f;
    private const float IdleDecay = 0.10f;

    private float gain = 1.0f;

    public void Reset() => gain = 1.0f;

    public CapturedBlock Normalize(CapturedBlock block)
    {
        var source = block.Samples;
        if (source.Length == 0)
        {
            return block;
        }

        double sumSquares = 0;
        var peak = 0f;
        for (var i = 0; i < source.Length; i++)
        {
            var sample = source[i];
            if (!float.IsFinite(sample))
            {
                // Pass non-finite samples through unchanged so the speech detector reports the invalid sample cleanly.
                return block;
            }

            var abs = MathF.Abs(sample);
            if (abs > peak)
            {
                peak = abs;
            }

            sumSquares += (double)sample * sample;
        }

        var rms = (float)Math.Sqrt(sumSquares / source.Length);
        if (rms < NoiseFloorRms)
        {
            gain += (1.0f - gain) * IdleDecay;
            if (peak == 0f)
            {
                return block;
            }

            // Never boost sub-floor noise above unity.
            var idleGain = MathF.Min(gain, 1.0f);
            return Scale(block, idleGain);
        }

        var desired = Math.Clamp(TargetRms / rms, MinGain, MaxGain);
        var peakLimit = MaxPeak / peak;
        if (desired > peakLimit)
        {
            desired = peakLimit;
        }

        var blend = desired < gain ? CutBlend : BoostBlend;
        gain += (desired - gain) * blend;
        var applied = MathF.Min(gain, peakLimit);
        return Scale(block, applied);
    }

    private static CapturedBlock Scale(CapturedBlock block, float factor)
    {
        if (MathF.Abs(factor - 1.0f) < 1e-4f)
        {
            return block;
        }

        var source = block.Samples;
        var scaled = new float[source.Length];
        for (var i = 0; i < source.Length; i++)
        {
            scaled[i] = Math.Clamp(source[i] * factor, -1.0f, 1.0f);
        }

        return block with { Samples = scaled };
    }
}
