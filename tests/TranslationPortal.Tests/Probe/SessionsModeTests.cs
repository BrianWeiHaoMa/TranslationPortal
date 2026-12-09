using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Probe;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Probe;

/// <summary>
/// The probe's sessions mode, through the app's Audio edge alone: who records from VB-CABLE's recording endpoint in the
/// app's own words, each session as Windows lists it, unknown kept apart from nobody, and no cable said as such.
/// </summary>
public sealed class SessionsModeTests
{
    [Fact]
    public void Without_vb_cables_recording_endpoint_it_says_it_found_none()
    {
        var (output, exit) = RunSessions(new StandInAudioEdge(new StandInClock()));

        Assert.Equal(ProbeExit.Done, exit);
        Assert.Contains("Found no VB-CABLE recording endpoint", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_program_recording_is_named_as_the_app_names_it_beside_each_session_windows_lists()
    {
        var edge = new StandInAudioEdge(new StandInClock());
        edge.AddVirtualCable();
        edge.AddProcess(50, 10, 100, @"C:\Apps\Discord\Discord.exe", "Discord");
        edge.CableRecording!.Sessions = [new(50, true, false, null), new(0, true, true, "@%SystemRoot%\\System32\\AudioSrv.Dll,-202")];

        var (output, exit) = RunSessions(edge);

        Assert.Equal(ProbeExit.Done, exit);
        Assert.Contains("Watching \"CABLE Output (VB-Audio Virtual Cable)\"", output, StringComparison.Ordinal);
        Assert.Contains("In use by Discord (2 sessions)", output, StringComparison.Ordinal);
        Assert.Contains("process 50: recording", output, StringComparison.Ordinal);
        Assert.Contains("process 0: recording, system sounds", output, StringComparison.Ordinal);
    }

    [Fact]
    public void No_recorder_and_sessions_windows_will_not_list_are_said_apart()
    {
        var edge = new StandInAudioEdge(new StandInClock());
        edge.AddVirtualCable();
        edge.CableRecording!.Sessions = [new(60, false, false, "Zoom")];

        var none = RunSessions(edge).Output;
        Assert.Contains("Not in use by any program (1 session)", none, StringComparison.Ordinal);
        Assert.Contains("process 60: not recording, named \"Zoom\"", none, StringComparison.Ordinal);

        edge.CableRecording.Sessions = null;
        var unknown = RunSessions(edge).Output;
        Assert.Contains("Windows did not list this endpoint's sessions", unknown, StringComparison.Ordinal);
        Assert.DoesNotContain("Not in use", unknown, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unnamed_recorder_is_still_said_to_record()
    {
        var edge = new StandInAudioEdge(new StandInClock());
        edge.AddVirtualCable();
        edge.CableRecording!.Sessions = [new(80, true, false, null)];

        Assert.Contains($"In use by {RecordingPrograms.Unnamed}", RunSessions(edge).Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_duration_outside_its_bounds_is_refused_with_or_without_vb_cable()
    {
        var edge = new StandInAudioEdge(new StandInClock());
        Assert.Throws<ProbeUsageException>(() => RunSessions(edge, "0"));

        edge.AddVirtualCable();
        Assert.Throws<ProbeUsageException>(() => RunSessions(edge, "0"));
    }

    /// <summary>One read: the user's Ctrl+C, given before it starts, ends the watch after its first read.</summary>
    private static (string Output, int Exit) RunSessions(StandInAudioEdge edge, string seconds = "30")
    {
        using var output = new StringWriter();
        var exit = SessionsMode.Run(new ProbeRun(edge, edge.Clock, output, new CancellationToken(canceled: true)), ProbeArguments.Parse(["--seconds", seconds]));
        return (output.ToString(), exit);
    }
}
