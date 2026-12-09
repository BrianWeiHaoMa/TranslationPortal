using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The stand-in for Audio's Windows edge (R8), behaving as a real endpoint does. Time moves only through
/// <see cref="Advance"/>, in periods of <see cref="Period"/>. A microphone delivers each period's frames only once the
/// whole period has been captured, so sound reaches Audio after it was captured. A playback endpoint is handed frames
/// by default <see cref="RenderAhead"/> before it plays them and says when each began to play, so what was handed, what played,
/// and when are three separate facts a check can read. Safe to drive from two threads, as a real edge is: its callbacks
/// run under its one lock, which opening, starting, and disposing a stream also take, so a stream disposed while a
/// callback runs waits for it; <see cref="EndpointsChanged"/> is raised with no lock held.
/// </summary>
public sealed class StandInAudioEdge(StandInClock clock) : IAudioEdge
{
    public static readonly TimeSpan Period = TimeSpan.FromMilliseconds(10);
    public static readonly TimeSpan RenderAhead = TimeSpan.FromMilliseconds(20);
    public static readonly AudioFormat Stereo48k = new(48_000, 2);
    public static readonly AudioFormat Mono48k = new(48_000, 1);

    private readonly List<StandInEndpoint> endpoints = [];
    private readonly List<StandInStream> running = [];
    private readonly Dictionary<EndpointFlow, string> defaults = [];
    private readonly List<StandInProcess> processes =
    [
        new StandInProcess(
            new RunningProcess(1, 0, 100, @"C:\TranslationPortal\TranslationPortal.exe", "TranslationPortal", "TranslationPortal", true),
            Stereo48k),
    ];

    internal object Gate { get; } = new();

    public event Action? EndpointsChanged;

    public event Action? ProcessesChanged;

    public StandInClock Clock { get; } = clock;

    IClock IAudioEdge.Clock => Clock;

    public int CurrentProcessId { get; set; } = 1;

    /// <summary>When true, <see cref="RunningProcesses"/> returns null to simulate a snapshot failure.</summary>
    public bool FailProcessSnapshot { get; set; }

    /// <summary>The identifier of every stream opened, in order.</summary>
    public List<string> Opened { get; } = [];

    /// <summary>Every process identity for which process loopback was opened, in order.</summary>
    public List<ProcessIdentity> OpenedProcessLoopbacks { get; } = [];

    public StandInEndpoint AddMicrophone(string id, string name, AudioFormat? format = null) =>
        Add(new AudioEndpoint(id, name, EndpointFlow.Capture), format ?? Mono48k);

    /// <summary>
    /// VB-CABLE: its recording endpoint, named as installed unless the user renamed it in Windows, then its playback
    /// endpoint, which the virtual microphone plays to and which is returned.
    /// </summary>
    public StandInEndpoint AddVirtualCable(AudioFormat? format = null, string recordingName = "CABLE Output (VB-Audio Virtual Cable)", TimeSpan? renderAhead = null)
    {
        CableRecording = Add(new AudioEndpoint("cable-recording", recordingName, EndpointFlow.Capture, VirtualCableSide.Recording), Stereo48k);
        return Add(new AudioEndpoint("cable-playback", "CABLE Input (VB-Audio Virtual Cable)", EndpointFlow.Render, VirtualCableSide.Playback), format ?? Stereo48k, renderAhead);
    }

    /// <summary>A playback endpoint that is not VB-CABLE's, such as the user's headphones.</summary>
    public StandInEndpoint AddHeadphones(string id = "headphones-1", string name = "Headphones (USB Audio)", AudioFormat? format = null, TimeSpan? renderAhead = null) =>
        Add(new AudioEndpoint(id, name, EndpointFlow.Render), format ?? Stereo48k, renderAhead);

    /// <summary>VB-CABLE's recording endpoint, once <see cref="AddVirtualCable"/> has added it.</summary>
    public StandInEndpoint? CableRecording { get; private set; }

    public IReadOnlyList<AudioEndpoint> ActiveEndpoints()
    {
        lock (Gate)
        {
            return endpoints.Where(endpoint => endpoint.IsActive).Select(endpoint => endpoint.Endpoint).ToList();
        }
    }

