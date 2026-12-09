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
            router.Reconcile(answerMicrophone: false);
        }

        router.StartCallAppTracking();
        router.outbox.Drain();
        return router;
    }

    /// <summary>
    /// The microphone the user chose, from each settings document; null when none is. Audio opens it, answers with its
    /// presence, and reports every change of it until another is chosen.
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

            Reconcile(answerMicrophone: true);
        }

        outbox.Drain();
    }

    /// <summary>While the result is not disposed, the microphone's blocks and measured levels reach the listener.</summary>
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

        RenderLink? link;
        lock (stateGate)
        {
            CheckOutgoingClipSlot(clip.Id, monitorId);
            link = cable is { Failed: false, Mix: not null } ? cable : null;
        }

        // Converted outside the lock, so a long clip never holds up the edge's render thread.
        var converted = link is null ? null : Convert(clip, link.Mix!.Format);
        lock (stateGate)
        {
            CheckOutgoingClipSlot(clip.Id, monitorId);
            if (link is null || link != cable || link.Failed)
            {
                outbox.Post(listener => listener.ClipEnded(clip.Id, ClipEnd.LostWithEndpoint));
                if (monitorId is { } lost)
                {
                    outbox.Post(listener => listener.ClipEnded(lost, ClipEnd.LostWithEndpoint));
                }
            }
            else
            {
                var notices = new List<Action<IAudioListener>>();
                var mix = link.Mix!;
                mix.Play(clip.Id, converted!, notices, clip.LatestStart);
                if (monitorId is { } id)
                {
                    if (mix.PlayingClip is { } source)
                    {
                        TakeMonitorCopy(id, clip, source, mix.Format.SampleRate);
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

    private static float[] Convert(Clip clip, AudioFormat format)
    {
        var samples = Resampler.ConvertWhole(clip.Samples, clip.SampleRate, format.SampleRate);
        var level = (float)clip.Gain;
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] *= level;
        }

        return samples;
    }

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
            Reconcile(answerMicrophone: false);
        }

        outbox.Drain();
    }

    /// <summary>
    /// Brings every device's streams in line with what Windows lists and reports presence: a stream that failed, or whose
    /// endpoint went or is no longer the one meant, is closed, and the endpoint meant now is opened. Under deviceGate.
    /// </summary>
    private void Reconcile(bool answerMicrophone, bool answerHeadphones = false)
    {
        if (IsShutDown())
        {
            return;
        }

        var active = edge.ActiveEndpoints();
        var devices = AudioDeviceOptions.From(active, edge.DefaultEndpointId(EndpointFlow.Capture), edge.DefaultEndpointId(EndpointFlow.Render));
        var playback = active.FirstOrDefault(endpoint => endpoint.Flow == EndpointFlow.Render && endpoint.CableSide == VirtualCableSide.Playback);
        var listing = VirtualCableListing.Of(active);

        RenderLink? oldCable = null;
        lock (stateGate)
        {
            if (cable is not null && (cable.Failed || cable.EndpointId != playback?.Id))
            {
                oldCable = cable;
                cable = null;
                var notices = new List<Action<IAudioListener>>();
                oldCable.Mix?.Lose(notices);
                EndMonitorCopies(notices);
                outbox.PostAll(notices);
            }
        }

        oldCable?.Stream?.Dispose();
        if (playback is not null && CurrentCable() is null)
        {
            OpenCable(playback.Id);
        }

        DeviceChoice? choice;
        lock (stateGate)
        {
            ReportListing(listing);
            ReportCable(cable is { Failed: false } && listing.MicrophoneName is not null);
            choice = chosen;
        }

        var meant = devices.Resolve(AudioDevice.Microphone, choice);
        CaptureLink? oldMicrophone = null;
        lock (stateGate)
        {
            if (microphone is not null && (microphone.Failed || microphone.EndpointId != meant?.Id))
            {
                oldMicrophone = microphone;
                microphone = null;
            }
        }

        oldMicrophone?.Stream?.Dispose();
        if (meant is not null && CurrentMicrophone() is null)
        {
            OpenMicrophone(meant.Id);
        }

        if (choice is not null)
        {
            lock (stateGate)
            {
                ReportMicrophone(microphone is { Failed: false }, answerMicrophone);
            }
        }

        ReconcileHeadphones(devices, answerHeadphones);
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
    }

    private void OpenMicrophone(string endpointId)
    {
        var link = new CaptureLink(this, endpointId, ++lastMicrophoneStream);
        if (Open(() => edge.OpenCapture(endpointId, link)) is not { } stream)
        {
            return;
        }

        lock (stateGate)
        {
            link.Stream = stream;
            microphone = link;
        }

        StartOrClose(link);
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

    private void ReportMicrophone(bool present, bool answer)
    {
        var stream = present ? microphone!.StreamNumber : (long?)null;
        ReportDevicePresence(AudioDevice.Microphone, chosen, present ? microphone!.EndpointId : null, answer,
            ref microphoneReported, stream);
        microphoneStreamReported = stream;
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
            if (microphoneStreamReported != link.StreamNumber)
            {
                ReportMicrophone(present: true, answer: true);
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
            }
            else if (link == microphone)
            {
                ReportMicrophone(false, answer: false);
            }
            else if (link == headphones)
            {
                HeadphonesFailed();
            }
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

        public void Fill(Span<float> frames, RenderTiming timing) => Router.Fill(this, frames, timing);

        public void Played(long frame, Instant at) => Router.Played(this, frame, at);

        void IRenderSource.Failed() => Failure();
    }

    private sealed class CaptureLink(AudioRouter router, string endpointId, long streamNumber) : Link(router, endpointId), ICaptureTarget
    {
        public long StreamNumber { get; } = streamNumber;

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
            lock (router.stateGate)
            {
                if (!disposed)
                {
                    disposed = true;
                    router.captureOpen = false;
                }
            }
        }
    }
}
