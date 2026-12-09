using TranslationPortal.Audio.Edge;

namespace TranslationPortal.Audio;

/// <summary>
/// Which programs record from the virtual microphone: Windows' audio sessions on VB-CABLE's recording endpoint, read on
/// the clock (R7) so a call app that is already running shows as it opens and closes its microphone, with no endpoint or
/// process change to announce it. Read from Windows alone, never from a call app (N1). Each read belongs to the
/// recording endpoint it began on; one finishing after that endpoint was replaced, or after shutdown, is discarded.
/// </summary>
public sealed partial class AudioRouter
{
    private static readonly TimeSpan RecordingProgramsPoll = TimeSpan.FromSeconds(1);

    // Held for a read's whole call into Windows, and by shutdown before it releases the edge. Not deviceGate: a slow read
    // must not hold back an endpoint's loss, whose generation then discards the read.
    private readonly object recordingReadGate = new();

    private string? recordingEndpointRead;
    private long recordingEndpointGeneration;
    private IReadOnlyList<string>? recordingPrograms;
    private IDisposable? recordingProgramsPoll;

    /// <summary>
    /// The listing with the programs last read from its recording endpoint. A new recording endpoint, or none, forgets
    /// what was read from the one before and starts reading the new one. Under stateGate.
    /// </summary>
    private VirtualCableListing WithRecordingProgramsLocked(VirtualCableListing listing)
    {
        if (listing.RecordingEndpointId != recordingEndpointRead)
        {
            recordingEndpointRead = listing.RecordingEndpointId;
            recordingEndpointGeneration++;
            recordingPrograms = null;
            ArmRecordingProgramsPollLocked();
        }

        return listing with { RecordingPrograms = recordingPrograms };
    }

    /// <summary>Under stateGate, which shutdown also takes before it ends the poll.</summary>
    private void ArmRecordingProgramsPollLocked()
    {
        recordingProgramsPoll?.Dispose();
        recordingProgramsPoll = null;
        if (shutDown || recordingEndpointRead is not { } endpointId)
        {
            return;
        }

        var generation = recordingEndpointGeneration;
        recordingProgramsPoll = edge.Clock.WakeAt(edge.Clock.Now + RecordingProgramsPoll, () => ReadRecordingPrograms(endpointId, generation));
    }

    /// <summary>Ends the poll for good. Under stateGate, at shutdown.</summary>
    private void EndRecordingProgramsLocked()
    {
        recordingProgramsPoll?.Dispose();
        recordingProgramsPoll = null;
    }

    /// <summary>Waits for a read in progress, so the edge outlives it. At shutdown, after the poll has ended.</summary>
    private void AwaitRecordingRead()
    {
        lock (recordingReadGate)
        {
        }
    }

    /// <summary>One read, reported only if its recording endpoint is still the one read and Audio still runs.</summary>
    private void ReadRecordingPrograms(string endpointId, long generation)
    {
        lock (recordingReadGate)
        {
            if (!IsCurrentRecordingRead(generation))
            {
                return;
            }

            var sessions = edge.CaptureSessions(endpointId);
            var programs = sessions is null ? null : RecordingPrograms.Of(sessions, edge.CurrentProcessId, edge.RunningProcesses);
            lock (stateGate)
            {
                // The endpoint may have been replaced, or Audio shut down, while Windows answered.
                if (shutDown || generation != recordingEndpointGeneration)
                {
                    return;
                }

                recordingPrograms = programs;
                if (listingReported is { } listing)
                {
                    ReportListing(listing);
                }

                ArmRecordingProgramsPollLocked();
            }
        }

        outbox.Drain();
    }

    private bool IsCurrentRecordingRead(long generation)
    {
        lock (stateGate)
        {
            return !shutDown && generation == recordingEndpointGeneration;
        }
    }
}

/// <summary>Who records from an endpoint, by name, from Windows' sessions on it.</summary>
public static class RecordingPrograms
{
    /// <summary>What a recording program is called when neither its process nor its session names it.</summary>
    public const string Unnamed = "another program";

    // The version information of Windows' own programs names Windows, not the program.
    private const string WindowsItself = "Windows® Operating System";

    /// <summary>
    /// Each program recording now, once, in order, any unnamed last: the processes of the active sessions that are neither Windows'
    /// system sounds, nor Windows' own processes (0 and 4), nor TranslationPortal. Named by their product name, else
    /// their executable's name, else the session's own name; a recorder none of these names still counts, as
    /// <see cref="Unnamed"/>, so an active recorder is never reported as nobody.
    /// </summary>
    public static IReadOnlyList<string> Of(IReadOnlyList<CaptureSession> sessions, int currentProcessId, Func<IReadOnlyList<RunningProcess>?> runningProcesses)
    {
        var recording = sessions
            .Where(session => session.Active && !session.SystemSounds && session.ProcessId is not (0 or 4) && session.ProcessId != currentProcessId)
            .ToList();
        if (recording.Count == 0)
        {
            return [];
        }

        var processes = (runningProcesses() ?? [])
            .GroupBy(process => process.ProcessId)
            .ToDictionary(group => group.Key, group => group.First());
        return recording
            .Select(session => NameOf(session, processes.GetValueOrDefault(session.ProcessId)))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(name => name == Unnamed)
            .ThenBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static string NameOf(CaptureSession session, RunningProcess? process)
    {
        if (process is not null)
        {
            var product = process.ProductName.Trim();
            if (product.Length > 0 && !product.Contains(WindowsItself, StringComparison.OrdinalIgnoreCase))
            {
                return product;
            }

            if (Path.GetFileNameWithoutExtension(process.ExecutablePath) is { Length: > 0 } file)
            {
                return file;
            }
        }

        // A session's own name can be an indirect resource string ("@%SystemRoot%\..."), which names nothing to a person.
        var own = session.DisplayName?.Trim();
        return !string.IsNullOrEmpty(own) && !own.StartsWith('@') ? own : Unnamed;
    }
}
