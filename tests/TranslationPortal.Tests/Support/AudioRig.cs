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
    public AudioRig(AudioFormat? cable = null, bool withCable = true)
    {
        Edge = new StandInAudioEdge(Clock);
        Cable = withCable ? Edge.AddVirtualCable(cable) : null;
        Router = AudioRouter.Start(Edge, this);
    }

    public StandInClock Clock { get; } = new();

    public StandInAudioEdge Edge { get; }

    public StandInEndpoint? Cable { get; }

    public AudioRouter Router { get; }

    /// <summary>Everything Audio handed the listener, in order, each with the clock's instant when it arrived.</summary>
    public List<(object Event, Instant ArrivedAt)> Events { get; } = [];

    public List<CapturedBlock> Blocks { get; } = [];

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

    public void MicrophoneCaptured(CapturedBlock block)
    {
        Blocks.Add(block);
        Events.Add((block, Clock.Now));
        if (ConfirmEachBlock)
        {
            Router.ConfirmMicrophoneGainThrough(block.Last);
        }
    }

    public void PresenceChanged(PresenceReport report) => Events.Add((report, Clock.Now));

    public void ClipStarted(long clipId, Instant at) => Events.Add((new ClipEvent(clipId, at, null), Clock.Now));

    public void ClipEnded(long clipId, ClipEnd end) => Events.Add((new ClipEvent(clipId, null, end), Clock.Now));

    /// <summary>The clock's instant when the listener heard of this clip event.</summary>
    public Instant ArrivalOf(ClipEvent clipEvent) => Events.Single(entry => Equals(entry.Event, clipEvent)).ArrivedAt;
}

/// <summary>A clip's start (with its instant) or its end (with how it ended).</summary>
public sealed record ClipEvent(long ClipId, Instant? StartedAt, ClipEnd? End);
