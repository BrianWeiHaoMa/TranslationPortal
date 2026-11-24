using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Probe;

/// <summary>
/// Captures a named recording endpoint through the app's Audio edge, as Audio captures the microphone, and prints each
/// second its level, its blocks, whether their instants stay contiguous, and how long after capture they arrive.
/// </summary>
public static class MicrophoneMode
{
    public const string Usage = "microphone NAME [--seconds 60]            capture a microphone through the app's edge";

    public static int Run(ProbeRun run, ProbeArguments arguments)
    {
        var name = arguments.Name(0, "microphone");
        var seconds = arguments.Seconds(60);
        var endpoints = run.Edge.ActiveEndpoints();
        var endpoint = NamedEndpoints.Find(endpoints, EndpointFlow.Capture, name);
        if (endpoint is null)
        {
            run.Out.WriteLine(NamedEndpoints.NotFound(endpoints, EndpointFlow.Capture, name));
            return ProbeExit.Done;
        }

        var watch = new CaptureWatch(run.Clock);
        using (var stream = Captures.OpenEndpoint(run.Edge, endpoint, watch))
        {
            watch.Format = stream.Format;
            run.Out.WriteLine($"Capturing \"{endpoint.Name}\" through the app's edge: {stream.Format.SampleRate} Hz, {stream.Format.Channels} channel(s). Speak, then stay quiet. Ctrl+C ends early.");
            stream.Start();
            for (var second = 1; second <= seconds.TotalSeconds && run.Wait(TimeSpan.FromSeconds(1)); second++)
            {
                var (level, contiguity, breaks, failed) = watch.Take();
                run.Out.WriteLine(
                    $"{second,4} s  peak {SoundLevel.Decibels(level.Peak)} {SoundLevel.Bar(level.Peak)}  blocks {contiguity.Blocks,3}  breaks so far {breaks}  delay {Milliseconds(contiguity.LeastDelay)}");
                if (failed)
                {
                    run.Out.WriteLine("The stream failed: Windows says the endpoint went.");
                    break;
                }
            }
        }

        var total = watch.Total;
        run.Out.WriteLine($"Blocks {total.Blocks}, frames {total.Frames}, breaks in the instants {total.Breaks}{(total.Breaks > 0 ? $" (largest {total.LargestBreak.TotalMilliseconds:0.000} ms)" : "")}.");
        run.Out.WriteLine($"Least delay from capture to delivery: {Milliseconds(watch.FirstDelay)} in the first second, {Milliseconds(watch.LastDelay)} in the last.");
        run.Out.WriteLine("A pass: no break, and the two delays within about 1 ms of each other however long it ran.");
        return ProbeExit.Done;
    }

    private static string Milliseconds(TimeSpan? span) => span is { } value ? $"{value.TotalMilliseconds:0.0} ms" : "none";

    /// <summary>What the capture delivers, measured on the edge's thread and taken a second at a time.</summary>
    private sealed class CaptureWatch(IClock clock) : ICaptureTarget
    {
        private readonly object gate = new();
        private readonly SoundLevel level = new();
        private Contiguity second = new();
        private bool failed;

        /// <summary>The stream's format, set before it starts.</summary>
        public AudioFormat Format { get; set; }

        public Contiguity Total { get; } = new();

        public TimeSpan? FirstDelay { get; private set; }

        public TimeSpan? LastDelay { get; private set; }

        public void Captured(ReadOnlySpan<float> frames, Instant firstFrame)
        {
            var now = clock.Now;
            lock (gate)
            {
                level.Add(frames);
                var count = frames.Length / Format.Channels;
                Total.Add(firstFrame, count, Format.SampleRate, now);
                second.Add(firstFrame, count, Format.SampleRate, now);
            }
        }

        public void Failed()
        {
            lock (gate)
            {
                failed = true;
            }
        }

        public (SoundLevel Level, Contiguity Second, long Breaks, bool Failed) Take()
        {
            lock (gate)
            {
                var taken = second;
                second = new Contiguity();
                FirstDelay ??= taken.LeastDelay;
                LastDelay = taken.LeastDelay;
                return (level.Reset(), taken, Total.Breaks, failed);
            }
        }
    }
}

/// <summary>
/// Whether a capture's blocks stay contiguous: block k's first instant must be the first block's plus every frame
/// delivered before it, exactly, as the edge promises. A block anywhere else is a break, counted with its size, and
/// the count restarts from it. Also keeps the least delay from a block's last frame to its delivery.
/// </summary>
public sealed class Contiguity
{
    private Instant? first;
    private long framesSinceFirst;

    public long Blocks { get; private set; }

    public long Frames { get; private set; }

    public long Breaks { get; private set; }

    public TimeSpan LargestBreak { get; private set; }

    /// <summary>The least time from a block's last frame being captured to the block arriving.</summary>
    public TimeSpan? LeastDelay { get; private set; }

    public void Add(Instant firstFrame, int frames, int sampleRate, Instant deliveredAt)
    {
        if (first is { } start)
        {
            var expected = start.PlusFrames(framesSinceFirst, sampleRate);
            if (firstFrame != expected)
            {
                Breaks++;
                var size = (firstFrame - expected).Duration();
                LargestBreak = size > LargestBreak ? size : LargestBreak;
                first = firstFrame;
                framesSinceFirst = 0;
            }
        }
        else
        {
            first = firstFrame;
        }

        framesSinceFirst += frames;
        Blocks++;
        Frames += frames;
        var delay = deliveredAt - firstFrame.PlusFrames(frames, sampleRate);
        LeastDelay = LeastDelay is { } least && least <= delay ? least : delay;
    }
}
