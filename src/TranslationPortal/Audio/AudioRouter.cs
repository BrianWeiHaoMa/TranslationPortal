using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

/// <summary>
/// The Audio part above its Windows edge: the chosen microphone's captured sound, the virtual microphone with its two
/// inputs (the microphone through one gain, and one clip at a time), the chosen headphones (the partial
/// <c>AudioRouterHeadphones.cs</c>), and the presence of each (Composition Audio). Its caller (Directions) calls it from one thread; the edge calls it
/// from its own. Whatever it reports reaches the listener in the order it happened, never while a lock is held.
/// </summary>
public sealed partial class AudioRouter
{
    private readonly IAudioEdge edge;
    private readonly ListenerOutbox outbox;

    // Opening and closing streams is serialized by deviceGate and never done under stateGate, which the edge's
    // callbacks take: an edge waiting in Dispose for a callback in progress then cannot deadlock against it.
    private readonly object deviceGate = new();
    private readonly object stateGate = new();
    private readonly MicrophoneGain gain = new();
    private RenderLink? cable;
    private bool? cableReported;
    private DeviceChoice? chosen;
    private CaptureLink? microphone;
    private PresenceReport? microphoneReported;
    private long? microphoneStreamReported;
    private bool captureOpen;

    private AudioRouter(IAudioEdge edge, IAudioListener listener)
    {
        this.edge = edge;
        outbox = new ListenerOutbox(listener);
    }

    /// <summary>Starts Audio over its edge: opens the virtual microphone if VB-CABLE is there, and reports its presence at once.</summary>
    public static AudioRouter Start(IAudioEdge edge, IAudioListener listener)
    {
        var router = new AudioRouter(edge, listener);
        edge.EndpointsChanged += router.EndpointsChanged;
        lock (router.deviceGate)
        {
            router.Reconcile();
        }

        router.StartCallAppTracking();
        router.outbox.Drain();
        return router;
    }

    /// <summary>
    /// The microphone the user chose, from each settings document; null when none is. Audio answers with its presence,
    /// opens it while capture is open, and reports every change of it until another is chosen.
    /// </summary>
    public void ChooseMicrophone(DeviceChoice? choice)
    {
        lock (deviceGate)
        {
            lock (stateGate)
            {
                if (choice != chosen)
                {
                    chosen = choice;
                    microphoneReported = null;
                }
            }

            ReconcileMicrophoneNow(answer: true);
        }

        outbox.Drain();
    }

    /// <summary>
    /// While the result is not disposed, the microphone's stream is open and its blocks and measured levels reach the
    /// listener; disposing it closes the stream.
    /// </summary>
    public IDisposable OpenMicrophoneCapture()
    {
        lock (stateGate)
        {
            if (captureOpen)
            {
                throw new InvalidOperationException("The microphone's capture is already open.");
            }

            captureOpen = true;
        }

        lock (deviceGate)
        {
            ReconcileMicrophoneNow();
        }

        outbox.Drain();
        return new CaptureOpen(this);
    }

    /// <summary>
    /// Sets the microphone's gain on the virtual microphone, from 0 to 1, from <paramref name="from"/>: every sample
    /// captured at or after it takes this gain until a later one, and what was set from that instant or later is
    /// replaced. At 0, no microphone sample not yet handed to the endpoint is ever handed.
    /// </summary>
    public void SetMicrophoneGain(double level, Instant from)
    {
        CheckGain(level, nameof(level));
        lock (stateGate)
        {
            gain.Set(level, from);
            if (level == 0)
            {
                cable?.Mix?.DropWaitingMicrophone();
            }
        }
    }

    /// <summary>The gain is settled through <paramref name="through"/>: samples captured up to it may be handed out.</summary>
    public void ConfirmMicrophoneGainThrough(Instant through)
    {
        lock (stateGate)
        {
            gain.Confirm(through);
        }
    }

