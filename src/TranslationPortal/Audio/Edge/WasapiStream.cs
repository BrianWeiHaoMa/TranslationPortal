using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace TranslationPortal.Audio.Edge;

/// <summary>What a capture or render stream does on its stream's thread, the only thread that touches its WASAPI objects.</summary>
internal interface IWasapiFlow
{
    /// <summary>Gets the stream's services from its initialized client, and readies it to start.</summary>
    void Open(AudioClient client, EdgeSampleFormat format);

    /// <summary>Runs once, just before the client starts; throws <see cref="AudioEdgeException"/> when the stream cannot start.</summary>
    void BeforeStart();

    /// <summary>Moves what Windows has ready; false once the stream has failed, its target or source told once.</summary>
    bool Pump();
}

/// <summary>
/// One WASAPI shared-mode stream, event driven, on a thread of its own that makes every call on its client and the
/// services it gets: WASAPI requires a service from <c>IAudioClient::GetService</c> to be released on the thread that
/// got it, so opening, starting, pumping, and releasing all run there, and <see cref="Start"/> and the constructor wait
/// for their step. The pump runs whenever Windows signals the buffer and otherwise every <see cref="Wake"/>, and stops
/// for good once the stream fails. Disposing stops the thread and waits for it, so no call reaches the target or source
/// afterwards; disposed from a callback on that thread, the stream ends once the pump in progress returns.
/// </summary>
internal sealed class WasapiStream : IEdgeStream
{
    private static readonly TimeSpan Wake = TimeSpan.FromMilliseconds(100);

    private readonly object gate = new();
    private readonly AutoResetEvent signal = new(false);
    private readonly AudioClient client;
    private readonly IWasapiFlow flow;
    private readonly TimeSpan buffer;
    private readonly Action failed;
    private readonly Thread thread;
    private Step step = Step.Opening;
    private Exception? refusal;
    private bool stopping;
    private bool disposed;

    /// <summary>
    /// Takes a client NAudio activated on the endpoint's identifier and opens it in shared mode on its thread; throws
    /// <see cref="AudioEdgeException"/>. <paramref name="failed"/> runs, on the stream's thread, after the stream failed.
    /// </summary>
    public WasapiStream(AudioClient client, IWasapiFlow flow, TimeSpan buffer, string name, Action failed)
    {
        this.client = client;
        this.flow = flow;
        this.buffer = buffer;
        this.failed = failed;
        thread = new Thread(Run) { IsBackground = true, Name = name };
        thread.Start();
        if (Await(Step.Opening) is { } refused)
        {
            thread.Join();
            signal.Dispose();
            throw refused;
        }
    }

    private enum Step
    {
        Opening,
        Opened,
        Starting,
        Running,
        Ended,
    }

    public AudioFormat Format => Sample!.Format;

    private EdgeSampleFormat? Sample { get; set; }

    public void Start()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (step != Step.Opened)
            {
                throw new InvalidOperationException("The stream was already started.");
            }

            step = Step.Starting;
            Monitor.PulseAll(gate);
        }

        if (Await(Step.Starting) is { } refused)
        {
            throw refused;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            stopping = true;
            Monitor.PulseAll(gate);
        }

        signal.Set();
        if (Thread.CurrentThread != thread)
        {
            thread.Join();
            signal.Dispose();
        }
    }

    /// <summary>Waits until the thread has finished <paramref name="current"/>; what refused it, as an <see cref="AudioEdgeException"/>.</summary>
    private AudioEdgeException? Await(Step current)
    {
        lock (gate)
        {
            while (step == current)
            {
                Monitor.Wait(gate);
            }

            return refusal is null ? null
                : refusal as AudioEdgeException ?? new AudioEdgeException($"Windows refused the stream: {refusal.Message}");
        }
    }

    private void Run()
    {
        try
        {
            if (Attempt(Open, Step.Opened) && AwaitStart() && Attempt(StartClient, Step.Running))
            {
                PumpUntilStopped();
            }
        }
        finally
        {
            Release();
        }
    }

    private void Open()
    {
        Sample = EdgeSampleFormat.From(client.MixFormat);

        // Shared mode on the endpoint's own mix format; no stream category is set, so none is communications (S14).
        client.Initialize(AudioClientShareMode.Shared, AudioClientStreamFlags.EventCallback, buffer.Ticks, 0, client.MixFormat, Guid.Empty);
        client.SetEventHandle(signal.SafeWaitHandle.DangerousGetHandle());
        flow.Open(client, Sample);
    }

    private void StartClient()
    {
        flow.BeforeStart();
        client.Start();
    }

    /// <summary>Runs one step on this thread, then hands its outcome to the waiting caller.</summary>
    private bool Attempt(Action work, Step next)
    {
        Exception? refused = null;
        try
        {
            work();
        }
        catch (Exception failure) when (failure is COMException or AudioEdgeException)
        {
            refused = failure;
        }

        lock (gate)
        {
            refusal = refused;
            step = refused is null ? next : Step.Ended;
            Monitor.PulseAll(gate);
        }

        return refused is null;
    }

    private bool AwaitStart()
    {
        lock (gate)
        {
            while (step == Step.Opened && !stopping)
            {
                Monitor.Wait(gate);
            }

            if (stopping)
            {
                // A start that lost the race with Dispose is answered, never left waiting.
                refusal ??= new AudioEdgeException("The stream was disposed before it started.");
                step = Step.Ended;
                Monitor.PulseAll(gate);
            }

            return !stopping;
        }
    }

    private void PumpUntilStopped()
    {
        while (true)
        {
            signal.WaitOne(Wake);
            lock (gate)
            {
                if (stopping)
                {
                    return;
                }
            }

            if (!flow.Pump())
            {
                failed();
                return;
            }
        }
    }

    private void Release()
    {
        try
        {
            client.Stop();
        }
        catch (COMException)
        {
            // A stream never started, or whose endpoint went, has nothing to stop.
        }

        // Releases the services this thread got, then the client.
        client.Dispose();
    }
}