    /// <summary>Windows' console-role default of this flow: named only while that endpoint is active, as Windows names it.</summary>
    public string? DefaultEndpointId(EndpointFlow flow)
    {
        lock (Gate)
        {
            return defaults.TryGetValue(flow, out var id) && endpoints.Any(endpoint => endpoint.IsActive && endpoint.Endpoint.Id == id)
                ? id
                : null;
        }
    }

    /// <summary>Makes <paramref name="endpoint"/> (or none) Windows' console-role default of its flow, and says so as Windows does.</summary>
    public void SetDefault(EndpointFlow flow, StandInEndpoint? endpoint, bool notify = true)
    {
        lock (Gate)
        {
            if (endpoint is null)
            {
                defaults.Remove(flow);
            }
            else
            {
                defaults[flow] = endpoint.Endpoint.Id;
            }
        }

        if (notify)
        {
            RaiseEndpointsChanged();
        }
    }

    public IReadOnlyList<RunningProcess>? RunningProcesses()
    {
        lock (Gate)
        {
            return FailProcessSnapshot ? null : processes.Select(process => process.Info).ToList();
        }
    }

    /// <summary>
    /// The sessions the endpoint holds, as Windows lists them; null, as when Windows will not list them, until a check
    /// gives the endpoint some, and for an endpoint that went.
    /// </summary>
    public IReadOnlyList<CaptureSession>? CaptureSessions(string endpointId)
    {
        StandInEndpoint? endpoint;
        lock (Gate)
        {
            endpoint = endpoints.FirstOrDefault(each => each.Endpoint.Id == endpointId && each.IsActive);
        }

        var sessions = endpoint?.Sessions?.ToList();
        WhileReadingSessions?.Invoke();
        return sessions;
    }

    /// <summary>Runs inside each read of an endpoint's sessions, after they were taken, before they are returned.</summary>
    public Action? WhileReadingSessions { get; set; }

    public IEdgeStream OpenCapture(string endpointId, ICaptureTarget target) =>
        Open(endpointId, EndpointFlow.Capture, endpoint => new StandInStream(this, endpoint, target, null));

    public IEdgeStream OpenRender(string endpointId, IRenderSource source) =>
        Open(endpointId, EndpointFlow.Render, endpoint => new StandInStream(this, endpoint, null, source));

    public IEdgeStream OpenProcessLoopback(ProcessIdentity process, ICaptureTarget target)
    {
        lock (Gate)
        {
            var match = processes.SingleOrDefault(p =>
                p.Info.ProcessId == process.ProcessId && p.Info.CreatedAtTicks == process.CreatedAtTicks);
            if (match is null || match.RefusesToOpen)
            {
                throw new AudioEdgeException($"Cannot open process loopback for PID {process.ProcessId} ({process.CreatedAtTicks}).");
            }

            OpenedProcessLoopbacks.Add(process);
            var endpoint = match.LoopbackEndpoint ??= new StandInEndpoint(
                this,
                new AudioEndpoint($"process-{process.ProcessId}-{process.CreatedAtTicks}", match.Info.ExecutablePath ?? string.Empty, EndpointFlow.Capture),
                match.Format,
                RenderAhead);
            var stream = new StandInStream(this, endpoint, target, null);
            endpoint.Stream = stream;
            endpoint.Streams.Add(stream);
            match.Streams.Add(stream);
            return stream;
        }
    }

    /// <summary>Adds a running process to the stand-in snapshot and optionally raises <see cref="ProcessesChanged"/>.</summary>
    public StandInProcess AddProcess(
        int pid,
        int parentPid,
        long? createdAtTicks,
        string? executablePath,
        string productName = "",
        string companyName = "",
        bool ancestryKnown = true,
        AudioFormat? format = null,
        bool notify = true)
    {
        var added = new StandInProcess(
            new RunningProcess(pid, parentPid, createdAtTicks, executablePath, productName, companyName, ancestryKnown),
            format ?? Stereo48k);
        lock (Gate)
        {
            processes.Add(added);
        }

        if (notify)
        {
            ProcessesChanged?.Invoke();
        }

        return added;
    }

    /// <summary>Replaces TranslationPortal's own process entry (for ancestor/self exclusion tests).</summary>
    public void SetSelfProcess(int pid, int parentPid, long? createdAtTicks = 100, string? path = @"C:\TranslationPortal\TranslationPortal.exe", bool ancestryKnown = true, bool notify = true)
    {
        lock (Gate)
        {
            processes.RemoveAll(p => p.Info.ProcessId == CurrentProcessId || p.Info.ProcessId == pid);
            CurrentProcessId = pid;
            processes.Add(new StandInProcess(
                new RunningProcess(pid, parentPid, createdAtTicks, path, "TranslationPortal", "TranslationPortal", ancestryKnown),
                Stereo48k));
        }

        if (notify)
        {
            ProcessesChanged?.Invoke();
        }
    }

