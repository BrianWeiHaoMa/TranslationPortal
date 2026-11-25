using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Audio;

/// <summary>
/// What Audio hands its caller (Directions), in the order it happened. Calls come on Audio's or the edge's threads, one at
/// a time; the listener queues them onto its own thread and never blocks.
/// </summary>
public interface IAudioListener
{
    /// <summary>A block of the chosen microphone's sound, while the caller keeps the capture open.</summary>
    void MicrophoneCaptured(CapturedBlock block);

    /// <summary>The raw peak from a packet of the microphone's sound, while the caller keeps capture open.</summary>
    void MicrophoneLevelMeasured(MicrophoneReading reading);

    /// <summary>A device's presence. A running capture stream has a unique identifier for its blocks and level reports.</summary>
    void PresenceChanged(PresenceReport report, long? microphoneStream = null);

    /// <summary>The allowed microphone and headphone options, reported whenever the active list changes.</summary>
    void DeviceOptionsChanged(AudioDeviceOptions options);

    /// <summary>What Windows lists of VB-CABLE, from the start and at every change; reported before the presence it explains.</summary>
    void VirtualCableListed(VirtualCableListing listing);

    /// <summary>The clip's first sample began to play at its endpoint, the virtual microphone's or the headphones', at <paramref name="at"/>.</summary>
    void ClipStarted(long clipId, Instant at);

    /// <summary>The clip ended, once, when nothing more of it can play; after its start if it had one.</summary>
    void ClipEnded(long clipId, ClipEnd end);
}

/// <summary>
/// Mono 16 kHz samples of the microphone, the first captured at <see cref="First"/>. While the capture stays open the
/// blocks are contiguous: each block's first instant is the one before it plus its length.
/// </summary>
public sealed record CapturedBlock(float[] Samples, Instant First)
{
    public const int SampleRate = 16_000;

    internal long MicrophoneStream { get; init; }

    /// <summary>The instant the last sample was captured.</summary>
    public Instant Last => First.PlusFrames(Samples.Length - 1, SampleRate);

    /// <summary>The instant just after the last sample: the next block's <see cref="First"/>.</summary>
    public Instant End => First.PlusFrames(Samples.Length, SampleRate);

    /// <summary>Returns the samples captured in the given half-open interval.</summary>
    internal CapturedBlock Slice(Instant start, Instant? end)
    {
        var from = First.FrameAtOrAfter(start, SampleRate, Samples.Length);
        var to = end is { } limit ? First.FrameAtOrAfter(limit, SampleRate, Samples.Length) : Samples.Length;
        return from == 0 && to == Samples.Length
            ? this
            : new CapturedBlock(Samples[from..to], First.PlusFrames(from, SampleRate)) { MicrophoneStream = MicrophoneStream };
    }
}

public enum AudioDevice
{
    Microphone,
    VirtualMicrophone,
    Headphones,
}

/// <summary>
/// A device present or missing. For the microphone and the headphones, <see cref="Choice"/> names the choice the report
/// is about and <see cref="EndpointId"/> identifies the running endpoint when present. For the virtual microphone
/// both are null.
/// </summary>
public sealed record PresenceReport(AudioDevice Device, DeviceChoice? Choice, bool IsPresent, string? EndpointId = null);

/// <summary>How a clip ended.</summary>
public enum ClipEnd
{
    PlayedWhole,
    Stopped,
    LostWithEndpoint,
    Expired,
}

/// <summary>
/// One clip for the virtual microphone or the headphones: mono 32-bit float samples at their own rate, a gain from 0 to
/// 1, and the identifier its start, end, and stop name, one clip's for the run. Audio converts it to the endpoint's format.
/// </summary>
public sealed record Clip(long Id, float[] Samples, int SampleRate, double Gain)
{
    /// <summary>The latest instant at which the first frame may play on the cable. Null allows any start.</summary>
    public Instant? LatestStart { get; init; }
}
