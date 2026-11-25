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

    [Fact]
    public void A_drop_inside_the_before_phase_cannot_be_attributed_to_opening_the_devices()
    {
        var before = Phase(0.01f, 0.01f, 0.01f, 0.01f, 0.01f, 0.0032f, 0.0032f, 0.0032f, 0.0032f, 0.0032f);
        var during = Phase(Enumerable.Repeat(0.0032f, 10).ToArray());
        var after = Phase(Enumerable.Repeat(0.01f, 10).ToArray());

        var verdict = DuckingMode.Verdict(before, during, after);

        Assert.StartsWith("No verdict", verdict, StringComparison.Ordinal);
        Assert.Contains("before", verdict, StringComparison.Ordinal);
        Assert.Contains("steadier sound", verdict, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.02f)]
    [InlineData(0f)]
    public void A_drop_that_lingers_after_closing_is_lowered_when_the_sound_recovers(float lowered)
    {
        // Six seconds of restoration delay would make the whole after phase more than 3 dB quieter.
        var before = Phase(Enumerable.Repeat(0.1f, 10).ToArray());
        var during = Phase(Enumerable.Repeat(lowered, 10).ToArray());
        var after = Phase(lowered, lowered, lowered, lowered, lowered, lowered, 0.1f, 0.1f, 0.1f, 0.1f);

        var verdict = DuckingMode.Verdict(before, during, after);

        Assert.StartsWith("LOWERED", verdict, StringComparison.Ordinal);
    }

    [Fact]
    public void A_dip_after_closing_is_not_delayed_recovery_if_sound_returned_before_closing()
    {
        var before = Phase(Enumerable.Repeat(0.1f, 10).ToArray());
        var during = Phase(0.02f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f);
        var after = Phase(0.02f, 0.02f, 0.02f, 0.02f, 0.02f, 0.02f, 0.02f, 0.02f, 0.02f, 0.1f);

        var verdict = DuckingMode.Verdict(before, during, after);

        Assert.StartsWith("No verdict", verdict, StringComparison.Ordinal);
        Assert.Contains("after phase", verdict, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0.06f)]
    [InlineData(0.07f)]
    public void A_partly_recovered_second_can_precede_a_steady_return(float restoring)
    {
        var before = Phase(0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.08f);
        var during = Phase(Enumerable.Repeat(0.02f, 10).ToArray());
        var after = Phase(0.02f, 0.02f, 0.02f, restoring, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f);

        Assert.StartsWith("LOWERED", DuckingMode.Verdict(before, during, after), StringComparison.Ordinal);
    }

    [Fact]
    public void A_drop_at_closing_can_be_hidden_by_the_final_whole_second()
    {
        var before = Phase(Enumerable.Repeat(0.1f, 10).ToArray());
        var during = new DuckingPhase(10);
        for (var second = 1; second < 10; second++)
        {
            during.Add(Second(0.02f));
        }

        // Both halves make a second at about 0.07849 RMS, but the final half is still lowered.
        during.Add(Second(0.1f), Second(0.04817f));
        var after = Phase(0.02f, 0.02f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f, 0.1f);

        Assert.StartsWith("LOWERED", DuckingMode.Verdict(before, during, after), StringComparison.Ordinal);
    }

    [Fact]
    public void Small_changes_between_seconds_still_allow_a_verdict()
    {
        var before = Phase(0.1f, 0.096f, 0.105f, 0.099f);
        var during = Phase(0.096f, 0.1f, 0.102f, 0.098f);
        var after = Phase(0.103f, 0.098f, 0.1f, 0.1f);

        Assert.StartsWith("Not lowered", DuckingMode.Verdict(before, during, after), StringComparison.Ordinal);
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
        var missingClosingHalf = new DuckingPhase(1);
        missingClosingHalf.Add(Second(0.1f), new SoundLevel());

        Assert.StartsWith("No verdict", DuckingMode.Verdict(Phase(0.1f, 0.1f, 0.1f), gap, Phase(0.1f, 0.1f, 0.1f)), StringComparison.Ordinal);
        Assert.StartsWith("No verdict", DuckingMode.Verdict(Phase(0.1f, 0.1f, 0.1f), short_, Phase(0.1f, 0.1f, 0.1f)), StringComparison.Ordinal);
        Assert.StartsWith("No verdict", DuckingMode.Verdict(Phase(0.1f), missingClosingHalf, Phase(0.1f)), StringComparison.Ordinal);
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
