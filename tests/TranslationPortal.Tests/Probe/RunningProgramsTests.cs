using TranslationPortal.Probe;

namespace TranslationPortal.Tests.Probe;

/// <summary>Which process of a named program the probe captures with its process tree (S1).</summary>
public sealed class RunningProgramsTests
{
    [Fact]
    public void A_program_is_captured_at_the_process_no_other_process_of_it_started_whatever_the_numbers()
    {
        RunningProcess[] processes =
        [
            new(10, 1, "explorer.exe"),
            new(50, 10, "Discord.exe"),
            new(21, 50, "Discord.exe"),
            new(22, 21, "discord.exe"),
            new(30, 10, "chrome.exe"),
            new(31, 30, "chrome.exe"),
        ];

        Assert.Equal([50], RunningPrograms.Roots(processes, "Discord").Select(p => p.Id));
        Assert.Equal([50], RunningPrograms.Roots(processes, "discord.EXE").Select(p => p.Id));
        Assert.Equal([30], RunningPrograms.Roots(processes, "chrome").Select(p => p.Id));
        Assert.Empty(RunningPrograms.Roots(processes, "Teams"));
    }

    [Fact]
    public void A_process_of_the_program_started_through_a_helper_of_another_name_is_still_inside_its_tree()
    {
        RunningProcess[] processes =
        [
            new(10, 1, "explorer.exe"),
            new(40, 10, "Discord.exe"),
            new(41, 40, "Helper.exe"),
            new(12, 41, "Discord.exe"),
        ];

        Assert.Equal([40], RunningPrograms.Roots(processes, "Discord").Select(p => p.Id));
    }

    [Fact]
    public void Separate_programs_of_one_name_are_each_a_root_and_a_reused_parent_number_ends_the_walk()
    {
        RunningProcess[] processes =
        [
            new(10, 1, "explorer.exe"),
            new(40, 10, "notepad.exe"),
            new(60, 10, "notepad.exe"),

            // Two processes naming each other as parent, as a reused number can make them.
            new(70, 71, "other.exe"),
            new(71, 70, "other.exe"),
        ];

        Assert.Equal([40, 60], RunningPrograms.Roots(processes, "notepad").Select(p => p.Id));
        Assert.Empty(RunningPrograms.Roots(processes, "other"));
    }
}
