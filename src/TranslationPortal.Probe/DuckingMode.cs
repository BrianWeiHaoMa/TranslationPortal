using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Probe;

/// <summary>
/// T3's second question: whether opening the microphone, the headphones, and the virtual microphone the way the app
/// opens them lowers another program's sound. It measures that program by process loopback for a phase before, opens
/// and starts the three through the app's Audio edge and holds them open for a phase, closes them for a phase after,
/// and compares the program's level in the middle phase with the phases around it.
/// </summary>
public static class DuckingMode
{
    public const string Usage = "ducking MICROPHONE HEADPHONES PROGRAM [--seconds 10]  does opening the devices lower PROGRAM's sound";

    /// <summary>Decibels a level must fall by to count as lowered. Windows' default lowers by 80%, about 14 dB.</summary>
    public const double Threshold = 3;

    public static int Run(ProbeRun run, ProbeArguments arguments)
    {
        var microphoneName = arguments.Name(0, "microphone");
        var headphonesName = arguments.Name(1, "headphones");
        var programName = arguments.Name(2, "program whose sound is watched");
        var length = arguments.Seconds(10);
        var endpoints = run.Edge.ActiveEndpoints();
        var microphone = NamedEndpoints.Find(endpoints, EndpointFlow.Capture, microphoneName);
        var headphones = NamedEndpoints.Find(endpoints, EndpointFlow.Render, headphonesName);
        var cable = endpoints.FirstOrDefault(endpoint => endpoint.CableSide == VirtualCableSide.Playback);
        if (microphone is null || headphones is null)
        {
            run.Out.WriteLine(microphone is null
                ? NamedEndpoints.NotFound(endpoints, EndpointFlow.Capture, microphoneName)
                : NamedEndpoints.NotFound(endpoints, EndpointFlow.Render, headphonesName));
            return ProbeExit.Done;
        }

        if (cable is null)
        {
            run.Out.WriteLine("Found no VB-CABLE playback endpoint, which the virtual microphone plays to: install VB-CABLE from https://vb-audio.com/Cable/, or enable it.");
            return ProbeExit.Done;
        }

        if (headphones.CableSide == VirtualCableSide.Playback)
        {
            throw new ProbeUsageException("The headphones are never VB-CABLE's playback endpoint: name the endpoint you listen on.");
        }

        if (RunningPrograms.Find(programName, out var words) is not { } program)
        {
            run.Out.WriteLine(words);
            return ProbeExit.Done;
        }

        if (WindowsDefaults.CommunicationsMicrophoneId() != microphone.Id)
        {
            run.Out.WriteLine($"Found \"{microphone.Name}\" is not Windows' default communications device, which the check needs: in the Sound control panel's Recording tab, right-click it, choose Set as Default Communication Device, and run again.");
            return ProbeExit.Done;
        }

        using var capture = Captures.OpenProgram(program.Id);
        run.Out.WriteLine($"\"{microphone.Name}\" is Windows' default communications device. Watching {words} by process loopback; keep it playing a steady sound throughout. Ctrl+C ends early.");
        var before = Watch(run, capture, "before", length);
        if (EndedEarly(run, capture))
        {
            return ProbeExit.Done;
        }

        DuckingPhase during;
        var watched = new HeldStreams();
        var held = new List<IEdgeStream>();
        try
        {
            // Opened and started as the app opens them: the microphone captured, the headphones and the virtual
            // microphone played, each by its identifier through the app's edge.
            held.Add(Captures.OpenEndpoint(run.Edge, microphone, watched));
            held.Add(run.Edge.OpenRender(headphones.Id, watched));
            held.Add(run.Edge.OpenRender(cable.Id, watched));
            foreach (var stream in held)
            {
                stream.Start();
            }

            run.Out.WriteLine($"Opened and started through the app's edge: \"{microphone.Name}\", \"{headphones.Name}\", \"{cable.Name}\".");
            during = Watch(run, capture, "while open", length, measureClosingLevel: true);
        }
        finally
        {
            foreach (var stream in held)
            {
                stream.Dispose();
            }
        }

        run.Out.WriteLine("Closed all three.");
        if (watched.Failed)
        {
            run.Out.WriteLine("No verdict: one of the three streams failed while open (Windows says its endpoint went). Check the devices and run again.");
            return ProbeExit.Done;
        }

        if (EndedEarly(run, capture))
        {
            return ProbeExit.Done;
        }

        var after = Watch(run, capture, "after", length);
        if (EndedEarly(run, capture))
        {
            return ProbeExit.Done;
        }

        run.Out.WriteLine(Verdict(before, during, after));
        return ProbeExit.Done;
    }

