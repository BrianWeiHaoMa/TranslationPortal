using TranslationPortal.Clock;
using TranslationPortal.Probe;

namespace TranslationPortal.Tests.Probe;

/// <summary>The tone mode's reported starts: each frame's instant derived from the edge's own play reports.</summary>
public sealed class ToneModeTests
{
    private const int Rate = 48_000;
    private static readonly Instant Start = new(10_000_000);

    [Fact]
    public void The_first_samples_start_is_frame_zeros_instant_derived_from_the_report_not_the_reports_own()
    {
        var reported = Start + TimeSpan.FromMilliseconds(30);

        Assert.Equal(reported - TimeSpan.FromMilliseconds(10), ToneMode.StartOf(0, [(480, reported)], Rate));
        Assert.Equal(reported, ToneMode.StartOf(0, [(0, reported)], Rate));
        Assert.Null(ToneMode.StartOf(0, [], Rate));
    }

    [Fact]
    public void A_later_frames_start_comes_from_the_last_report_before_it_not_from_the_first()
    {
        // The device took 2 ms longer than the frames say between the two reports: only a frame after the second shows it.
        (long, Instant)[] reports = [(480, Start + TimeSpan.FromMilliseconds(30)), (48_480, Start + TimeSpan.FromMilliseconds(1032))];

        Assert.Equal(Start + TimeSpan.FromMilliseconds(1020), ToneMode.StartOf(48_000, reports, Rate));
        Assert.Equal(Start + TimeSpan.FromMilliseconds(2022), ToneMode.StartOf(96_000, reports, Rate));
    }
}
