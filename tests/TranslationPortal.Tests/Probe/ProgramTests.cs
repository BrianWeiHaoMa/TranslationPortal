using System.Diagnostics;
using TranslationPortal.Probe;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Probe;

/// <summary>
/// The built probe, run as the user runs it: in every mode, on a PC lacking what that mode needs (on one with no
/// sound device, everything), it says what it found none of and ends with success within seconds, never throwing.
/// </summary>
public sealed class ProgramTests
{
    private static readonly TimeSpan Seconds = TimeSpan.FromSeconds(20);

    // Names nothing on any PC has, so on a PC with devices too each mode stops at what it could not find.
    private const string NoSuchEndpoint = "No such endpoint 7f3a";
    private const string NoSuchProgram = "no-such-program-7f3a";

    [Theory]
    [InlineData("microphone", NoSuchEndpoint)]
    [InlineData("tone", NoSuchEndpoint)]
    [InlineData("tone", NoSuchEndpoint, "--record", NoSuchEndpoint)]
    [InlineData("loopback", NoSuchProgram)]
    [InlineData("calibrate", NoSuchProgram)]
    [InlineData("ducking", NoSuchEndpoint, NoSuchEndpoint, NoSuchProgram)]
    public void Each_mode_says_what_it_found_none_of_and_ends_with_success(params string[] words)
    {
        var run = RunProbe(words);

        Assert.Equal(ProbeExit.Done, run.ExitCode);
        Assert.Contains("Found no ", run.Output, StringComparison.Ordinal);
        Assert.Empty(run.Errors);
    }

    [Fact]
    public void Devices_lists_what_Windows_lists_or_says_it_lists_nothing()
    {
        var run = RunProbe("devices");

        Assert.Equal(ProbeExit.Done, run.ExitCode);
        Assert.True(
            run.Output.Contains("Found no audio endpoint", StringComparison.Ordinal) || run.Output.Contains("VB-CABLE:", StringComparison.Ordinal),
            run.Output);
        Assert.Empty(run.Errors);
    }

    [Fact]
    public void Sessions_watches_the_virtual_microphone_or_says_it_found_none()
    {
        var run = RunProbe("sessions", "--seconds", "1");

        Assert.Equal(ProbeExit.Done, run.ExitCode);
        Assert.True(
            run.Output.Contains("Found no VB-CABLE recording endpoint", StringComparison.Ordinal) || run.Output.Contains("Watching \"", StringComparison.Ordinal),
            run.Output);
        Assert.Empty(run.Errors);
    }

    [Fact]
    public void Calibration_needs_time_to_measure_a_drop_and_return()
    {
        var run = RunProbe("calibrate", NoSuchProgram, "--seconds", "7");

        Assert.Equal(ProbeExit.WrongUse, run.ExitCode);
        Assert.Contains("at least 8 seconds", run.Output, StringComparison.Ordinal);
        Assert.Contains("Usage: calibrate PROGRAM", run.Output, StringComparison.Ordinal);
        Assert.Empty(run.Errors);
    }

    [Theory]
    [InlineData]
    [InlineData("record")]
    [InlineData("microphone")]
    [InlineData("microphone", NoSuchEndpoint, "--seconds", "0")]
    public void Words_it_does_not_take_are_answered_with_how_to_use_it(params string[] words)
    {
        var run = RunProbe(words);

        Assert.Equal(ProbeExit.WrongUse, run.ExitCode);
        Assert.Contains("microphone NAME", run.Output, StringComparison.Ordinal);
        Assert.Empty(run.Errors);
    }

    /// <summary>The probe the build made, in its own output folder, apart from the app's.</summary>
    private static string Executable
    {
        get
        {
            // tests/…/bin/<configuration>/<framework>/: the probe's output is under the same configuration and framework.
            var framework = new DirectoryInfo(AppContext.BaseDirectory);
            var path = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal.Probe", "bin", framework.Parent!.Name, framework.Name, "win-x64", "TranslationPortal.Probe.exe");
            Assert.True(File.Exists(path), $"The probe was not built at {path}.");
            return path;
        }
    }

    private static (int ExitCode, string Output, string Errors) RunProbe(params string[] words)
    {
        var start = new ProcessStartInfo(Executable)
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        foreach (var word in words)
        {
            start.ArgumentList.Add(word);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(Seconds))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail($"The probe did not exit within {Seconds.TotalSeconds} seconds.");
        }

        process.WaitForExit();
        return (process.ExitCode, output.GetAwaiter().GetResult(), errors.GetAwaiter().GetResult());
    }
}
