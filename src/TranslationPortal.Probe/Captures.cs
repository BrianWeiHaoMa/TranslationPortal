using NAudio.CoreAudioApi;
using NAudio.Wave;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Start;

namespace TranslationPortal.Probe;

/// <summary>
/// The one place the probe opens a capture: a recording endpoint through the app's Audio edge, or a program's sound by
/// process loopback, the probe's own instrument. The probe holds captured sound in memory as the app does, so before
/// either it keeps Windows Error Reporting from reporting a crash of its executable, as the app does for its own (S13).
/// </summary>
public static class Captures
{
    /// <summary>A capture on <paramref name="endpoint"/> opened by the app's edge, as Audio opens the microphone; not yet started.</summary>
    public static IEdgeStream OpenEndpoint(IAudioEdge edge, AudioEndpoint endpoint, ICaptureTarget target)
    {
        CrashReportExclusion.ExcludeThisExecutable();
        return edge.OpenCapture(endpoint.Id, target);
    }

    /// <summary>
    /// Captures, started, the sound of the program whose process is <paramref name="processId"/> and of every process it
    /// started (process loopback in include-tree mode, S1), measuring its level; throws <see cref="ProbeInstrumentException"/>.
    /// </summary>
    public static ProgramCapture OpenProgram(int processId)
    {
        CrashReportExclusion.ExcludeThisExecutable();
        return new ProgramCapture(processId);
    }
}

/// <summary>A started process-loopback capture of one program's process tree, keeping only its level.</summary>
public sealed class ProgramCapture : IDisposable
{
    /// <summary>The format the capture asks Windows for: 16-bit PCM, 44.1 kHz, stereo.</summary>
    public static readonly WaveFormat Format = new(44_100, 16, 2);

    private readonly object gate = new();
    private readonly SoundLevel level = new();
    private readonly WasapiRecorder recorder;
    private string? failure;

    internal ProgramCapture(int processId)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            throw new ProbeInstrumentException("process loopback needs Windows 10 version 2004 or later.");
        }

        try
        {
            recorder = new WasapiRecorderBuilder()
                .WithProcessLoopback((uint)processId, ProcessLoopbackMode.IncludeTargetProcessTree)
                .WithFormat(Format)
                .BuildAsync()
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            throw new ProbeInstrumentException($"process loopback of process {processId}: {e.Message}");
        }

        recorder.DataAvailable += (buffer, flags, _, _) =>
        {
            // Measured here and let go: nothing of the buffer outlives this call.
            lock (gate)
            {
                if ((flags & AudioClientBufferFlags.Silent) != 0)
                {
                    level.AddSilence(buffer.Length / 2);
                }
                else
                {
                    level.AddPcm16(buffer);
                }
            }
        };
        recorder.RecordingStopped += (_, stopped) =>
        {
            lock (gate)
            {
                failure ??= stopped.Exception?.Message;
            }
        };

        try
        {
            recorder.StartRecording();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            recorder.Dispose();
            throw new ProbeInstrumentException($"process loopback of process {processId}: {e.Message}");
        }
    }

    /// <summary>Why the capture stopped on its own, or null while it runs.</summary>
    public string? Failure
    {
        get
        {
            lock (gate)
            {
                return failure;
            }
        }
    }

    /// <summary>The level measured since the last call.</summary>
    public SoundLevel TakeLevel()
    {
        lock (gate)
        {
            return level.Reset();
        }
    }

    public void Dispose()
    {
        recorder.StopRecording();
        recorder.Dispose();
    }
}
