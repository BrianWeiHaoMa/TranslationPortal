using System.Runtime.InteropServices;

namespace TranslationPortal.Audio;

/// <summary>
/// Converts a stream of interleaved float frames from one sample rate to another with a Kaiser-windowed sinc kernel,
/// band-limited to the lower of the two rates so nothing folds down. Output frame m is the input's value at input time
/// m / outRate exactly, so instants carry across unchanged; it is produced once the kernel's right half has arrived.
/// Equal rates copy the frames untouched.
/// </summary>
public sealed class Resampler
{
    private const int ZeroCrossings = 16;
    private const int TableResolution = 256;
    private const double Cutoff = 0.96;
    private const double KaiserBeta = 8.6;

    private static readonly float[] Kernel = BuildKernel();

    private readonly int inRate;
    private readonly int outRate;
    private readonly int channels;
    private readonly double scale;
    private readonly int halfWidth;
    private readonly List<float> history = [];
    private long historyStart;
    private long received;
    private long produced;

    public Resampler(int inRate, int outRate, int channels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(inRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(outRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(channels);
        this.inRate = inRate;
        this.outRate = outRate;
        this.channels = channels;
        scale = Math.Min(1.0, (double)outRate / inRate);
        halfWidth = (int)Math.Ceiling(ZeroCrossings / scale);
    }

    /// <summary>Converts a whole clip of mono samples, its tail included: the result lasts as long as the input.</summary>
    public static float[] ConvertWhole(float[] samples, int inRate, int outRate)
    {
        var resampler = new Resampler(inRate, outRate, 1);
        var output = new List<float>((int)((long)samples.Length * outRate / inRate) + 1);
        resampler.Process(samples, output);
        resampler.Process(new float[resampler.halfWidth + 1], output);
        var length = (int)FramesAtRate(samples.Length, inRate, outRate);
        return output.Take(length).ToArray();
    }

    /// <summary>How many output frame instants fall within the span of these input frames.</summary>
    public static long FramesAtRate(int frames, int inRate, int outRate) =>
        (((long)frames * outRate) + inRate - 1) / inRate;

    /// <summary>Samples one frame of a complete mono clip using the same conversion as <see cref="ConvertWhole"/>.</summary>
    public float ReadMonoFrame(ReadOnlySpan<float> samples, long frame)
    {
        if (inRate == outRate)
        {
            return samples[(int)frame];
        }

        var numerator = frame * inRate;
        return Interpolate(samples, 0, numerator / outRate, (double)(numerator % outRate) / outRate, 0);
    }

    /// <summary>Takes the next input frames and appends every output frame they complete.</summary>
    public void Process(ReadOnlySpan<float> input, List<float> output)
    {
        if (inRate == outRate)
        {
            foreach (var sample in input)
            {
                output.Add(sample);
            }

            return;
        }

        foreach (var sample in input)
        {
            history.Add(sample);
        }

        received += input.Length / channels;
        while (true)
        {
            var numerator = produced * inRate;
            var center = numerator / outRate;
            if (center + halfWidth >= received)
            {
                break;
            }

            var fraction = (double)(numerator % outRate) / outRate;
            for (var channel = 0; channel < channels; channel++)
            {
                output.Add(Interpolate(CollectionsMarshal.AsSpan(history), historyStart, center, fraction, channel));
            }

            produced++;
        }

        // Keep only what the next output frame's left half still needs.
        var keepFrom = (produced * inRate / outRate) - halfWidth + 1;
        if (keepFrom > historyStart)
        {
            var drop = (int)Math.Min(keepFrom - historyStart, history.Count / channels);
            history.RemoveRange(0, drop * channels);
            historyStart += drop;
        }
    }

    private float Interpolate(ReadOnlySpan<float> samples, long start, long center, double fraction, int channel)
    {
        double sum = 0;
        var first = Math.Max(start, center - halfWidth + 1);
        var last = Math.Min(start + samples.Length / channels - 1, center + halfWidth);
        for (var frame = first; frame <= last; frame++)
        {
            var distance = Math.Abs((center - frame) + fraction) * scale;
            if (distance >= ZeroCrossings)
            {
                continue;
            }

            var position = distance * TableResolution;
            var index = (int)position;
            var weight = Kernel[index] + ((Kernel[index + 1] - Kernel[index]) * (position - index));
            sum += samples[(int)((frame - start) * channels) + channel] * weight;
        }

        return (float)(sum * scale);
    }

    private static float[] BuildKernel()
    {
        var table = new float[(ZeroCrossings * TableResolution) + 2];
        var normalizer = BesselI0(KaiserBeta);
        for (var index = 0; index < table.Length; index++)
        {
            var t = (double)index / TableResolution;
            if (t >= ZeroCrossings)
            {
                continue;
            }

            var sinc = t == 0 ? 1 : Math.Sin(Math.PI * Cutoff * t) / (Math.PI * Cutoff * t);
            var ratio = t / ZeroCrossings;
            var window = BesselI0(KaiserBeta * Math.Sqrt(1 - (ratio * ratio))) / normalizer;
            table[index] = (float)(Cutoff * sinc * window);
        }

        return table;
    }

    private static double BesselI0(double x)
    {
        double sum = 1, term = 1;
        for (var k = 1; k < 50; k++)
        {
            term *= x / (2 * k) * (x / (2 * k));
            sum += term;
        }

        return sum;
    }
}
