using TranslationPortal.Probe;

namespace TranslationPortal.Tests.Probe;

/// <summary>
/// The ducking verdict (T3): the program's level while the devices are open against its level around that, lowered
/// past 3 dB, and no verdict where the phases cannot be compared.
/// </summary>
public sealed class DuckingModeTests
{
    [Fact]
    public void Windows_default_lowering_of_other_programs_is_reported_lowered()
    {
        // 80% lower, Windows' default for communications activity: about 14 dB.
        var verdict = DuckingMode.Verdict(Phase(0.1f), Phase(0.02f), Phase(0.1f));

        Assert.StartsWith("LOWERED", verdict, StringComparison.Ordinal);
        Assert.Contains("14.0 dB", verdict, StringComparison.Ordinal);
    }

    [Fact]
    public void A_level_that_stays_within_a_few_decibels_is_not_lowered()
    {
        Assert.StartsWith("Not lowered", DuckingMode.Verdict(Phase(0.1f), Phase(0.09f), Phase(0.1f)), StringComparison.Ordinal);
        Assert.StartsWith("Not lowered", DuckingMode.Verdict(Phase(0.1f), Phase(0.12f), Phase(0.1f)), StringComparison.Ordinal);
    }

    [Fact]
    public void The_middle_phase_is_compared_with_both_phases_around_it()
    {
        // About 3.6 dB below the two outer phases together, but only 2.5 dB below the first alone.
        Assert.StartsWith("LOWERED", DuckingMode.Verdict(Phase(0.1f), Phase(0.075f), Phase(0.125f)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_program_silenced_entirely_while_the_devices_are_open_is_lowered()
    {
        Assert.StartsWith("LOWERED", DuckingMode.Verdict(Phase(0.1f), Phase(0f), Phase(0.1f)), StringComparison.Ordinal);
    }

    [Fact]
    public void One_second_lowered_inside_an_otherwise_steady_phase_is_lowered()
    {
        // A whole-phase level hides it: 9 steady seconds and one at a fifth of the amplitude is under 0.5 dB down.
        var during = Phase(0.1f, 0.1f, 0.1f, 0.02f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f);

        var verdict = DuckingMode.Verdict(Phase(Enumerable.Repeat(0.1f, 10).ToArray()), during, Phase(Enumerable.Repeat(0.1f, 10).ToArray()));

        Assert.StartsWith("LOWERED", verdict, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0f, 0f, 0f)]
    [InlineData(0.1f, 0f, 0f)]
    [InlineData(0f, 0f, 0.1f)]
    [InlineData(0.1f, 0.05f, 0.03f)]
    public void A_program_silent_or_unsteady_around_the_open_devices_gives_no_verdict(float before, float during, float after)
    {
        Assert.StartsWith("No verdict", DuckingMode.Verdict(Phase(before), Phase(during), Phase(after)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_phase_with_a_second_unmeasured_gives_no_verdict()
    {
        var gap = new DuckingPhase(3);
        gap.Add(Second(0.1f));
        gap.Add(new SoundLevel());
        gap.Add(Second(0.1f));
        var short_ = new DuckingPhase(3);
        short_.Add(Second(0.1f));

        Assert.StartsWith("No verdict", DuckingMode.Verdict(Phase(0.1f, 0.1f, 0.1f), gap, Phase(0.1f, 0.1f, 0.1f)), StringComparison.Ordinal);
        Assert.StartsWith("No verdict", DuckingMode.Verdict(Phase(0.1f, 0.1f, 0.1f), short_, Phase(0.1f, 0.1f, 0.1f)), StringComparison.Ordinal);
    }

    /// <summary>A phase whose seconds each hold a steady sound of these amplitudes.</summary>
    private static DuckingPhase Phase(params float[] seconds)
    {
        var phase = new DuckingPhase(seconds.Length);
        foreach (var amplitude in seconds)
        {
            phase.Add(Second(amplitude));
        }

        return phase;
    }

    private static SoundLevel Second(float amplitude)
    {
        var level = new SoundLevel();
        var samples = new float[100];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = i % 2 == 0 ? amplitude : -amplitude;
        }

        level.Add(samples);
        return level;
    }
}