    /// <summary>Removes a running process from the snapshot (simulating process exit) and optionally raises <see cref="ProcessesChanged"/>.</summary>
    public void RemoveProcess(StandInProcess process, bool failStream = false, bool notify = true)
    {
        lock (Gate)
        {
            processes.Remove(process);
            if (failStream)
            {
                process.LoopbackEndpoint?.Stream?.Fail();
            }
        }

        if (notify)
        {
            ProcessesChanged?.Invoke();
        }
    }

    public void RaiseProcessesChanged() => ProcessesChanged?.Invoke();

    /// <summary>
    /// Run with no lock held after each period's capture and before its render, as a caller that keeps up with the
    /// capture thread acts on a packet before the next render period: Directions' checks wait for it here.
    /// </summary>
    public Action? AfterCapture { get; set; }

    /// <summary>Moves the clock by <paramref name="span"/>, a period at a time, running every started stream at each step.</summary>
    public void Advance(TimeSpan span)
    {
        while (span > TimeSpan.Zero)
        {
            var step = span < Period ? span : Period;
            span -= step;
            lock (Gate)
            {
                Clock.Advance(step);

                // Capture before render, as a real capture packet precedes the render period that could carry it.
                foreach (var stream in running.Where(stream => stream.Target is not null).ToList())
                {
                    stream.Step();
                }

                if (AfterCapture is null)
                {
                    StepRender();
                }
            }

            if (AfterCapture is { } afterCapture)
            {
                afterCapture();
                lock (Gate)
                {
                    StepRender();
                }
            }
        }
    }

    /// <summary>
    /// The notice as raised now, to be delivered when the check chooses: a notice already on its way to a subscriber
    /// when that subscriber leaves, as one Windows dispatched can be.
    /// </summary>
    public Action NoticeOnItsWay()
    {
        var subscribers = EndpointsChanged;
        return () => subscribers?.Invoke();
    }

    internal void RaiseEndpointsChanged() => EndpointsChanged?.Invoke();

    private void StepRender()
    {
        foreach (var stream in running.Where(stream => stream.Source is not null).ToList())
        {
            stream.Step();
        }
    }

    internal void Started(StandInStream stream) => running.Add(stream);

    internal void Ended(StandInStream stream) => running.Remove(stream);

    private StandInEndpoint Add(AudioEndpoint endpoint, AudioFormat format, TimeSpan? renderAhead = null)
    {
        var added = new StandInEndpoint(this, endpoint, format, renderAhead ?? RenderAhead);
        lock (Gate)
        {
            endpoints.Add(added);
        }

        RaiseEndpointsChanged();
        return added;
    }

    private StandInStream Open(string endpointId, EndpointFlow flow, Func<StandInEndpoint, StandInStream> make)
    {
        lock (Gate)
        {
            var endpoint = endpoints.SingleOrDefault(endpoint => endpoint.IsActive && endpoint.Endpoint.Id == endpointId && endpoint.Endpoint.Flow == flow)
                ?? throw new AudioEdgeException($"No active {flow} endpoint {endpointId}.");
            if (endpoint.RefusesToOpen)
            {
                throw new AudioEdgeException($"Windows refused to open {endpointId}.");
            }

            Opened.Add(endpointId);
            var stream = make(endpoint);
            endpoint.Stream = stream;
            endpoint.Streams.Add(stream);
            return stream;
        }
    }
}

/// <summary>One endpoint of the stand-in edge, and the records of its latest stream.</summary>
public sealed class StandInEndpoint(StandInAudioEdge edge, AudioEndpoint endpoint, AudioFormat format, TimeSpan renderAhead)
{
    public AudioEndpoint Endpoint { get; private set; } = endpoint;

    public AudioFormat Format { get; } = format;

    public TimeSpan RenderAhead { get; } = renderAhead;

    public bool IsActive { get; private set; } = true;

    /// <summary>While true, Windows refuses to open a stream on it.</summary>
    public bool RefusesToOpen { get; set; }

