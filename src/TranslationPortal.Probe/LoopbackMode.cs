using TranslationPortal.Audio.Edge;

namespace TranslationPortal.Probe;

/// <summary>
/// Captures one running program, and the programs it started, by process loopback in include-tree mode (S1, T3), and
/// prints its level twice a second: whether that capture carries a call app's sound, and nothing of another program's.
/// </summary>
public static class LoopbackMode
{
    public const string Usage = "loopback PROGRAM [--seconds 60]           capture one program's sound by process loopback";

    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(500);

    public static int Run(ProbeRun run, ProbeArguments arguments)
    {
        var name = arguments.Name(0, "program, by its executable's file name or its process number");
        var seconds = arguments.Seconds(60);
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
        using (var capture = Captures.OpenProgram(program.Id))
        {
            run.Out.WriteLine($"Capturing {words} by process loopback, include-tree. Ctrl+C ends early.");
            for (var at = Step; at <= seconds && run.Wait(Step); at += Step)
            {
                var level = capture.TakeLevel();
                steps++;
                heard += level.Peak >= LevelOfSound ? 1 : 0;
                run.Out.WriteLine($"{at.TotalSeconds,6:0.0} s  peak {SoundLevel.Decibels(level.Peak)} {SoundLevel.Bar(level.Peak)}");
                if (capture.Failure is { } failure)
                {
                    run.Out.WriteLine($"The capture stopped: {failure}");
                    break;
                }
            }
        }

        run.Out.WriteLine($"Sound above {SoundLevel.Decibels(LevelOfSound)} in {heard} of {steps} half-seconds.");
        return ProbeExit.Done;
    }

    /// <summary>A peak at or above this counts as sound: about -50 dBFS.</summary>
    public const float LevelOfSound = 0.00316f;
}
