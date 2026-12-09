using TranslationPortal.Clock;

namespace TranslationPortal.Audio.Edge;

/// <summary>Whether an endpoint records (a microphone, VB-CABLE's recording side) or plays.</summary>
public enum EndpointFlow
{
    Capture,
    Render,
}

/// <summary>Which side of VB-CABLE an endpoint is, if either (P1, S2).</summary>
public enum VirtualCableSide
{
    None,

    /// <summary>The playback endpoint the virtual microphone plays to.</summary>
    Playback,

    /// <summary>The recording endpoint a call app lists as the virtual microphone.</summary>
    Recording,
}

/// <summary>An audio endpoint Windows lists as active. Recognising VB-CABLE's two endpoints is the edge's.</summary>
public sealed record AudioEndpoint(string Id, string Name, EndpointFlow Flow, VirtualCableSide CableSide = VirtualCableSide.None);

/// <summary>A stream's shared-mode format: interleaved 32-bit float frames of <see cref="Channels"/> samples.</summary>
public readonly record struct AudioFormat(int SampleRate, int Channels)
{
    public static AudioFormat Mono16k { get; } = new(16_000, 1);
}

/// <summary>Windows refused to open or start a stream.</summary>
public sealed class AudioEdgeException(string message) : Exception(message);

/// <summary>A running process identified by both PID and creation time so a recycled PID never matches an earlier process.</summary>
public readonly record struct ProcessIdentity(int ProcessId, long CreatedAtTicks);

/// <summary>
/// One running process from Windows' process snapshot, with its creation time, executable path, version-info names, and
/// whether its ancestry could be determined.
/// </summary>
public sealed record RunningProcess(
    int ProcessId,
    int ParentProcessId,
    long? CreatedAtTicks,
    string? ExecutablePath,
    string ProductName,
    string CompanyName,
    bool AncestryKnown = true);

/// <summary>
/// One audio session Windows keeps on a recording endpoint: the process it belongs to, whether it is recording now
/// (active), whether it is Windows' system-sounds session, and the name the session gives itself, if any.
/// </summary>
public sealed record CaptureSession(int ProcessId, bool Active, bool SystemSounds, string? DisplayName);

/// <summary>
/// The Windows edge of Audio: the only code that opens a Windows audio object (R2), WASAPI in shared mode. Everything
/// above it is Audio's and runs on stand-ins in the checks (R8). The edge may call back on its own threads; it never
/// calls a target or source before <see cref="IEdgeStream.Start"/> or after the stream is disposed. Every instant it
/// reports is read from the clock it was handed (R7).
/// </summary>
public interface IAudioEdge
{
    /// <summary>The shared monotonic clock this edge stamps packets with (R7).</summary>
    IClock Clock { get; }

    /// <summary>TranslationPortal's own process identifier, for self and ancestor exclusion.</summary>
    int CurrentProcessId { get; }

    /// <summary>The endpoints Windows lists as active now, of both flows.</summary>
    IReadOnlyList<AudioEndpoint> ActiveEndpoints();

    /// <summary>
    /// The identifier of the active endpoint of this flow that Windows names as its default for sound other than
    /// communications (the console role), or null while it names none. Only the identifier: Audio opens it by that
    /// identifier like any other endpoint, never through the role (S14).
    /// </summary>
    string? DefaultEndpointId(EndpointFlow flow);

    /// <summary>
    /// Raised whenever an endpoint is added, removed, enabled, disabled, or renamed (S7), or Windows' console-role default
    /// of either flow changes, on a thread from which Audio may open and close streams. Audio reads
    /// <see cref="ActiveEndpoints"/> and <see cref="DefaultEndpointId"/> again when it fires.
    /// </summary>
    event Action EndpointsChanged;

    /// <summary>
    /// Raised when the edge observes a running-process change (stand-in pushes changes here; Windows also polls on
    /// <see cref="Clock"/>).
    /// </summary>
    event Action? ProcessesChanged;