    /// <summary>While true, Windows opens a stream on it but refuses to start it.</summary>
    public bool RefusesToStart { get; set; }

    /// <summary>The audio sessions Windows lists on it, or null while it will not list them.</summary>
    public List<CaptureSession>? Sessions { get; set; }

    /// <summary>
    /// While set, the sound reaching the microphone at each instant, on every channel, in place of what
    /// <see cref="Feed"/> gave: the same for every stream opened on it, whichever thread opens it.
    /// </summary>
    public Func<Instant, float>? Sound { get; set; }

    /// <summary>The latest stream opened on it, or null.</summary>
    public StandInStream? Stream { get; internal set; }

    /// <summary>Every stream opened on it, in order.</summary>
    internal List<StandInStream> Streams { get; } = [];

    /// <summary>Every frame handed to the latest stream, interleaved, frame n at index n × channels.</summary>
    public float[] Handed
    {
        get
        {
            lock (edge.Gate)
            {
                return Stream?.HandedSamples.ToArray() ?? [];
            }
        }
    }

    /// <summary>Every frame handed to every stream opened on it, interleaved, stream after stream.</summary>
    public float[] HandedToEveryStream
    {
        get
        {
            lock (edge.Gate)
            {
                return Streams.SelectMany(stream => stream.HandedSamples).ToArray();
            }
        }
    }

    /// <summary>How many of the handed frames have begun to play.</summary>
    public long PlayedFrames => Stream?.PlayedFrames ?? 0;

    public int FramesHanded => Handed.Length / Format.Channels;

    /// <summary>The instant frame <paramref name="frame"/> of the latest stream was captured or began to play.</summary>
    public Instant InstantOfFrame(long frame) => Stream!.StartedAt.PlusFrames(frame, Format.SampleRate);

    /// <summary>Sound reaching the microphone from the next frame it has not yet begun to capture; returns that frame's instant.</summary>
    public Instant Feed(float[] interleaved)
    {
        lock (edge.Gate)
        {
            var stream = Stream is { IsRunning: true } running ? running : throw new InvalidOperationException("No running capture stream.");
            return stream.Feed(interleaved);
        }
    }

    /// <summary>The endpoint goes (unplugged, disabled): its stream fails and Windows reports the change (S7).</summary>
    public void Remove()
    {
        lock (edge.Gate)
        {
            IsActive = false;
            Stream?.Fail();
        }

        edge.RaiseEndpointsChanged();
    }

    /// <summary>The endpoint comes back.</summary>
    public void Return()
    {
        lock (edge.Gate)
        {
            IsActive = true;
        }

        edge.RaiseEndpointsChanged();
    }

    /// <summary>Changes Windows' listed name, with notification delayed when the check needs to drive its delivery.</summary>
    public void Rename(string name, bool notify = true)
    {
        lock (edge.Gate)
        {
            Endpoint = Endpoint with { Name = name };
        }

        if (notify)
        {
            edge.RaiseEndpointsChanged();
        }
    }

    /// <summary>Its stream fails while Windows still lists the endpoint active.</summary>
    public void FailStream()
    {
        lock (edge.Gate)
        {
            Stream?.Fail();
        }
    }
}

/// <summary>One stream of the stand-in edge.</summary>
public sealed class StandInStream : IEdgeStream
{
    private readonly StandInAudioEdge edge;
    private readonly StandInEndpoint endpoint;
    private readonly List<float> air = [];
    private long delivered;
    private long reportedPlayed = -1;
    private bool started;
    private bool ended;

    internal StandInStream(StandInAudioEdge edge, StandInEndpoint endpoint, ICaptureTarget? target, IRenderSource? source)
    {
        this.edge = edge;
        this.endpoint = endpoint;
        Target = target;
        Source = source;
        Format = endpoint.Format;
    }

    public AudioFormat Format { get; }

    public ICaptureTarget? Target { get; }

    public IRenderSource? Source { get; }

    public Instant StartedAt { get; private set; }

    public bool IsRunning => started && !ended;

    public bool IsDisposed { get; private set; }

    public List<float> HandedSamples { get; } = [];

    public long PlayedFrames => reportedPlayed + 1;

