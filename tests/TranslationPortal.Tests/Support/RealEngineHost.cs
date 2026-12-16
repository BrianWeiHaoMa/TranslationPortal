using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text;
using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The real engine host process, started from the checks' folder and spoken to over its standard input and output with
/// the app's own wire (<see cref="EngineHostWire"/>), with whisper.cpp's model-format file for tests as its model.
/// </summary>
internal sealed class RealEngineHost : IDisposable
{
    private readonly ChildProcess host;
    private readonly Process process;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<EngineHostAnswer>> answers = new();
    private readonly List<EngineHostAnswer> received = [];
    private long nextId;

    /// <param name="arguments">The host's arguments: none tries the card first, as the app's first host does.</param>
    public RealEngineHost(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, EngineHostWire.HostFileName), arguments)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardInputEncoding = new UTF8Encoding(false),
        };
        // As on a PC with the display driver and no CUDA toolkit.
        start.Environment.Remove("CUDA_PATH");
        host = new ChildProcess(start);
        process = host.Process;
        try
        {
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            _ = Task.Run(ReadAnswers);
        }
        catch (Exception e)
        {
            Cleanup.After(() => ExceptionDispatchInfo.Throw(e), host.Dispose);
            throw;
        }
    }

    /// <summary>whisper.cpp's tiny model-format file for its own tests: loads, and holds a recognition about two seconds here.</summary>
    public static string TestModel => Path.Combine(AppContext.BaseDirectory, "Support", "EngineHostFiles", "for-tests-ggml-tiny.bin");

    /// <summary>llama.cpp's tinyllamas model-format file for its own tests: loads in a moment and generates a token in microseconds.</summary>
    public static string TestTranslationModel => Path.Combine(AppContext.BaseDirectory, "Support", "EngineHostFiles", "stories260K.gguf");

    public long Send(string op, string? model = null, string? language = null, float[]? samples = null, string? translationModel = null)
    {
        var id = Interlocked.Increment(ref nextId);
        answers[id] = new TaskCompletionSource<EngineHostAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        Write(new EngineHostRequest(id, op, model, language, samples is null ? null : EngineHostWire.Samples(samples), translationModel));
        return id;
    }

    /// <summary>Sends <paramref name="request"/> under the next id.</summary>
    public long Send(EngineHostRequest request)
    {
        var id = Interlocked.Increment(ref nextId);
        answers[id] = new TaskCompletionSource<EngineHostAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        Write(request with { Id = id });
        return id;
    }

    /// <summary>The host child process's operating-system identifier.</summary>
    public int ProcessId => process.Id;

    /// <summary>Every parsed answer line the host wrote to standard output, in arrival order.</summary>
    public IReadOnlyList<EngineHostAnswer> ReceivedAnswers
    {
        get
        {
            lock (received)
            {
                return [.. received];
            }
        }
    }

    public bool HasAnswered(long id) => answers.TryGetValue(id, out var waiting) && waiting.Task.IsCompleted;

    public void Abandon(long id) => Write(new EngineHostRequest(id, EngineHostWire.Abandon));

    public async Task<EngineHostAnswer> Answer(long id, TimeSpan within)
    {
        try
        {
            return await answers[id].Task.WaitAsync(within);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"The host did not answer request {id} within {within}.");
        }
    }

    /// <summary>Ends the host and waits for it, then deletes its temporary folder.</summary>
    public void Dispose() => host.Dispose();

    private void Write(EngineHostRequest request)
    {
        lock (process)
        {
            process.StandardInput.WriteLine(EngineHostWire.Line(request));
            process.StandardInput.Flush();
        }
    }

    private async Task ReadAnswers()
    {
        while (await process.StandardOutput.ReadLineAsync() is { } line)
        {
            if (EngineHostWire.ReadAnswer(line) is { } answer)
            {
                lock (received)
                {
                    received.Add(answer);
                }

                if (answers.TryGetValue(answer.Id, out var waiting))
                {
                    waiting.TrySetResult(answer);
                }
            }
        }
    }
}
