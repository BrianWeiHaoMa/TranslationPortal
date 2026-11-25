using TranslationPortal.Probe;

namespace TranslationPortal.Tests.Probe;

public sealed class LoopbackModeTests
{
    [Theory]
    [InlineData(0.05f, 6.0)]
    [InlineData(0.025f, 12.0)]
    public void Calibration_prints_the_measured_drop_and_return(float quieter, double decibels)
    {
        var levels = Calibration(0.1f, quieter, 0.1f);

        var reading = LoopbackMode.CalibrationReading(levels);

        Assert.Contains($"drop of {decibels:0.0} dB", reading, StringComparison.Ordinal);
        Assert.Contains("returned to its starting level", reading, StringComparison.Ordinal);
    }

    [Fact]
    public void Calibration_reports_zero_when_the_sound_stays_steady()
    {
        var reading = LoopbackMode.CalibrationReading(Calibration(0.1f, 0.1f, 0.1f));

        Assert.Contains($"drop of {0.0:0.0} dB", reading, StringComparison.Ordinal);
        Assert.Contains("No drop greater than 1 dB", reading, StringComparison.Ordinal);
    }

    [Fact]
    public void A_dropout_after_the_slider_was_restored_does_not_calibrate_the_measurement()
    {
        var amplitudes = Enumerable.Repeat(0.1f, 40).ToArray();
        amplitudes[23] = 0.025f;

        var reading = LoopbackMode.CalibrationReading(Levels(amplitudes));

        Assert.Contains($"drop of {0.0:0.0} dB", reading, StringComparison.Ordinal);
        Assert.Contains("No drop greater than 1 dB", reading, StringComparison.Ordinal);
    }

    [Fact]
    public void The_reference_check_can_measure_a_slider_move_that_takes_three_seconds()
    {
        // Ten seconds before the first cue, three to set half, then seven at half before the restore cue.
        var levels = Levels([.. Enumerable.Repeat(0.1f, 26), .. Enumerable.Repeat(0.05f, 14), .. Enumerable.Repeat(0.1f, 40)]);

        var reading = LoopbackMode.CalibrationReading(levels);

        Assert.Contains($"drop of {6.0:0.0} dB", reading, StringComparison.Ordinal);
        Assert.Contains("returned to its starting level", reading, StringComparison.Ordinal);
    }

    [Fact]
    public void Calibration_reports_when_the_sound_did_not_return()
    {
        var reading = LoopbackMode.CalibrationReading(Calibration(0.1f, 0.05f, 0.05f));

        Assert.Contains($"drop of {6.0:0.0} dB", reading, StringComparison.Ordinal);
        Assert.Contains("did not return", reading, StringComparison.Ordinal);
    }

    [Fact]
    public void Calibration_cannot_measure_a_drop_with_a_gap_or_a_silent_start()
    {
        var gap = Calibration(0.1f, 0.05f, 0.1f);
        gap[2] = new SoundLevel();

        Assert.StartsWith("No calibration reading", LoopbackMode.CalibrationReading(gap), StringComparison.Ordinal);
        Assert.StartsWith("No calibration reading", LoopbackMode.CalibrationReading(Calibration(0f, 0f, 0.1f)), StringComparison.Ordinal);
    }

    [Fact]
    public void Calibration_cannot_measure_an_unsteady_or_silent_reduced_level()
    {
        var unsteady = Calibration(0.1f, 0.05f, 0.1f);
        unsteady[18] = unsteady[0];

        Assert.StartsWith("No calibration reading", LoopbackMode.CalibrationReading(unsteady), StringComparison.Ordinal);
        Assert.StartsWith("No calibration reading", LoopbackMode.CalibrationReading(Calibration(0.1f, 0f, 0.1f)), StringComparison.Ordinal);
    }

    // In a 20-second run the cues come at five and ten seconds.
    private static SoundLevel[] Calibration(float starting, float reduced, float restored) => Levels(
        [.. Enumerable.Repeat(starting, 10), .. Enumerable.Repeat(reduced, 10), .. Enumerable.Repeat(restored, 20)]);

    private static SoundLevel[] Levels(params float[] amplitudes) => amplitudes.Select(amplitude =>
    {
        var level = new SoundLevel();
        level.Add([amplitude, -amplitude]);
        return level;
    }).ToArray();
}
