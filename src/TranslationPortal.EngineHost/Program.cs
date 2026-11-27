using System.Text;
using LLama.Native;
using TranslationPortal.Engines;
using Whisper.net.LibraryLoader;

namespace TranslationPortal.EngineHost;

/// <summary>
/// The engine host: reads requests from standard input and writes answers to standard output, one line each
/// (<see cref="EngineHostWire"/>), until the app closes the channel or dies. It opens no network connection and writes no
/// file (R3, R4).
/// </summary>
public static class Program
{
    public static int Main()
    {
        // The CUDA 12 builds sit beside the CPU builds, and Whisper.net tries its CUDA runtimes first by default, with
        // nothing yet to fall back to the CPU if the card fails (Composition Engines). Until the host chooses between
        // them, both libraries load only their CPU builds; this must precede their first native call.
        RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cpu, RuntimeLibrary.CpuNoAvx];
        NativeLibraryConfig.All.WithCuda(false);
        var channel = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
        // Nothing managed reaches the channel except answers.
        Console.SetOut(Console.Error);
        var steps = new HostSteps(answer =>
        {
            lock (channel)
            {
                channel.WriteLine(EngineHostWire.Line(answer));
                channel.Flush();
            }
        });
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        while (input.ReadLine() is { } line)
        {
            if (EngineHostWire.ReadRequest(line) is { } request)
            {
                steps.Take(request);
            }
        }

        // The channel closed: a step still computing ends with the process.
        Environment.Exit(0);
        return 0;
    }
}
