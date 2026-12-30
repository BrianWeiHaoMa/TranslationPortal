using TranslationPortal.Audio;
using TranslationPortal.Clock;

namespace TranslationPortal.Directions;

internal abstract record SpeechBoundary(Instant At);

internal sealed record SpeechStarted(Instant At) : SpeechBoundary(At);

/// <summary>An utterance's end and what ended it: its pause reaching the pause length, or the maximum length (G9, G10).</summary>
internal sealed record SpeechEnded(Instant At, float[] Samples, SpeechCut Cut = SpeechCut.Pause) : SpeechBoundary(At)
{
    /// <summary>
    /// The sound captured right before the utterance began, at most <see cref="SpeechBoundaries.LongestBefore"/> of it: only
    /// what the same period captured and no earlier utterance holds. It is no part of the utterance or its length.
    /// </summary>
    public float[] Before { get; init; } = [];
}

public enum SpeechCut
{
    Pause,
    Maximum,
}

internal readonly record struct SpeechTiming(TimeSpan Pause, TimeSpan Maximum);

/// <summary>
/// Where the current period stands on the capture timeline, for showing it: the reported start, or null while no
/// utterance is under way; the start of the quiet since its last speech; the timing stamped at its start; and the end
/// of the last frame taken.
/// </summary>
internal readonly record struct SpeechProgress(Instant? Begun, Instant? QuietSince, SpeechTiming Timing, Instant? Through);

/// <summary>
/// Cuts contiguous, speech-classified microphone frames into utterances on the capture timeline.
/// Directions owns this state and calls it on its thread (R1).
/// </summary>
internal sealed class SpeechBoundaries(Func<Instant, SpeechTiming> timingAt, string sourceName = "microphone")
{
    private const int SampleRate = CapturedBlock.SampleRate;

    /// <summary>
    /// The detector finds a quiet word only after its first sound, most of which lies within this long before; without it a
    /// recognizer loses short words.
    /// </summary>
    internal static readonly TimeSpan LongestBefore = TimeSpan.FromMilliseconds(500);
    private static readonly int LongestBeforeSamples = (int)(LongestBefore.TotalSeconds * SampleRate);

    private List<float> captured = [];

    // The latest samples in no utterance; while one is captured, those right before its start.
    private List<float> before = [];
    private Instant? nextFrame;
    private Instant? begun;
    private Instant? quietSince;
    private SpeechTiming timing;
    private bool reportedStart;

    public SpeechBoundaries(TimeSpan pause, TimeSpan maximum) : this(FixedTiming(pause, maximum))
    {
    }

    internal static Func<Instant, SpeechTiming> FixedTiming(TimeSpan pause, TimeSpan maximum)
    {
        var sample = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / SampleRate);
        ArgumentOutOfRangeException.ThrowIfLessThan(pause, sample);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximum, sample);
        return _ => new SpeechTiming(pause, maximum);
    }

    public Instant? UnreportedStart => reportedStart ? null : begun;

    // A period a maximum reserved during a pause is no utterance until speech resumes, so it shows as none.
    public SpeechProgress Progress => reportedStart
        ? new(begun, quietSince, timing, nextFrame)
        : new(null, null, timing, nextFrame);

    /// <summary>
    /// Reports boundaries synchronously in capture order. An end contains the samples from the start up to the end.
    /// The observer can discard the rest of this delivery by returning false or resetting the stream.
    /// A new delivery must wait for this call to return.
    /// A gap in the supplied frames resets the period and returns a safe cause.
    /// </summary>
    public string? Take(CapturedBlock frame, bool speech, Func<SpeechBoundary, bool> observe)
    {
        if (frame.Samples.Length == 0)
        {
            return null;
        }

        if (nextFrame is { } expected && frame.First != expected)
        {
            Reset();
            return $"{char.ToUpperInvariant(sourceName[0])}{sourceName[1..]} capture was interrupted.";
        }

        nextFrame = frame.End;
        if (begun is null && !speech)
        {
            KeepBefore(frame.Samples);
            return null;
        }

        if (begun is null && !Begin(frame.First, speech, observe))
        {
            return null;
        }

        quietSince = speech ? null : quietSince ?? frame.First;
        if (!speech || reportedStart || ReportStart(observe))
        {
            TakeSamples(frame, speech, observe);
        }

        return null;
    }

    /// <summary>Discards the current period so the next frame can belong to a different route or microphone.</summary>
    public void Reset()
    {
        nextFrame = null;
        begun = null;
        quietSince = null;
        reportedStart = false;
        captured = [];
        before = [];
    }

    private void KeepBefore(ReadOnlySpan<float> samples)
    {
        before.AddRange(samples);
        before.RemoveRange(0, Math.Max(0, before.Count - LongestBeforeSamples));
    }

    private void TakeSamples(CapturedBlock frame, bool speech, Func<SpeechBoundary, bool> observe)
    {
        var offset = 0;
        while (begun is { } start)
        {
            var maximumEnd = start + timing.Maximum;
            var pauseEnd = quietSince is { } quiet ? Instant.Max(start, quiet + timing.Pause) : (Instant?)null;
            // A pause that has already reached its limit has no speech to continue at a tied maximum.
            var endsInPause = pauseEnd <= maximumEnd;
            var end = endsInPause ? pauseEnd!.Value : maximumEnd;
            var to = frame.First.FrameAtOrAfter(end, SampleRate, frame.Samples.Length);
            captured.AddRange(frame.Samples.AsSpan(offset, to - offset));
            if (end > frame.End)
            {
                return;
            }

            var cut = endsInPause ? SpeechCut.Pause : SpeechCut.Maximum;
            if (reportedStart && !Report(new SpeechEnded(end, captured.ToArray(), cut) { Before = before.ToArray() }, observe))
            {
                return;
            }

            before.Clear();
            if (endsInPause)
            {
                // A reserved interval in which speech never resumed went to no utterance.
                KeepBefore(reportedStart ? [] : captured.ToArray());
                KeepBefore(frame.Samples.AsSpan(to));
            }

            captured.Clear();
            begun = null;

            if (endsInPause)
            {
                quietSince = null;
                reportedStart = false;
                return;
            }

            if (!Begin(end, speech && to < frame.Samples.Length, observe))
            {
                return;
            }

            offset = to;
        }
    }

    private bool Begin(Instant at, bool speech, Func<SpeechBoundary, bool> observe)
    {
        begun = at;
        timing = timingAt(at);
        reportedStart = false;
        // A maximum during a pause reserves the next interval. Only resumed speech makes it an utterance.
        return !speech || ReportStart(observe);
    }

    private bool ReportStart(Func<SpeechBoundary, bool> observe)
    {
        reportedStart = true;
        return Report(new SpeechStarted(begun!.Value), observe);
    }

    private bool Report(SpeechBoundary boundary, Func<SpeechBoundary, bool> observe)
    {
        try
        {
            if (observe(boundary))
            {
                return nextFrame.HasValue;
            }
        }
        catch
        {
            Reset();
            throw;
        }

        Reset();
        return false;
    }
}
