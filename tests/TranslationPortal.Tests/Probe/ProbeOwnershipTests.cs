using System.Text.RegularExpressions;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Probe;

/// <summary>
/// What the probe may do, read from its source: it opens the microphone, the headphones, and the virtual microphone
/// only through the app's Audio edge, and only its two instrument files name NAudio (R2); its program capture is process
/// loopback in include-tree mode (S1); it excludes itself from Windows Error Reporting before any capture (S13); and it
/// writes no file and sets no volume, mute, or default device (N3, R4, R2).
/// </summary>
public sealed partial class ProbeOwnershipTests
{
    private static readonly string Probe = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal.Probe");

    [Fact]
    public void Only_the_two_instrument_files_name_NAudio_and_neither_opens_a_device_stream()
    {
        Assert.Equal(["Captures.cs", "WindowsDefaults.cs"], Sources().Where(source => source.Text.Contains("NAudio", StringComparison.Ordinal)).Select(source => source.Name).Order());

        foreach (var opener in new[] { "WasapiCapture", "WasapiOut", "WasapiPlayer", "CreateAudioClient", "WithDevice", "WithLoopbackCapture", "WithDefaultDeviceStreamRouting", "WithCommunicationsMode" })
        {
            Assert.DoesNotContain(Sources(), source => source.Text.Contains(opener, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Its_program_capture_is_process_loopback_of_the_whole_process_tree()
    {
        var captures = Source("Captures.cs");

        Assert.Contains("WithProcessLoopback((uint)processId, ProcessLoopbackMode.IncludeTargetProcessTree)", captures, StringComparison.Ordinal);
        Assert.DoesNotContain("ExcludeTargetProcessTree", captures, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_capture_is_opened_in_one_file_after_the_crash_report_exclusion()
    {
        var openers = new[] { "OpenCapture(", "new ProgramCapture(", "WithProcessLoopback(" };
        Assert.DoesNotContain(Sources(), source => source.Name != "Captures.cs" && openers.Any(opener => source.Text.Contains(opener, StringComparison.Ordinal)));

        var captures = Source("Captures.cs");
        Assert.Matches(ExcludedThenEndpoint(), captures);
        Assert.Matches(ExcludedThenProgram(), captures);
        Assert.Single(Regex.Matches(captures, @"edge\.OpenCapture\("));
        Assert.Single(Regex.Matches(captures, @"new ProgramCapture\("));
    }

    [Fact]
    public void The_ducking_check_starts_all_three_streams_before_it_measures_them_open()
    {
        var ducking = Source("DuckingMode.cs");

        // The three opened as the app opens them: the microphone captured, the headphones and the cable played.
        var opened = ducking.IndexOf("held.Add(Captures.OpenEndpoint(run.Edge, microphone,", StringComparison.Ordinal);
        Assert.True(opened >= 0 && ducking.IndexOf("held.Add(run.Edge.OpenRender(headphones.Id,", opened, StringComparison.Ordinal) > opened);
        Assert.True(ducking.IndexOf("held.Add(run.Edge.OpenRender(cable.Id,", opened, StringComparison.Ordinal) > opened);
        var started = StartsEachHeld().Match(ducking);
        Assert.True(started.Success && started.Index > opened, "The held streams are not each started after they are opened.");
        Assert.True(ducking.IndexOf("Watch(run, capture, \"while open\"", started.Index, StringComparison.Ordinal) > started.Index, "The middle phase is not measured after the streams start.");
    }

    [Fact]
    public void It_writes_no_file_and_sets_no_volume_mute_or_default_device()
    {
        var forbidden = new[]
        {
            "File.", "FileStream", "StreamWriter", "BinaryWriter", "WaveFileWriter", "FileInfo",
            "AudioEndpointVolume", "SimpleAudioVolume", "AudioStreamVolume", "MasterVolume", "Mute", "SetDefault", "PolicyConfig",
        };

        foreach (var word in forbidden)
        {
            Assert.DoesNotContain(Sources(), source => source.Text.Contains(word, StringComparison.Ordinal));
        }
    }

    private static IEnumerable<(string Name, string Text)> Sources() =>
        Directory.EnumerateFiles(Probe, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Select(path => (Path.GetFileName(path), File.ReadAllText(path)));

    private static string Source(string name) => File.ReadAllText(Path.Combine(Probe, name));

    [GeneratedRegex(@"CrashReportExclusion\.ExcludeThisExecutable\(\);\s*return edge\.OpenCapture\(")]
    private static partial Regex ExcludedThenEndpoint();

    [GeneratedRegex(@"CrashReportExclusion\.ExcludeThisExecutable\(\);\s*return new ProgramCapture\(")]
    private static partial Regex ExcludedThenProgram();

    [GeneratedRegex(@"foreach \(var stream in held\)\s*\{\s*stream\.Start\(\);\s*\}")]
    private static partial Regex StartsEachHeld();
}