    /// <summary>
    /// Compares the whole open phase and its quietest second against steady sound before opening and after recovery.
    /// A change of more than 3 dB within or between those baselines makes the reading inconclusive.
    /// </summary>
    public static string Verdict(DuckingPhase before, DuckingPhase during, DuckingPhase after)
    {
        if (!before.Whole || !during.Whole || !after.Whole)
        {
            return "No verdict: a phase had a second with nothing measured. Run again.";
        }

        if (before.Level.Rms < SoundLevel.SilentRms)
        {
            return "No verdict: the program was silent before opening. Play a steady sound and run again.";
        }

        if (before.Spread > Threshold)
        {
            return $"No verdict: the program's own level varied by {before.Spread:0.0} dB in the before phase. Play a steadier sound and run again.";
        }

        // Windows can take a moment to restore the program's sound if it was still lowered at closing.
        if (SoundLevel.DecibelChange(during.FinalMeanSquare, before.Quietest) < -Threshold)
        {
            var recoveredLevel = Math.Max(before.Level.MeanSquare, after.FinalMeanSquare);
            after = after.AfterRecovery(recoveredLevel, Threshold);
        }

        var baselineChange = Math.Abs(SoundLevel.DecibelChange(after.Level.MeanSquare, before.Level.MeanSquare));
        if (after.Level.Rms < SoundLevel.SilentRms || after.Spread > Threshold || baselineChange > Threshold)
        {
            return "No verdict: the after phase did not show steady sound at the starting level. Play a steadier sound and run again.";
        }

        var change = SoundLevel.DecibelChange(during.Level.MeanSquare, (before.Level.MeanSquare + after.Level.MeanSquare) / 2);
        var quietest = SoundLevel.DecibelChange(during.Quietest, Math.Min(before.Quietest, after.Quietest));
        if (change < -Threshold)
        {
            return $"LOWERED: the program's sound fell {Amount(change)} while the devices were open.";
        }

        return quietest < -Threshold
            ? $"LOWERED: the program's sound fell {Amount(quietest)} in its quietest second while the devices were open."
            : $"Not lowered: the program's sound changed {change:+0.0;-0.0;0.0} dB while the devices were open, its quietest second {quietest:+0.0;-0.0;0.0} dB (more than {Threshold:0} dB down would be lowered).";
    }

    private static string Amount(double change) => double.IsNegativeInfinity(change) ? "to silence" : $"by {-change:0.0} dB";

    private static bool EndedEarly(ProbeRun run, ProgramCapture capture)
    {
        if (capture.Failure is { } failure)
        {
            run.Out.WriteLine($"No verdict: the program's capture stopped ({failure}).");
            return true;
        }

        if (run.Stop.IsCancellationRequested)
        {
            run.Out.WriteLine("Ended early: no verdict.");
            return true;
        }

        return false;
    }

    private static DuckingPhase Watch(ProbeRun run, ProgramCapture capture, string name, TimeSpan length, bool measureClosingLevel = false)
    {
        var seconds = (int)length.TotalSeconds;
        var phase = new DuckingPhase(seconds);
        var interval = TimeSpan.FromSeconds(1);
        _ = capture.TakeLevel();
        for (var second = 1; second <= seconds; second++)
        {
            // The final half-second preserves a dip at closing while the full second still counts for the verdict.
            var split = measureClosingLevel && second == seconds;
            var wait = split ? interval / 2 : interval;
            if (!run.Wait(wait))
            {
                break;
            }

            var level = capture.TakeLevel();
            SoundLevel? closingHalf = null;
            if (split)
            {
                if (!run.Wait(wait))
                {
                    break;
                }

                closingHalf = capture.TakeLevel();
            }

            phase.Add(level, closingHalf);
            run.Out.WriteLine($"  {name,-10} {second,3} s  rms {SoundLevel.Decibels(level.Rms)} {SoundLevel.Bar(level.Rms)}");
        }

        run.Out.WriteLine($"  {name,-10} whole phase: rms {SoundLevel.Decibels(phase.Level.Rms)}");
        return phase;
    }

    /// <summary>The three streams held open: silent where they play, unheard where they capture, and whether any failed.</summary>
    private sealed class HeldStreams : IRenderSource, ICaptureTarget
    {
        private volatile bool failed;

        public bool Failed => failed;

        public void Fill(Span<float> frames, RenderTiming timing) => frames.Clear();

        public void Played(long frame, Instant at)
        {
        }

        public void Captured(ReadOnlySpan<float> frames, Instant firstFrame)
        {
        }

        void IRenderSource.Failed() => failed = true;

        void ICaptureTarget.Failed() => failed = true;
    }
}

/// <summary>Whole-phase and per-second levels for one phase of the ducking check.</summary>
public sealed class DuckingPhase(int seconds)
{
    private readonly List<SoundLevel> measured = [];
    private bool empty;
    private double loudest;

    public SoundLevel Level { get; } = new();

    /// <summary>The least mean square of any one second.</summary>
    public double Quietest { get; private set; } = double.MaxValue;

    public double Spread => -SoundLevel.DecibelChange(Quietest, loudest);

    /// <summary>The final measured interval, which may be a half-second at closing.</summary>
    public double FinalMeanSquare { get; private set; }

    /// <summary>Every second of the phase was measured, and each had samples.</summary>
    public bool Whole => measured.Count == seconds && !empty;

    public void Add(SoundLevel level, SoundLevel? closingHalf = null)
    {
        empty |= level.Samples == 0 || closingHalf is { Samples: 0 };
        FinalMeanSquare = (closingHalf ?? level).MeanSquare;
        if (closingHalf is not null)
        {
            level.Combine(closingHalf);
        }

        measured.Add(level);
        Level.Combine(level);
        Quietest = Math.Min(Quietest, level.MeanSquare);
        loudest = Math.Max(loudest, level.MeanSquare);
    }

    public DuckingPhase AfterRecovery(double reference, double threshold)
    {
        var recovery = measured.FindIndex(second => SoundLevel.DecibelChange(second.MeanSquare, reference) >= -threshold);
        if (recovery <= 0)
        {
            return this;
        }

        var recovered = new DuckingPhase(seconds - recovery);
        foreach (var second in measured.Skip(recovery))
        {
            recovered.Add(second);
        }

        return recovered;
    }
}
