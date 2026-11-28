using System.Collections.Immutable;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Audio over the edge stand-in and the stand-in clock, with a listener recording what Audio hands its caller in order.
/// A check plays Directions: it chooses the microphone, sets and confirms gains, plays and stops clips.
/// </summary>
public sealed class AudioRig : IAudioListener
{
    private int hearing;

    public AudioRig(AudioFormat? cable = null, bool withCable = true, TimeSpan? cableRenderAhead = null)
    {
        Edge = new StandInAudioEdge(Clock);
        Cable = withCable ? Edge.AddVirtualCable(cable, renderAhead: cableRenderAhead) : null;
        Router = AudioRouter.Start(Edge, this);
    }

    public StandInClock Clock { get; } = new();

    public StandInAudioEdge Edge { get; }

    public StandInEndpoint? Cable { get; }

    public AudioRouter Router { get; }

    /// <summary>Everything Audio handed the listener, in order, each with the clock's instant when it arrived.</summary>
    public List<(object Event, Instant ArrivedAt)> Events { get; } = [];

    public List<CapturedBlock> Blocks { get; } = [];

    public List<CapturedBlock> CallAppBlocks { get; } = [];

    public List<(CallAppPresenceReport Report, long? Stream)> CallAppPresence { get; } = [];

    public List<ImmutableArray<CallAppChoice>> CallAppOptions { get; } = [];

    public List<(CallAppChoice Stored, string NewPath)> CallAppRelocations { get; } = [];

    public List<(CallAppChoice Choice, long Stream)> CallAppCaptureLosses { get; } = [];

    /// <summary>While true, the gain is confirmed through each block's last instant as it arrives, as Directions does.</summary>
    public bool ConfirmEachBlock { get; set; }

    public IEnumerable<PresenceReport> Presence => Events.Select(entry => entry.Event).OfType<PresenceReport>();

    public IEnumerable<ClipEvent> ClipEvents => Events.Select(entry => entry.Event).OfType<ClipEvent>();

    /// <summary>The microphone's capture, while the rig holds it open.</summary>
    public IDisposable? Capture { get; private set; }

    /// <summary>Adds a microphone and chooses it, by default opening its capture, as Directions keeps it open.</summary>
    public StandInEndpoint ChooseMicrophone(AudioFormat? format = null, string id = "mic-1", string name = "Headset Microphone", bool openCapture = true)
    {
        var microphone = Edge.AddMicrophone(id, name, format);
        Router.ChooseMicrophone(new DeviceChoice(id, name));
        if (openCapture)
        {
            Capture ??= Router.OpenMicrophoneCapture();
        }

        return microphone;
    }

    /// <summary>Adds headphones, a playback endpoint that is not VB-CABLE's, by default in mono 48 kHz, and chooses them.</summary>
    public StandInEndpoint ChooseHeadphones(string id = "headphones-1", string name = "Headphones (USB Audio)", AudioFormat? format = null, TimeSpan? renderAhead = null)
    {
        var headphones = Edge.AddHeadphones(id, name, format ?? StandInAudioEdge.Mono48k, renderAhead);
        Router.ChooseHeadphones(new DeviceChoice(id, name));
        return headphones;
    }

    /// <summary>
    /// The check's own answer to each thing Audio reported, run once it is recorded, on whichever thread reported it, as
    /// a listener calling back into Audio from a report would.
    /// </summary>
    public Action<object>? Answer { get; set; }

    /// <summary>Whether two calls to the listener were ever in progress at once.</summary>
    public bool HeardTwoAtOnce { get; private set; }

    public void MicrophoneCaptured(CapturedBlock block) => Hear(block, () =>
    {
        Blocks.Add(block);
        if (ConfirmEachBlock)
        {
            Router.ConfirmMicrophoneGainThrough(block.Last);
        }
    });

    public void MicrophoneLevelMeasured(MicrophoneReading reading) => Hear(reading);

    public void PresenceChanged(PresenceReport report, long? microphoneStream) => Hear(report);

    public AudioDeviceOptions? DeviceOptions { get; private set; }

    public void DeviceOptionsChanged(AudioDeviceOptions options) => DeviceOptions = options;

    /// <summary>Each listing of VB-CABLE Audio reported, in order; kept apart from <see cref="Events"/>.</summary>
    public List<VirtualCableListing> Listings { get; } = [];

    public void VirtualCableListed(VirtualCableListing listing)
    {
        lock (Listings)
        {
            Listings.Add(listing);
        }
    }

    public void ClipStarted(long clipId, Instant at) => Hear(new ClipEvent(clipId, at, null));

    public void ClipEnded(long clipId, ClipEnd end) => Hear(new ClipEvent(clipId, null, end));

    public void CallAppCaptured(CapturedBlock block) => Hear(block, () => CallAppBlocks.Add(block));

    public void CallAppPresenceChanged(CallAppPresenceReport report, long? callAppStream = null) =>
        Hear((report, callAppStream), () => CallAppPresence.Add((report, callAppStream)));

    public void CallAppOptionsChanged(ImmutableArray<CallAppChoice> options) =>
        CallAppOptions.Add(options);

    public void CallAppRelocationSuggested(CallAppChoice stored, string newPath) =>
        Hear((stored, newPath), () => CallAppRelocations.Add((stored, newPath)));

    public void CallAppCaptureLost(CallAppChoice choice, long stream) =>
        Hear((choice, stream), () => CallAppCaptureLosses.Add((choice, stream)));

    /// <summary>The clock's instant when the listener heard of this clip event.</summary>
    public Instant ArrivalOf(ClipEvent clipEvent) => Events.Single(entry => Equals(entry.Event, clipEvent)).ArrivedAt;

    private void Hear(object heard, Action? also = null)
    {
        try
        {
            if (Interlocked.Increment(ref hearing) > 1)
            {
                HeardTwoAtOnce = true;
            }

            Events.Add((heard, Clock.Now));
            also?.Invoke();
            Answer?.Invoke(heard);
        }
        finally
        {
            Interlocked.Decrement(ref hearing);
        }
    }
}

/// <summary>A clip's start (with its instant) or its end (with how it ended).</summary>
public sealed record ClipEvent(long ClipId, Instant? StartedAt, ClipEnd? End);
