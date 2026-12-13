using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>This PC's graphics as a check sets them, in place of Windows' (R8); null is a probe that could not read them.</summary>
public sealed class StandInGraphics : IPcGraphicsProbe
{
    private const long MiB = 1 << 20;
    private readonly PcGraphics? graphics;
    private int reads;

    internal StandInGraphics(PcGraphics? graphics) => this.graphics = graphics;

    /// <summary>How many times the probe was read.</summary>
    public int Reads => Volatile.Read(ref reads);

    /// <summary>One NVIDIA card with its driver, of <paramref name="mebibytes"/> dedicated memory.</summary>
    public static StandInGraphics Nvidia(long mebibytes) =>
        new(new([new("NVIDIA GeForce RTX", PcGraphics.NvidiaVendorId, mebibytes * MiB)], CudaDriverInstalled: true));

    PcGraphics? IPcGraphicsProbe.Read()
    {
        Interlocked.Increment(ref reads);
        return graphics;
    }
}