    /// <summary>Snapshot of running processes, or null when Windows cannot supply one.</summary>
    IReadOnlyList<RunningProcess>? RunningProcesses();

    /// <summary>
    /// The audio sessions Windows keeps on the active recording endpoint with this identifier, or null when it cannot list
    /// them (the endpoint went, or it lists no sessions). Asks Windows' audio system only, never a program's settings
    /// (N1), and changes nothing (R2).
    /// </summary>
    IReadOnlyList<CaptureSession>? CaptureSessions(string endpointId);

    /// <summary>Opens a capture stream on the endpoint with this identifier, not yet started; throws <see cref="AudioEdgeException"/>.</summary>
    IEdgeStream OpenCapture(string endpointId, ICaptureTarget target);

    /// <summary>
    /// Opens a render stream on the endpoint with this identifier, not yet started; throws <see cref="AudioEdgeException"/>.
    /// The stream is opened on the identifier, never through a communications role, and opts out of ducking (S14).
    /// </summary>
    IEdgeStream OpenRender(string endpointId, IRenderSource source);

    /// <summary>
    /// Opens a process-loopback capture in include-tree mode for <paramref name="process"/> (S1), verifying its
    /// identity against PID reuse, not yet started; throws <see cref="AudioEdgeException"/>. Never uses communications
    /// activation (S14) or alters any program's volume or mute (R2).
    /// </summary>
    IEdgeStream OpenProcessLoopback(ProcessIdentity process, ICaptureTarget target);
}

/// <summary>An open stream. Disposing it stops and releases it; no call reaches its target or source afterwards.</summary>
public interface IEdgeStream : IDisposable
{
    AudioFormat Format { get; }

    /// <summary>Starts the stream; throws <see cref="AudioEdgeException"/>. A render stream asks its source to fill its buffer first.</summary>
    void Start();
}

/// <summary>What a capture stream delivers to.</summary>
public interface ICaptureTarget
{
    /// <summary>
    /// Frames captured, in the stream's format, after their last frame was captured. Frames are contiguous for the
    /// life of the stream and frame n was captured at the first block's instant plus n frames: the edge keeps that true,
    /// filling a gap Windows reports with silence and correcting for the device clock's drift from the clock it was
    /// handed. <paramref name="firstFrame"/> is the instant this block's first frame was captured.
    /// </summary>
    void Captured(ReadOnlySpan<float> frames, Instant firstFrame);

    /// <summary>The stream failed, as when its endpoint went (S7); nothing more arrives from it.</summary>
    void Failed();
}

/// <summary>
/// The shared clock at fill, and the instant the fill's first frame would begin to play as judged from the endpoint's
/// readings taken last before the fill, or null when they cannot tell. Windows can still start it later than judged:
/// shared-mode WASAPI takes no deadline with the frames (G27, Composition Audio, a clip).
/// </summary>
public readonly record struct RenderTiming(Instant Now, Instant? FirstFrameAt)
{
    /// <summary>The timing for a fill whose first frame the readings put at <paramref name="firstFrameAt"/>; an instant already past tells nothing.</summary>
    public static RenderTiming Judged(Instant now, Instant? firstFrameAt) => new(now, firstFrameAt >= now ? firstFrameAt : null);
}

/// <summary>What a render stream plays from.</summary>
public interface IRenderSource
{
    /// <summary>
    /// Fill <paramref name="frames"/>, in the stream's format, with the next frames to play. What is written here is
    /// handed to Windows and plays out within the device's own delay; nothing recalls it.
    /// </summary>
    void Fill(Span<float> frames, RenderTiming timing);

    /// <summary>
    /// Frame <paramref name="frame"/> of the stream (counting every frame ever filled, from 0) began to play at
    /// <paramref name="at"/>, and every frame before it had. Reported after the fact, with frame never decreasing.
    /// </summary>
    void Played(long frame, Instant at);

    /// <summary>The stream failed, as when its endpoint went (S7); nothing more is filled or played.</summary>
    void Failed();
}
