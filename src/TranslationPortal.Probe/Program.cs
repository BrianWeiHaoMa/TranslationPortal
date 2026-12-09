using TranslationPortal.Audio.Edge;
using TranslationPortal.Clock;

namespace TranslationPortal.Probe;

/// <summary>
/// The probe: a program the user runs on a PC with audio devices to see what only such a PC can show. It opens the
/// microphone, the headphones, and the virtual microphone only through the app's own Audio edge, measures with
/// instruments of its own, prints levels, formats, counts, and instants, and writes no file.
/// </summary>
public static class Program
{
    /// <summary>Every mode, by the word that runs it.</summary>
    private static readonly IReadOnlyList<(string Word, string Usage, Func<ProbeRun, ProbeArguments, int> Run)> Modes =
    [
        ("devices", DevicesMode.Usage, DevicesMode.Run),
        ("microphone", MicrophoneMode.Usage, MicrophoneMode.Run),
        ("tone", ToneMode.Usage, ToneMode.Run),
        ("loopback", LoopbackMode.Usage, LoopbackMode.Run),
        ("calibrate", LoopbackMode.CalibrationUsage, LoopbackMode.RunCalibration),
        ("ducking", DuckingMode.Usage, DuckingMode.Run),
        ("sessions", SessionsMode.Usage, SessionsMode.Run),
    ];

    public static int Main(string[] args)
    {
        var mode = Modes.FirstOrDefault(m => args.Length > 0 && string.Equals(m.Word, args[0], StringComparison.OrdinalIgnoreCase));
        if (mode.Run is null)
        {
            Console.Out.WriteLine("TranslationPortal.Probe <mode> ..., where mode is one of:");
            foreach (var each in Modes)
            {
                Console.Out.WriteLine($"  {each.Usage}");
            }

            return ProbeExit.WrongUse;
        }

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            // Ctrl+C ends the mode early, through the same way out that closes every stream.
            e.Cancel = true;
            stop.Cancel();
        };

        var clock = new SystemClock();
        using var edge = new WindowsAudioEdge(clock);
        try
        {
            return mode.Run(new ProbeRun(edge, clock, Console.Out, stop.Token), ProbeArguments.Parse(args.AsSpan(1).ToArray()));
        }
        catch (ProbeUsageException e)
        {
            Console.Out.WriteLine(e.Message);
            Console.Out.WriteLine($"Usage: {mode.Usage}");
            return ProbeExit.WrongUse;
        }
        catch (Exception e) when (e is AudioEdgeException or ProbeInstrumentException)
        {
            Console.Out.WriteLine($"Windows refused: {e.Message}");
            return ProbeExit.Refused;
        }
    }
}

/// <summary>How the probe ends.</summary>
public static class ProbeExit
{
    /// <summary>The mode ran to its end, or said what it could not find on this PC.</summary>
    public const int Done = 0;

    /// <summary>Windows refused to open or start a stream, which is itself a result to report.</summary>
    public const int Refused = 1;

    /// <summary>The words after the mode were not what it takes.</summary>
    public const int WrongUse = 2;
}

/// <summary>What every mode runs with: the app's Audio edge on the one clock, where to print, and the user's Ctrl+C.</summary>
public sealed record ProbeRun(IAudioEdge Edge, IClock Clock, TextWriter Out, CancellationToken Stop)
{
    /// <summary>Waits <paramref name="span"/>, or less if the user pressed Ctrl+C; false once they have.</summary>
    public bool Wait(TimeSpan span) => !Stop.WaitHandle.WaitOne(span);
}

/// <summary>The words after the mode: positional names, then <c>--seconds N</c> or <c>--record NAME</c>.</summary>
public sealed class ProbeArguments
{
    private readonly List<string> names = [];
    private readonly Dictionary<string, string> options = new(StringComparer.OrdinalIgnoreCase);

    public static ProbeArguments Parse(IReadOnlyList<string> words)
    {
        var parsed = new ProbeArguments();
        for (var i = 0; i < words.Count; i++)
        {
            if (words[i].StartsWith("--", StringComparison.Ordinal))
            {
                if (i + 1 >= words.Count)
                {
                    throw new ProbeUsageException($"{words[i]} needs a value.");
                }

                parsed.options[words[i][2..]] = words[++i];
            }
            else
            {
                parsed.names.Add(words[i]);
            }
        }

        return parsed;
    }

    /// <summary>The <paramref name="index"/>th name, which the mode needs as <paramref name="what"/>.</summary>
    public string Name(int index, string what) =>
        index < names.Count ? names[index] : throw new ProbeUsageException($"Name the {what}.");

    public string? Option(string name) => options.GetValueOrDefault(name);

    /// <summary><c>--seconds</c>, from 1 to 3600, or <paramref name="otherwise"/>.</summary>
    public TimeSpan Seconds(int otherwise)
    {
        var given = Option("seconds");
        if (given is null)
        {
            return TimeSpan.FromSeconds(otherwise);
        }

        return int.TryParse(given, out var seconds) && seconds is >= 1 and <= 3600
            ? TimeSpan.FromSeconds(seconds)
            : throw new ProbeUsageException("--seconds takes a whole number from 1 to 3600.");
    }
}

/// <summary>The words given were not what the mode takes.</summary>
public sealed class ProbeUsageException(string message) : Exception(message);

/// <summary>Windows refused one of the probe's own instruments.</summary>
public sealed class ProbeInstrumentException(string message) : Exception(message);
