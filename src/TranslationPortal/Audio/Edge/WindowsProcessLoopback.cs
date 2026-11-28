using NAudio.CoreAudioApi;
using NAudio.Wave;
using TranslationPortal.Clock;

namespace TranslationPortal.Audio.Edge;

/// <summary>
/// One WASAPI process-loopback capture stream in include-tree mode (S1), opened through NAudio 3's
/// <see cref="WasapiRecorderBuilder"/> without communications activation (S14) and without touching any program's
/// volume or mute (R2). Holds a verified handle to the target process across activation so a recycled PID can never be
/// captured, and feeds packets through <see cref="CapturePump"/> on the shared clock (R7).
/// </summary>
internal sealed class WindowsProcessLoopback : IEdgeStream
{
    private static readonly WaveFormat CaptureFormat = new(44_100, 16, 2);

    private readonly object gate = new();
    private readonly ICaptureTarget target;
    private readonly IClock clock;
    private readonly Action onFailed;
    private readonly WasapiRecorder recorder;
    private readonly EdgeSampleFormat sampleFormat;
    private readonly SinglePacketSource packetSource = new();
    private readonly CapturePump pump;
    private bool started;
    private bool stopping;
    private bool failed;
    private bool disposed;

    public WindowsProcessLoopback(ProcessIdentity process, ICaptureTarget target, IClock clock, Action onFailed)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(onFailed);
        this.target = target;
        this.clock = clock;
        this.onFailed = onFailed;

        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            throw new AudioEdgeException("Process loopback requires Windows 10 version 2004 or later.");
        }

        // Keeping the verified process handle open across BuildAsync prevents Windows from recycling the PID mid-open.
        using var verified = WindowsProcessSnapshot.TryOpenVerified(process)
            ?? throw new AudioEdgeException($"Process {process.ProcessId} is no longer running with the verified identity.");

        try
        {
            recorder = new WasapiRecorderBuilder()
                .WithProcessLoopback((uint)process.ProcessId, ProcessLoopbackMode.IncludeTargetProcessTree)
                .WithFormat(CaptureFormat)
                .BuildAsync()
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            throw new AudioEdgeException($"Process loopback of process {process.ProcessId} failed to open: {failure.Message}");
        }

        if (!WindowsProcessSnapshot.IsStillActive(verified))
        {
            recorder.Dispose();
            throw new AudioEdgeException($"Process {process.ProcessId} exited during process loopback activation.");
        }

        sampleFormat = EdgeSampleFormat.From(recorder.WaveFormat);
        pump = new CapturePump(sampleFormat, packetSource, target, clock);
        recorder.DataAvailable += OnDataAvailable;
        recorder.RecordingStopped += OnRecordingStopped;
    }

    public AudioFormat Format => sampleFormat.Format;

    public void Start()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (started)
            {
                throw new InvalidOperationException("The stream was already started.");
            }

            started = true;
        }

        try
        {
            recorder.StartRecording();
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            lock (gate)
            {
                failed = true;
            }

            throw new AudioEdgeException($"Process loopback failed to start: {failure.Message}");
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            stopping = true;
            disposed = true;
        }

        try
        {
            recorder.StopRecording();
        }
        catch (Exception)
        {
            // A stream never started or already stopped has nothing to stop.
        }

        recorder.Dispose();

        // Wait for any callback already inside the lock to leave before returning.
        lock (gate)
        {
        }
    }

    private void OnDataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        lock (gate)
        {
            if (stopping || disposed || failed)
            {
                return;
            }

            var frames = buffer.Length / sampleFormat.BytesPerFrame;
            if (frames <= 0)
            {
                return;
            }

            var silent = flags.HasFlag(AudioClientBufferFlags.Silent);
            var bytes = new byte[frames * sampleFormat.BytesPerFrame];
            if (!silent)
            {
                buffer[..bytes.Length].CopyTo(bytes);
            }

            var timing = new CapturePacketTiming(
                frames,
                devicePosition,
                flags.HasFlag(AudioClientBufferFlags.TimestampError) ? null : WindowsStamp.ToInstant(qpcPosition, clock),
                flags.HasFlag(AudioClientBufferFlags.DataDiscontinuity));
            packetSource.Hold(new CapturePacket(bytes, timing, silent));
            pump.Pump();
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs args)
    {
        var notify = false;
        lock (gate)
        {
            if (!stopping && !disposed && !failed)
            {
                failed = true;
                if (!pump.HasFailed)
                {
                    target.Failed();
                }

                notify = true;
            }
        }

        if (notify)
        {
            onFailed();
        }
    }

    private sealed class SinglePacketSource : ICapturePackets
    {
        private CapturePacket? pending;

        public void Hold(CapturePacket packet) => pending = packet;

        public CapturePacket? Next()
        {
            var next = pending;
            pending = null;
            return next;
        }
    }
}
