using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Probe;

/// <summary>
/// Plays three beeps through the app's Audio edge to a named playback endpoint, as Audio plays a clip, and prints the
/// start the edge reports for the first sample. With a recording endpoint named, it also captures that endpoint through
/// the edge and prints where each beep arrives there against the reported start.
/// </summary>
public static class ToneMode
{
    public const string Usage = "tone PLAYBACK [--record RECORDING]        play beeps through the app's edge, with their start";

    private const int Beeps = 3;

    public static int Run(ProbeRun run, ProbeArguments arguments)
    {
        var name = arguments.Name(0, "playback endpoint");
        var endpoints = run.Edge.ActiveEndpoints();
        var playback = NamedEndpoints.Find(endpoints, EndpointFlow.Render, name);
        if (playback is null)
        {
            run.Out.WriteLine(NamedEndpoints.NotFound(endpoints, EndpointFlow.Render, name));
            return ProbeExit.Done;
        }

        var recordName = arguments.Option("record");
        var recording = recordName is null ? null : NamedEndpoints.Find(endpoints, EndpointFlow.Capture, recordName);
        if (recordName is not null && recording is null)
        {
            run.Out.WriteLine(NamedEndpoints.NotFound(endpoints, EndpointFlow.Capture, recordName));
            return ProbeExit.Done;
        }

        var onsets = new OnsetWatch();
        using var capture = recording is null ? null : Captures.OpenEndpoint(run.Edge, recording, onsets);
        if (capture is not null)
        {
            onsets.Format = capture.Format;
            capture.Start();
            if (!run.Wait(TimeSpan.FromMilliseconds(500)))
            {
                run.Out.WriteLine("Ended early.");
                return ProbeExit.Done;
            }
        }

        var tone = new ToneSource();
        Instant started;
        using (var render = run.Edge.OpenRender(playback.Id, tone))
        {
            tone.Format = render.Format;
            run.Out.WriteLine($"Playing {Beeps} beeps, a second apart, to \"{playback.Name}\" through the app's edge: {render.Format.SampleRate} Hz, {render.Format.Channels} channel(s).");
            started = run.Clock.Now;
            render.Start();
            if (!run.Wait(TimeSpan.FromSeconds(Beeps + 1)))
            {
                run.Out.WriteLine("Ended early.");
                return ProbeExit.Done;
            }
        }

        if (tone.FailedEarly || onsets.FailedEarly)
        {
            run.Out.WriteLine($"The {(tone.FailedEarly ? "playback" : "recording")} stream failed: Windows says the endpoint went. Run again.");
            return ProbeExit.Done;
        }

        var reports = tone.Reports;
        if (StartOf(0, reports, tone.Format.SampleRate) is not { } start)
        {
            run.Out.WriteLine("The edge reported no start: no sample was reported played.");
            return ProbeExit.Done;
        }

        run.Out.WriteLine($"The edge reports the first sample began to play {(start - started).TotalMilliseconds:0.0} ms after the stream was started.");
        if (recording is null)
        {
            run.Out.WriteLine("Record the endpoint's other side in another program (for VB-CABLE, \"CABLE Output\"): three beeps a second apart, clean, none cut.");
            return ProbeExit.Done;
        }

        var heard = onsets.Onsets;
        run.Out.WriteLine($"Heard {heard.Count} beep(s) on \"{recording.Name}\".");
        for (var beep = 0; beep < heard.Count; beep++)
        {
            var reported = StartOf((long)beep * tone.Format.SampleRate, reports, tone.Format.SampleRate)!.Value;
            run.Out.WriteLine($"  beep {beep + 1}: arrived {(heard[beep] - reported).TotalMilliseconds:0.0} ms after the start the edge reported for it");
        }

        run.Out.WriteLine("A pass: three beeps, each arriving zero or more milliseconds after its reported start, never before it, and the three within about 1 ms of each other.");
        return ProbeExit.Done;
    }

    /// <summary>
    /// The instant frame <paramref name="frame"/> began to play, from the edge's reports that a frame began at an
    /// instant, in the order made: from the last report at or before that frame, plus the frames between; or, for a
    /// frame before every report, from the first report less the frames between. Null with no report.
    /// </summary>
    public static Instant? StartOf(long frame, IReadOnlyList<(long Frame, Instant At)> reports, int sampleRate)
    {
        if (reports.Count == 0)
        {
            return null;
        }

        var from = reports[0];
        foreach (var report in reports)
        {
            if (report.Frame <= frame)
            {
                from = report;
            }
        }

        return from.At.PlusFrames(frame - from.Frame, sampleRate);
    }

    /// <summary>Beeps of 440 Hz at -12 dBFS, half a second on and half off, then silence; keeps the edge's play reports.</summary>
    private sealed class ToneSource : IRenderSource
    {
        private readonly object gate = new();
        private readonly List<(long Frame, Instant At)> reports = [];
        private long filled;

        public AudioFormat Format { get; set; }

        public bool FailedEarly { get; private set; }

        public IReadOnlyList<(long Frame, Instant At)> Reports
        {
            get
            {
                lock (gate)
                {
                    return reports.ToList();
                }
            }
        }

        public void Fill(Span<float> frames, RenderTiming timing)
        {
            var channels = Format.Channels;
            for (var i = 0; i < frames.Length / channels; i++, filled++)
            {
                var second = filled / Format.SampleRate;
                var within = filled % Format.SampleRate;
                var on = second < Beeps && within < Format.SampleRate / 2;
                var sample = on ? 0.25f * MathF.Sin(2 * MathF.PI * 440 * within / Format.SampleRate) : 0;
                frames.Slice(i * channels, channels).Fill(sample);
            }
        }

        public void Played(long frame, Instant at)
        {
            lock (gate)
            {
                reports.Add((frame, at));
            }
        }

        public void Failed() => FailedEarly = true;
    }

    /// <summary>The instant each beep begins in a capture: a sample above -26 dBFS after at least 0.3 s below it.</summary>
    private sealed class OnsetWatch : ICaptureTarget
    {
        private readonly object gate = new();
        private readonly List<Instant> onsets = [];
        private long quietFrames = long.MaxValue / 2;

        public AudioFormat Format { get; set; }

        public IReadOnlyList<Instant> Onsets
        {
            get
            {
                lock (gate)
                {
                    return onsets.ToList();
                }
            }
        }

        public void Captured(ReadOnlySpan<float> frames, Instant firstFrame)
        {
            lock (gate)
            {
                for (var i = 0; i < frames.Length / Format.Channels; i++)
                {
                    var loud = false;
                    foreach (var sample in frames.Slice(i * Format.Channels, Format.Channels))
                    {
                        loud |= Math.Abs(sample) >= 0.05f;
                    }

                    if (loud && quietFrames >= Format.SampleRate * 3 / 10)
                    {
                        onsets.Add(firstFrame.PlusFrames(i, Format.SampleRate));
                    }

                    quietFrames = loud ? 0 : quietFrames + 1;
                }
            }
        }

        public bool FailedEarly { get; private set; }

        public void Failed() => FailedEarly = true;
    }
}
