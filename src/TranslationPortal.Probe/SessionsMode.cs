using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;

namespace TranslationPortal.Probe;

/// <summary>
/// Watches the audio sessions Windows keeps on VB-CABLE's recording endpoint, the virtual microphone call apps list,
/// through the app's own Audio edge: each session as Windows lists it, and which programs the app would say record from
/// it. It reads Windows alone, never a call app, and changes nothing.
/// </summary>
public static class SessionsMode
{
    public const string Usage = "sessions [--seconds N]                    watch which programs record from the virtual microphone (30 s)";

    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    public static int Run(ProbeRun run, ProbeArguments arguments)
    {
        var seconds = arguments.Seconds(30);
        var recording = VirtualCable.RecordingEndpoint(run.Edge.ActiveEndpoints());
        if (recording is null)
        {
            run.Out.WriteLine("Found no VB-CABLE recording endpoint: install it from https://vb-audio.com/Cable/, or enable its recording side.");
            return ProbeExit.Done;
        }

        run.Out.WriteLine($"Watching \"{recording.Name}\" for {seconds.TotalSeconds:0} s. Open and close the microphone in your call app (join and leave a voice channel).");
        var started = run.Clock.Now;
        string? said = null;

        // A read at the start and after each second, as the app reads, the last at the end; only a change is printed.
        for (var read = 0; read <= (int)seconds.TotalSeconds; read++)
        {
            if (read > 0 && !run.Wait(Every))
            {
                break;
            }

            var reading = Describe(run, run.Edge.CaptureSessions(recording.Id));
            if (reading != said)
            {
                run.Out.WriteLine($"[{(run.Clock.Now - started).TotalSeconds,5:0.0} s] {reading}");
                said = reading;
            }
        }

        return ProbeExit.Done;
    }

    /// <summary>What one read shows: the app's words for it, then each session as Windows lists it.</summary>
    public static string Describe(ProbeRun run, IReadOnlyList<CaptureSession>? sessions)
    {
        if (sessions is null)
        {
            return "Windows did not list this endpoint's sessions: the app shows nothing about who records.";
        }

        var programs = RecordingPrograms.Of(sessions, run.Edge.CurrentProcessId, run.Edge.RunningProcesses);
        var verdict = programs.Count > 0 ? $"In use by {string.Join(", ", programs)}" : "Not in use by any program";
        var listed = sessions.Select(session =>
            $"{Environment.NewLine}    process {session.ProcessId}: {(session.Active ? "recording" : "not recording")}"
            + (session.SystemSounds ? ", system sounds" : "")
            + (string.IsNullOrWhiteSpace(session.DisplayName) ? "" : $", named \"{session.DisplayName}\""));
        return $"{verdict} ({sessions.Count} session{(sessions.Count == 1 ? "" : "s")}){string.Concat(listed)}";
    }
}
