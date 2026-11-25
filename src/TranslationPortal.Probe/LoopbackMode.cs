using TranslationPortal.Audio.Edge;

namespace TranslationPortal.Probe;

/// <summary>
/// Captures one running program, and the programs it started, by process loopback in include-tree mode (S1, T3), and
/// prints its level twice a second: whether that capture carries a call app's sound, and nothing of another program's.
/// </summary>
public static class LoopbackMode
{
    public const string Usage = "loopback PROGRAM [--seconds 60]           capture one program's sound by process loopback";
    public const string CalibrationUsage = "calibrate PROGRAM [--seconds 40]          measure a drop and return in a program's level";

    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(500);
    private const int MinimumCalibrationSeconds = 8;
    private const int CalibrationQuarters = 4;
    private const double CalibrationTolerance = 1;

    public static int Run(ProbeRun run, ProbeArguments arguments) => Run(run, arguments, calibrate: false);

    public static int RunCalibration(ProbeRun run, ProbeArguments arguments) => Run(run, arguments, calibrate: true);

    private static int Run(ProbeRun run, ProbeArguments arguments, bool calibrate)
    {
        var name = arguments.Name(0, "program, by its executable's file name or its process number");
        var seconds = arguments.Seconds(calibrate ? 40 : 60);
        if (calibrate && seconds.TotalSeconds < MinimumCalibrationSeconds)
        {
            throw new ProbeUsageException($"Calibration needs at least {MinimumCalibrationSeconds} seconds to measure the sound before, during, and after the drop.");
        }

        if (!run.Edge.ActiveEndpoints().Any(endpoint => endpoint.Flow == EndpointFlow.Render))
        {
            run.Out.WriteLine("Found no playback endpoint: Windows lists none on this PC, so no program's sound plays anywhere to capture.");
            return ProbeExit.Done;
        }

        if (RunningPrograms.Find(name, out var words) is not { } program)
        {
            run.Out.WriteLine(words);
            return ProbeExit.Done;
        }

        var heard = 0;
        var steps = 0;
        var calibrationLevels = calibrate ? new List<SoundLevel>() : null;
        var expectedSteps = (int)(seconds.Ticks / Step.Ticks);
        var quarter = expectedSteps / CalibrationQuarters;
        var measure = calibrate ? "rms " : "peak";
        using var capture = Captures.OpenProgram(program.Id);
        run.Out.WriteLine($"Capturing {words} by process loopback, include-tree. Ctrl+C ends early.");
        for (var at = Step; at <= seconds && run.Wait(Step); at += Step)
        {
            var level = capture.TakeLevel();
            calibrationLevels?.Add(level);
            steps++;
            heard += level.Peak >= LevelOfSound ? 1 : 0;
            var amplitude = calibrate ? level.Rms : level.Peak;
            run.Out.WriteLine($"{at.TotalSeconds,6:0.0} s  {measure} {SoundLevel.Decibels(amplitude)} {SoundLevel.Bar(amplitude)}");
            if (capture.Failure is { } failure)
            {
                run.Out.WriteLine($"The capture stopped: {failure}");
                break;
            }

            if (calibrate && steps == quarter)
            {
                run.Out.WriteLine("Move the program's mixer slider to half its starting value now.");
            }
            else if (calibrate && steps == 2 * quarter)
            {
                run.Out.WriteLine("Restore the slider to its starting value now.");
            }
        }

        if (calibrationLevels is null)
        {
            run.Out.WriteLine($"Sound above {SoundLevel.Decibels(LevelOfSound)} in {heard} of {steps} half-seconds.");
        }
        else
        {
            var complete = steps == expectedSteps && capture.Failure is null && !run.Stop.IsCancellationRequested;
            run.Out.WriteLine(complete
                ? CalibrationReading(calibrationLevels)
                : "No calibration reading. The capture did not finish. Run again.");
        }

        return ProbeExit.Done;
    }

    /// <summary>Compares the steady measurements at the starting, reduced and restored mixer positions.</summary>
    public static string CalibrationReading(IReadOnlyList<SoundLevel> levels)
    {
        if (levels.Count * Step.Ticks < TimeSpan.FromSeconds(MinimumCalibrationSeconds).Ticks || levels.Any(level => level.Samples == 0))
        {
            return "No calibration reading. The sound was not measured in every half-second. Run again.";
        }

        // Measure late in each slider position so the operator has time to move it after the cue.
        var quarter = levels.Count / CalibrationQuarters;
        var window = quarter / 2;
        var start = SteadyLevel(levels.Skip(quarter - window).Take(window));
        var reduced = SteadyLevel(levels.Skip(2 * quarter - window).Take(window));
        var restored = SteadyLevel(levels.TakeLast(window));
        if (start is null || reduced is null || restored is null)
        {
            return "No calibration reading. The sound or slider position varied within a measurement window. Use a steady sound or allow more time with --seconds.";
        }

        if (start.Rms < SoundLevel.SilentRms)
        {
            return "No calibration reading. The starting sound was too quiet. Play a steady sound and run again.";
        }

        if (reduced.MeanSquare <= 0)
        {
            return "No calibration reading. The reduced sound fell to silence. Check the program is still playing and run again.";
        }

        var drop = -SoundLevel.DecibelChange(reduced.MeanSquare, start.MeanSquare);
        var endChange = SoundLevel.DecibelChange(restored.MeanSquare, start.MeanSquare);
        var recovery = Math.Abs(endChange) > CalibrationTolerance
            ? "The level did not return to its starting level."
            : drop > CalibrationTolerance
                ? "The level returned to its starting level."
                : $"No drop greater than {CalibrationTolerance:0} dB was measured.";
        return $"Calibration measured a drop of {Math.Max(0, drop):0.0} dB. {recovery}";
    }

    private static SoundLevel? SteadyLevel(IEnumerable<SoundLevel> readings)
    {
        var combined = new SoundLevel();
        var quietest = double.MaxValue;
        var loudest = 0.0;
        foreach (var reading in readings)
        {
            combined.Combine(reading);
            quietest = Math.Min(quietest, reading.MeanSquare);
            loudest = Math.Max(loudest, reading.MeanSquare);
        }

        return loudest > 0 && SoundLevel.DecibelChange(quietest, loudest) < -CalibrationTolerance ? null : combined;
    }

    /// <summary>A peak at or above this counts as sound: about -50 dBFS.</summary>
    public const float LevelOfSound = 0.00316f;
}