    /// <summary>
    /// Plays one clip on the virtual microphone beside the microphone. Refused while another has not ended. With no
    /// virtual microphone running it ends lost at once. A monitor identifier pairs a headphone copy with this clip.
    /// A clip with a latest start waits for a render slot at or before that instant, or ends expired.
    /// </summary>
    public void Play(Clip clip, long? monitorId = null)
    {
        CheckClip(clip);
        if (monitorId == clip.Id)
        {
            throw new ArgumentException("The monitor copy needs its own clip identifier.", nameof(monitorId));
        }

        var snapshot = SnapshotClip(clip);
        lock (stateGate)
        {
            CheckOutgoingClipSlot(snapshot.Id, monitorId);
            if (cable is not { Failed: false, Mix: { } mix })
            {
                outbox.Post(listener => listener.ClipEnded(snapshot.Id, ClipEnd.LostWithEndpoint));
                if (monitorId is { } lost)
                {
                    outbox.Post(listener => listener.ClipEnded(lost, ClipEnd.LostWithEndpoint));
                }
            }
            else
            {
                var notices = new List<Action<IAudioListener>>();
                mix.Play(snapshot, notices);
                if (monitorId is { } id)
                {
                    if (mix.PlayingClip is { } source)
                    {
                        TakeMonitorCopy(id, snapshot, source, mix.Format.SampleRate);
                    }
                    else
                    {
                        notices.Add(listener => listener.ClipEnded(id, ClipEnd.PlayedWhole));
                    }
                }

                outbox.PostAll(notices);
            }
        }

        outbox.Drain();
    }

    /// <summary>Hands the endpoint nothing more of the clip; one already ended, or another, is left alone.</summary>
    public void Stop(long clipId)
    {
        lock (stateGate)
        {
            var notices = new List<Action<IAudioListener>>();
            cable?.Mix?.Stop(clipId, notices);
            EndMonitorCopies(notices);
            outbox.PostAll(notices);
        }

        outbox.Drain();
    }