    public void Start()
    {
        lock (edge.Gate)
        {
            if (started || ended)
            {
                throw new InvalidOperationException("Started twice, or after it ended.");
            }

            // As WASAPI fails a stream whose endpoint went after it was opened (S7).
            if (!endpoint.IsActive)
            {
                throw new AudioEdgeException($"{endpoint.Endpoint.Id} went before its stream started.");
            }

            if (endpoint.RefusesToStart)
            {
                throw new AudioEdgeException($"Windows refused to start {endpoint.Endpoint.Id}.");
            }

            started = true;
            StartedAt = edge.Clock.Now;
            edge.Started(this);
            if (Source is not null)
            {
                FillAhead(0);
            }
        }
    }

    public void Dispose()
    {
        lock (edge.Gate)
        {
            IsDisposed = true;
            End();
        }
    }

    internal Instant Feed(float[] interleaved)
    {
        var next = Math.Max(delivered + (air.Count / Format.Channels), ElapsedFrames());
        while (delivered + (air.Count / Format.Channels) < next)
        {
            air.AddRange(new float[Format.Channels]);
        }

        air.AddRange(interleaved);
        return StartedAt.PlusFrames(next, Format.SampleRate);
    }

    internal void Fail()
    {
        if (!IsRunning)
        {
            return;
        }

        End();
        if (Target is not null)
        {
            Target.Failed();
        }
        else
        {
            Source!.Failed();
        }
    }

    internal void Step()
    {
        if (!IsRunning)
        {
            return;
        }

        if (Target is not null)
        {
            // Only whole periods are delivered, each once all of it has been captured.
            var periodFrames = Format.SampleRate * StandInAudioEdge.Period.Ticks / TimeSpan.TicksPerSecond;
            var due = ElapsedFrames() / periodFrames * periodFrames;
            if (due > delivered)
            {
                var count = (int)(due - delivered) * Format.Channels;
                var block = new float[count];
                var fromAir = Math.Min(count, air.Count);
                air.CopyTo(0, block, 0, fromAir);
                air.RemoveRange(0, fromAir);
                if (endpoint.Sound is { } sound)
                {
                    for (var index = 0; index < count; index++)
                    {
                        block[index] = sound(StartedAt.PlusFrames(delivered + (index / Format.Channels), Format.SampleRate));
                    }
                }

                var first = StartedAt.PlusFrames(delivered, Format.SampleRate);
                delivered = due;
                Target.Captured(block, first);
            }

            return;
        }

        var playing = ElapsedFrames();
        if (playing > reportedPlayed && playing < HandedSamples.Count / Format.Channels)
        {
            reportedPlayed = playing;
            Source!.Played(playing, StartedAt.PlusFrames(playing, Format.SampleRate));
        }

        if (IsRunning)
        {
            FillAhead(playing);
        }
    }

    /// <summary>The frame whose capture or play begins at or just before now.</summary>
    private long ElapsedFrames() => (edge.Clock.Now - StartedAt).Ticks * Format.SampleRate / TimeSpan.TicksPerSecond;

    private void FillAhead(long playing)
    {
        var aheadFrames = Format.SampleRate * endpoint.RenderAhead.Ticks / TimeSpan.TicksPerSecond;
        var firstFrame = HandedSamples.Count / Format.Channels;
        var wanted = playing + aheadFrames - firstFrame;
        if (wanted <= 0)
        {
            return;
        }

        var buffer = new float[wanted * Format.Channels];
        var now = edge.Clock.Now;
        var firstFrameAt = StartedAt.PlusFrames(firstFrame, Format.SampleRate);
        Source!.Fill(buffer, RenderTiming.Judged(now, firstFrameAt));
        HandedSamples.AddRange(buffer);
    }

    private void End()
    {
        if (!ended)
        {
            ended = true;
            edge.Ended(this);
        }
    }
}

/// <summary>One running process in <see cref="StandInAudioEdge"/>, with optional process-loopback audio feeding.</summary>
public sealed class StandInProcess(RunningProcess info, AudioFormat format)
{
    public RunningProcess Info { get; set; } = info;

    public AudioFormat Format { get; } = format;

    public bool RefusesToOpen { get; set; }

    public StandInEndpoint? LoopbackEndpoint { get; internal set; }

    public List<StandInStream> Streams { get; } = [];

    public StandInStream? LatestStream => Streams.LastOrDefault();

    public Instant Feed(float[] interleaved) =>
        (LoopbackEndpoint ?? throw new InvalidOperationException("No loopback stream opened on this process.")).Feed(interleaved);

    public void FailStream() => LoopbackEndpoint?.FailStream();
}
