using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

/// <summary>One open call-app capture lease and its active root loopback streams.</summary>
internal sealed class CallAppSession(CallAppChoice choice, long streamNumber, Instant startedAt)
{
    public CallAppChoice Choice { get; } = choice;

    public long StreamNumber { get; } = streamNumber;

    public CallAppMix Mix { get; } = new(streamNumber, startedAt);

    public Dictionary<ProcessIdentity, CallAppRootLink> Roots { get; } = new();

    /// <summary>True only once every initial root stream has started successfully.</summary>
    public bool Active { get; set; }

    public bool Ended { get; set; }
}

/// <summary>One root process-loopback stream attached to a <see cref="CallAppSession"/>.</summary>
internal sealed class CallAppRootLink(
    CallAppSession session,
    ProcessIdentity process,
    Action<CallAppRootLink, ReadOnlySpan<float>, Instant> onCaptured,
    Action<CallAppRootLink> onFailed) : ICaptureTarget
{
    public CallAppSession Session { get; } = session;

    public ProcessIdentity Process { get; } = process;

    public IEdgeStream? Stream { get; set; }

    public bool Failed { get; set; }

    public void Captured(ReadOnlySpan<float> frames, Instant firstFrame) => onCaptured(this, frames, firstFrame);

    void ICaptureTarget.Failed() => onFailed(this);
}