    private static void CheckClip(Clip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(clip.Samples);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clip.SampleRate, nameof(clip));
        CheckGain(clip.Gain, nameof(clip));
    }

    private static void CheckGain(double level, string name)
    {
        if (!(level >= 0 && level <= 1))
        {
            throw new ArgumentOutOfRangeException(name, level, "A gain is from 0 to 1.");
        }
    }

    private static Clip SnapshotClip(Clip clip) =>
        clip.Samples.Length == 0 ? clip : clip with { Samples = (float[])clip.Samples.Clone() };

    private void CheckOutgoingClipSlot(long clipId, long? monitorId)
    {
        if (cable?.Mix?.HasClip == true)
        {
            throw new InvalidOperationException("A clip is playing; one clip at a time.");
        }

        RefuseClipIdInUse(clipId);
        if (monitorId is { } id)
        {
            RefuseClipIdInUse(id);
        }
    }

    private void EndpointsChanged()
    {
        lock (deviceGate)
        {
            Reconcile();
        }

        outbox.Drain();
    }

    /// <summary>
    /// Brings every device's streams in line with what Windows lists and reports presence: a stream that failed, or whose
    /// endpoint went or is no longer the one meant, is closed, and the endpoint meant now is opened. Under deviceGate.
    /// </summary>
    private void Reconcile()
    {
        if (IsShutDown())
        {
            return;
        }

        var active = edge.ActiveEndpoints();
        var devices = SnapshotDevices(active);
        ReconcileCable(active, fromRetryWake: false);

        DeviceChoice? choice;
        lock (stateGate)
        {
            choice = chosen;
        }

        ReconcileMicrophone(devices, choice, answer: false);
        ReconcileHeadphones(devices, answer: false);
        ReportDeviceOptions(devices);
    }

    private RenderLink? CurrentCable()
    {
        lock (stateGate)
        {
            return cable;
        }
    }

    private CaptureLink? CurrentMicrophone()
    {
        lock (stateGate)
        {
            return microphone;
        }
    }

    private void OpenCable(string endpointId)
    {
        var link = new RenderLink(this, endpointId);
        if (Open(() => edge.OpenRender(endpointId, link)) is not { } stream)
        {
            return;
        }

        lock (stateGate)
        {
            link.Stream = stream;
            link.Mix = new VirtualMicrophoneMix(stream.Format, gain);
            cable = link;
        }

        StartOrClose(link);
        lock (stateGate)
        {
            link.Running = !link.Failed;
        }
    }

    private static IEdgeStream? Open(Func<IEdgeStream> open)
    {
        try
        {
            return open();
        }
        catch (AudioEdgeException)
        {
            return null;
        }
    }

    /// <summary>Starts a stream already current; one Windows refuses to start fails like any other, and is closed.</summary>
    private void StartOrClose(Link link)
    {
        try
        {
            link.Stream!.Start();
        }
        catch (AudioEdgeException)
        {
            StreamFailed(link);
            link.Stream!.Dispose();
        }
    }

    private void ReportCable(bool present)
    {
        if (cableReported != present)
        {
            cableReported = present;
            outbox.Post(listener => listener.PresenceChanged(new PresenceReport(AudioDevice.VirtualMicrophone, null, present)));
        }
    }

    private void Captured(CaptureLink link, ReadOnlySpan<float> frames, Instant firstFrame)
    {
        lock (stateGate)
        {
            if (link != microphone || link.Failed)
            {
                return;
            }

            // A stream can deliver its first packet during Start, before reconciliation reports its presence.
            link.Started = true;
            if (microphoneStreamReported != link.StreamNumber)
            {
                ReportMicrophone(answer: true);
            }

            var format = link.Stream!.Format;
            link.Capture ??= new MicrophoneCapture(format, firstFrame);
            link.Anchor ??= firstFrame;
            var instant = link.Anchor.Value.PlusFrames(link.Frames, format.SampleRate);
            link.Frames += frames.Length / format.Channels;
            foreach (var block in link.Capture.Take(frames))
            {
                if (captureOpen)
                {
                    var captured = block with { MicrophoneStream = link.StreamNumber };
                    outbox.Post(listener => listener.MicrophoneCaptured(captured));
                }
            }

            if (captureOpen)
            {
                ReportMicrophoneLevel(link, format, frames, instant);
            }

            if (cable is { Failed: false, Mix: { } mix })
            {
                mix.TakeMicrophone(link, format, frames, instant);
            }
        }

        outbox.Drain();
    }

    private void Fill(RenderLink link, Span<float> frames, RenderTiming timing)
    {
        lock (stateGate)
        {
            if (link != cable || link.Failed || link.Mix is not { } mix)
            {
                frames.Clear();
                return;
            }

            var notices = new List<Action<IAudioListener>>();
            mix.Fill(frames, timing, notices);
            if (notices.Count == 0)
            {
                return;
            }

            EndMonitorCopies(notices);
            outbox.PostAll(notices);
        }

        outbox.Drain();
    }

    private void Played(RenderLink link, long frame, Instant at)
    {
        lock (stateGate)
        {
            if (link != cable || link.Failed)
            {
                return;
            }

            var notices = new List<Action<IAudioListener>>();
            link.Mix?.Played(frame, at, notices);
            EndMonitorCopies(notices);
            outbox.PostAll(notices);
        }

        outbox.Drain();
    }

    /// <summary>A stream failed (S7): its device is missing until Windows lists it again and a new stream runs.</summary>
    private void StreamFailed(Link link)
    {
        RetrySlot? retrySlot = null;
        lock (stateGate)
        {
            if (link.Failed)
            {
                return;
            }

            link.Failed = true;
            if (link == cable)
            {
                var notices = new List<Action<IAudioListener>>();
                cable.Mix?.Lose(notices);
                EndMonitorCopies(notices);
                outbox.PostAll(notices);
                ReportCable(false);
                if (cable.Running && !shutDown)
                {
                    retrySlot = cableRetry;
                }
            }
            else if (link == microphone)
            {
                failedMicrophoneId = link.EndpointId;
                ReportMicrophone(answer: false);
            }
            else if (link == headphones)
            {
                if (headphones.Running && !shutDown)
                {
                    retrySlot = headphonesRetry;
                }

                HeadphonesFailed();
            }
        }

        if (retrySlot is not null)
        {
            ScheduleRetryAfterFailure(retrySlot, link);
        }

        outbox.Drain();
    }

    private abstract class Link(AudioRouter router, string endpointId)
    {
        public AudioRouter Router { get; } = router;

        public string EndpointId { get; } = endpointId;

        public IEdgeStream? Stream { get; set; }

        public bool Failed { get; set; }

        public void Failure() => Router.StreamFailed(this);
    }

    private sealed class RenderLink(AudioRouter router, string endpointId) : Link(router, endpointId), IRenderSource
    {
        public VirtualMicrophoneMix? Mix { get; set; }

        /// <summary>Its stream started; set once, under stateGate.</summary>
        public bool Running { get; set; }

        public void Fill(Span<float> frames, RenderTiming timing) => Router.Fill(this, frames, timing);

        public void Played(long frame, Instant at) => Router.Played(this, frame, at);

        void IRenderSource.Failed() => Failure();
    }

    private sealed class CaptureLink(AudioRouter router, string endpointId, long streamNumber) : Link(router, endpointId), ICaptureTarget
    {
        public long StreamNumber { get; } = streamNumber;

        // Set once Start returned or a packet arrived: only then does the stream count as running.
        public bool Started { get; set; }

        public MicrophoneCapture? Capture { get; set; }

        public Instant? Anchor { get; set; }

        public long Frames { get; set; }

        public void Captured(ReadOnlySpan<float> frames, Instant firstFrame) => Router.Captured(this, frames, firstFrame);

        void ICaptureTarget.Failed() => Failure();
    }

    private sealed class CaptureOpen(AudioRouter router) : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (!disposed)
            {
                disposed = true;
                router.CloseMicrophoneCapture();
            }
        }
    }
}
