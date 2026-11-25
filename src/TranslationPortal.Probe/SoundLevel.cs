namespace TranslationPortal.Probe;

/// <summary>
/// How loud the samples measured since the last <see cref="Reset"/> were: their peak and their mean square, in full
/// scale (1.0 is the loudest a float sample carries). Only these numbers are kept; the samples are not.
/// </summary>
public sealed class SoundLevel
{
    /// <summary>An RMS below this, about -60 dBFS, is a silent program for the probe's comparisons.</summary>
    public const double SilentRms = 0.001;

    public float Peak { get; private set; }

    public long Samples { get; private set; }

    public double SumOfSquares { get; private set; }

    public double MeanSquare => Samples == 0 ? 0 : SumOfSquares / Samples;

    public double Rms => Math.Sqrt(MeanSquare);

    public void Add(ReadOnlySpan<float> samples)
    {
        foreach (var sample in samples)
        {
            var size = Math.Abs(sample);
            Peak = Math.Max(Peak, size);
            SumOfSquares += (double)sample * sample;
        }

        Samples += samples.Length;
    }

    /// <summary>Adds 16-bit PCM samples, little-endian, as their float values.</summary>
    public void AddPcm16(ReadOnlySpan<byte> bytes)
    {
        for (var i = 0; i + 1 < bytes.Length; i += 2)
        {
            var sample = (short)(bytes[i] | (bytes[i + 1] << 8)) / 32768f;
            Peak = Math.Max(Peak, Math.Abs(sample));
            SumOfSquares += (double)sample * sample;
        }

        Samples += bytes.Length / 2;
    }

    /// <summary>Adds <paramref name="count"/> samples of silence, as a packet Windows marks silent carries.</summary>
    public void AddSilence(long count) => Samples += count;

    /// <summary>Adds what <paramref name="other"/> measured, as if its samples had been added here.</summary>
    public void Combine(SoundLevel other)
    {
        Peak = Math.Max(Peak, other.Peak);
        Samples += other.Samples;
        SumOfSquares += other.SumOfSquares;
    }

    /// <summary>The numbers so far, and a fresh start.</summary>
    public SoundLevel Reset()
    {
        var taken = new SoundLevel { Peak = Peak, Samples = Samples, SumOfSquares = SumOfSquares };
        Peak = 0;
        Samples = 0;
        SumOfSquares = 0;
        return taken;
    }

    /// <summary>An amplitude in decibels below full scale, as text: "-23.5 dBFS", or "silent".</summary>
    public static string Decibels(double amplitude) =>
        amplitude <= 0 ? "silent" : $"{20 * Math.Log10(amplitude),6:0.0} dBFS";

    /// <summary>The change in decibels between a mean square and a positive reference mean square.</summary>
    public static double DecibelChange(double meanSquare, double reference) =>
        meanSquare <= 0 ? double.NegativeInfinity : 10 * Math.Log10(meanSquare / reference);

    /// <summary>A bar 30 characters wide for -60 to 0 dBFS, so a level can be watched as it moves.</summary>
    public static string Bar(double amplitude)
    {
        var decibels = amplitude <= 0 ? -60 : Math.Clamp(20 * Math.Log10(amplitude), -60, 0);
        var filled = (int)Math.Round((decibels + 60) / 2);
        return new string('#', filled).PadRight(30, '.');
    }
}
