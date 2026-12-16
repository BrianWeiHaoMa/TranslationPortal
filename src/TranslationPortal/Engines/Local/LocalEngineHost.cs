using System.Diagnostics;
using System.Text;

namespace TranslationPortal.Engines;

/// <summary>
/// The engine host as the local engine drives it (Composition Engines): one child process at a time, spoken to over its
/// standard input and output (<see cref="EngineHostWire"/>), with the recognition and translation models loaded in
/// <see cref="Prepare"/>. Its exit fails every step it held, and a host that was serving is replaced and loaded at once;
/// a step that arrives during a load waits for it and fails with its cause. After <see cref="Shutdown"/> none starts.
/// </summary>
internal sealed partial class LocalEngineHost
{
    internal static readonly StepFailure CouldNotStart = new(FailureCause.EngineError, "The local engine could not start.");
    internal static readonly StepFailure CouldNotLoad = new(FailureCause.EngineError, "The local engine could not load its models.");
    internal static readonly StepFailure StepError = new(FailureCause.EngineError, "The local engine could not recognize the utterance.");
    internal static readonly StepFailure TranslationError = new(FailureCause.EngineError, "The local engine could not translate the utterance.");
    internal static readonly StepFailure DoesNotFit = new(
        FailureCause.EngineError, "The utterance, the profile's context and conversation memory are too long for the local engine to translate together.");
    internal static readonly StepFailure SynthesisError = new(FailureCause.EngineError, "The local engine could not voice the translation.");
    internal static readonly StepFailure ReplyUnended = new(FailureCause.EngineError, "The local engine's translation did not end.");
    internal static readonly StepFailure NoSpeech = new(FailureCause.NoSpeech, "No words were recognized.");
    internal static readonly StepFailure BeingRemoved = new(FailureCause.EngineError, "The local models are being removed.");

    // Whisper stops an abandoned recognition only between its 30-second windows; past this the host is replaced instead.
    private static readonly TimeSpan DefaultAbandonGrace = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DefaultExitWait = TimeSpan.FromSeconds(5);

    private readonly string hostPath;
    private readonly Action contain;
    private readonly TimeSpan exitWait;
    private readonly TimeSpan abandonGrace;
    private readonly EngineHostBuilds builds = new();
    private readonly object gate = new();
    private Task<Loaded>? loading;
    private HostProcess? current;
    private Task stopping = Task.CompletedTask;
    private readonly Dictionary<long, Asked> inFlight = [];
    private readonly HashSet<HostProcess> live = [];
    private bool contained;
    private bool shutDown;
    private bool removing;
    private long nextId;
    private HostModels models;
    private long generation;

    /// <param name="hostPath">The host's executable.</param>
    /// <param name="recognitionModel">The recognition model's path, which the host loads.</param>
    /// <param name="translationModel">The translation model's path, which the host loads beside it, if any.</param>
    /// <param name="contain">Run once, before the first host starts: puts this process in its job and excludes the host from crash reports.</param>
    /// <param name="abandonGrace">How long an abandoned step may take to stop before its host is replaced.</param>
    /// <param name="voice">The voice model's path and each voice's, which the host loads beside them, if any.</param>
    /// <param name="exitWait">How long an ended host may take to exit before the next start fails instead.</param>
    internal LocalEngineHost(
        string hostPath, string recognitionModel, string? translationModel, Action contain, TimeSpan? abandonGrace = null, LocalVoiceFiles? voice = null,
        TimeSpan? exitWait = null)
    {
        models = new(recognitionModel, translationModel, voice);
        this.hostPath = hostPath;
        this.contain = contain;
        this.abandonGrace = abandonGrace ?? DefaultAbandonGrace;
        this.exitWait = exitWait ?? DefaultExitWait;
    }

    /// <summary>The run's memory of which builds its hosts load.</summary>
    internal EngineHostBuilds Builds => builds;

    /// <summary>Ends once a host has loaded the models (null), or in the load's failure.</summary>
    internal async Task<StepFailure?> Prepare(CancellationToken abandon) => (await Load(abandon).ConfigureAwait(false)).Failure;

    /// <summary>The words in <paramref name="samples"/>, recognized in <paramref name="language"/>, which the host is told.</summary>
    internal async Task<StepResult<string>> Recognize(float[] samples, Language language, CancellationToken abandon)
    {
        var encoded = EngineHostWire.Samples(samples);
        var stepped = await Step(id => new EngineHostRequest(id, EngineHostWire.Recognize, Language: language.Name(), Samples: encoded), abandon)
            .ConfigureAwait(false);
        return stepped switch
        {
            { Failure: { } failure } => StepResult<string>.Failed(failure),
            { Answer.Text: { } text } => StepResult<string>.Done(text) with { ServedOn = stepped.ServedOn },
            { Answer.Cause: EngineHostWire.Causes.NoSpeech } => StepResult<string>.Failed(NoSpeech),
            _ => StepResult<string>.Failed(StepError),
        };
    }

    /// <summary>
    /// <paramref name="text"/> in <paramref name="to"/>, translated by the host given the whole context and conversation,
    /// in order; a request that does not fit fails (Composition Engines).
    /// </summary>
    internal async Task<StepResult<string>> Translate(
        string text, Language from, Language to, string context, IReadOnlyList<ConversationTurn> conversation, CancellationToken abandon)
    {
        var turns = conversation.Select(turn => new EngineHostTurn(
            turn.Direction == Direction.Outgoing ? EngineHostTurn.Outgoing : EngineHostTurn.Incoming, turn.RecognizedText, turn.TranslatedText)).ToList();
        var stepped = await Step(id => new EngineHostRequest(
                id, EngineHostWire.Translate, Text: text, From: from.Name(), To: to.Name(), Context: context, Conversation: turns), abandon)
            .ConfigureAwait(false);
        return stepped switch
        {
            { Failure: { } failure } => StepResult<string>.Failed(failure),
            { Answer.Text: { } translated } => StepResult<string>.Done(translated) with { ServedOn = stepped.ServedOn },
            { Answer.Cause: EngineHostWire.Causes.DoesNotFit } => StepResult<string>.Failed(DoesNotFit),
            { Answer.Cause: EngineHostWire.Causes.ReplyUnended } => StepResult<string>.Failed(ReplyUnended),
            _ => StepResult<string>.Failed(TranslationError),
        };
    }

    /// <summary>
    /// <paramref name="text"/> spoken by the host in <paramref name="voice"/>, one of <paramref name="language"/>'s, as one
    /// whole clip at the voice model's rate, at <paramref name="speed"/>.
    /// </summary>
    internal async Task<StepResult<SynthesizedClip>> Synthesize(string text, Language language, string voice, VoiceSpeed speed, CancellationToken abandon)
    {
        if (!LocalVoices.Of(language).Contains(voice) || !Enum.IsDefined(speed))
        {
            return StepResult<SynthesizedClip>.Failed(SynthesisError);
        }

        return await Step(id => SynthesisRequest(id, text, language, voice, speed), abandon)
            .ConfigureAwait(false) switch
        {
            { Failure: { } failure } => StepResult<SynthesizedClip>.Failed(failure),
            { Answer: { Samples: { } samples, SampleRate: { } rate } } => StepResult<SynthesizedClip>.Done(new(EngineHostWire.Samples(samples), rate)),
            _ => StepResult<SynthesizedClip>.Failed(SynthesisError),
        };
    }

    /// <summary>The request asking the host to speak <paramref name="text"/> at <paramref name="speed"/>'s factor (S11).</summary>
    internal static EngineHostRequest SynthesisRequest(long id, string text, Language language, string voice, VoiceSpeed speed) =>
        new(id, EngineHostWire.Synthesize, Language: language.Name(), Text: text, Voice: voice, Speed: speed.Factor());

    /// <summary>The host's answer to the request <paramref name="ask"/> builds, with where that host runs, or the failure that ended the step without one.</summary>
    private async Task<(EngineHostAnswer? Answer, StepFailure? Failure, LocalModelsHardware? ServedOn)> Step(Func<long, EngineHostRequest> ask, CancellationToken abandon)
    {
        while (true)
        {
            // Never held by a host that may be killed to stop an abandoned step: its exit would fail this one too. A step
            // abandoned so recently that its own stop has not begun is stopped from here.
            Task stopped;
            lock (gate)
            {
                foreach (var asked in inFlight.Values.Where(asked => asked.Abandon.IsCancellationRequested).ToList())
                {
                    Stop(asked);
                }

                stopped = stopping;
            }

            await stopped.WaitAsync(abandon).ConfigureAwait(false);
            var loaded = await Load(abandon).ConfigureAwait(false);
            if (loaded.Failure is not null)
            {
                return (null, loaded.Failure, null);
            }

            var (sent, answer) = await Ask(loaded.Host!, ask(NextId()), abandon).ConfigureAwait(false);
            if (!sent)
            {
                // Its host exited before this was sent, so it held nothing of it: the next load replaces that host.
                continue;
            }

            return answer is null ? (null, StepFailure.EngineStopped, null) : (answer, null, loaded.Host!.Placement);
        }
    }

    /// <summary>
    /// Ends every host still running, the serving one and any a reload left draining, and lets none start afterwards;
    /// every step they held fails. A second call ends only a host still running.
    /// </summary>
    internal void Shutdown()
    {
        List<HostProcess> ending;
        lock (gate)
        {
            shutDown = true;
            ending = DetachAll();
        }

        // Loaded or still loading, each is killed; its exit fails every step it held.
        foreach (var host in ending)
        {
            host.End();
        }

        Task.WhenAll(ending.Select(host => host.Ended)).Wait(exitWait);
        Publish();
    }

    /// <summary>
    /// Ends every host this engine started and waits for each to exit, so none holds a model file open: false when one
    /// had not exited within the wait. Until <see cref="AllowStarts"/>, none starts and every step fails with <see cref="BeingRemoved"/>.
    /// </summary>
    internal async Task<bool> EndForRemoval()
    {
        List<HostProcess> ending;
        lock (gate)
        {
            removing = true;
            ending = DetachAll();
        }

        foreach (var host in ending)
        {
            host.End();
        }

        Publish();
        return await Exited(ending).ConfigureAwait(false);
    }

    /// <summary>Hosts may start again, for the next step, after <see cref="EndForRemoval"/>.</summary>
    internal void AllowStarts()
    {
        lock (gate)
        {
            removing = false;
        }
    }

    // Under the gate. Every host still running, the current one and any a reload left draining, to be ended and waited for.
    private List<HostProcess> DetachAll()
    {
        List<HostProcess> running = [.. live];
        Detach();
        return running;
    }

    // Under the gate. The current host stops being current, so its exit starts no replacement and the next load starts anew.
    private HostProcess? Detach()
    {
        var host = current;
        current = null;
        loading = null;
        generation++;
        return host;
    }

    private long NextId() => Interlocked.Increment(ref nextId);

    /// <summary>
    /// The load serving the next step: the current one, or a new one when there is none, the last one failed, or its host
    /// has exited since (an exit that raced the load's answer is not replaced at once).
    /// </summary>
    private Task<Loaded> Load(CancellationToken abandon)
    {
        Task<Loaded> load;
        lock (gate)
        {
            if (shutDown)
            {
                return Task.FromResult(new Loaded(null, StepFailure.EngineStopped));
            }

            if (removing)
            {
                return Task.FromResult(new Loaded(null, BeingRemoved));
            }

            // An abandoned call reaching here after a release would otherwise start a host nobody needs.
            if (abandon.IsCancellationRequested)
            {
                return Task.FromCanceled<Loaded>(abandon);
            }

            if (loading is null ||
                (loading is { IsCompletedSuccessfully: true, Result: var done } && (done.Failure is not null || done.Host!.HasExited)))
            {
                loading = StartLoad();
            }

            load = loading;
        }

        return load.WaitAsync(abandon);
    }

    // Under the gate. Null when the host could not start.
    private HostProcess? StartHost()
    {
        HostProcess host;
        try
        {
            if (!contained)
            {
                contain();
                contained = true;
            }

            host = HostProcess.Start(hostPath, builds.Launch(), OnExited);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return null;
        }

        current = host;
        host.Models = models;
        // Kept until the process has exited, not merely its output ended: until then it may still hold a model file open.
        live.Add(host);
        _ = host.Ended.ContinueWith(_ =>
        {
            lock (gate)
            {
                live.Remove(host);
            }
        }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        return host;
    }

    private async Task<Loaded> LoadOn(HostProcess host)
    {
        // The files recorded at its start, which a removal judges it by.
        var (recognitionModel, translationModel, voice) = host.Models!;
        var (_, answer) = await Ask(
            host, new EngineHostRequest(
                NextId(), EngineHostWire.Load, RecognitionModel: recognitionModel, TranslationModel: translationModel,
                VoiceModel: voice?.Model, Voices: voice?.Model is null ? null : voice.Voices,
                RequireCard: host.Launch.CardAllowed ? true : null),
            CancellationToken.None).ConfigureAwait(false);
        if (host.Launch.CardAllowed && !EngineHostBuilds.ServedOnCard(answer, translationModel is not null))
        {
            return await LoadOnCpu(host, answer).ConfigureAwait(false);
        }

        if (answer is { Cause: null })
        {
            // Stamped on the host, so each step it serves says where it ran, whatever later hosts load.
            host.Placement = builds.Served(host.Launch, onCard: host.Launch.CardAllowed);
            host.Serving = true;
            return new Loaded(host, null);
        }

        host.End();
        return new Loaded(null, answer is null ? StepFailure.EngineStopped : CouldNotLoad);
    }

    /// <summary>
    /// After a load with the card allowed answered that the card did not serve, or its host exited before answering (a
    /// CUDA error can end the process, S10): the run settles on the CPU builds, that host ends, and a host on the CPU
    /// builds loads in its place, within the same load. A library keeps the build it first loaded for the life of its
    /// process, so the host that tried the card is not reused. A host this process had already ended, by a removal,
    /// <see cref="Shutdown"/> or an abandoned step's kill, settles nothing, and its load fails.
    /// </summary>
    private async Task<Loaded> LoadOnCpu(HostProcess tried, EngineHostAnswer? answer)
    {
        bool settled;
        bool stillCurrent;
        long started;
        lock (gate)
        {
            // The run's one commit point: only an end this process did not cause is the card failing. A removal or
            // shutdown that came after the host had already died does not undo that.
            settled = !tried.EndedHere;
            if (settled)
            {
                builds.SettleOnCpu(tried.Launch, answer);
            }

            stillCurrent = current == tried;
            started = generation;
            if (stillCurrent)
            {
                // No longer current while its CPU replacement waits for its exit, so OnExited's Publish does not report
                // a reload pending for a host already being replaced; generation guards release, removal or shutdown.
                current = null;
            }
        }

        // Ended first, so the two never hold the models, or the card's memory, at once.
        tried.End();
        var exited = await Exited([tried]).ConfigureAwait(false);
        HostProcess? next;
        lock (gate)
        {
            if (!settled || !stillCurrent || !exited || generation != started || shutDown || removing)
            {
                return new Loaded(null, removing ? BeingRemoved : StepFailure.EngineStopped);
            }

            next = StartHost();
        }

        return next is null ? new Loaded(null, CouldNotStart) : await LoadOn(next).ConfigureAwait(false);
    }

    /// <summary>Whether <paramref name="request"/> was sent, and its answer: null once the host has exited without one.</summary>
    private async Task<(bool Sent, EngineHostAnswer? Answer)> Ask(HostProcess host, EngineHostRequest request, CancellationToken abandon)
    {
        // Counted before it is sent, so a reload's drain waits for it (EngineHostHandoff.cs).
        lock (gate)
        {
            host.Asking++;
        }

        Asked? asked = null;
        try
        {
            if (host.Send(request) is not { } answer)
            {
                return (false, null);
            }

            asked = new Asked(host, request.Id, answer, abandon);
            lock (gate)
            {
                inFlight[request.Id] = asked;
            }

            return (true, await answer.WaitAsync(abandon).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (abandon.IsCancellationRequested && asked is not null)
        {
            lock (gate)
            {
                Stop(asked);
            }

            throw;
        }
        finally
        {
            lock (gate)
            {
                inFlight.Remove(request.Id);
                Answered(host);
            }
        }
    }

    // Under the gate. Once per abandoned step, and off the abandoning thread: writing to the host can wait on a host that
    // has stopped reading.
    private void Stop(Asked asked)
    {
        if (!asked.Stopping)
        {
            asked.Stopping = true;
            stopping = Task.WhenAll(stopping, Task.Run(() => StopAbandoned(asked.Host, asked.Id, asked.Answer)));
        }
    }

    /// <summary>
    /// Asks the host to stop the step, and kills the host if it has not stopped within the grace. Its exit then fails the
    /// other steps it held, as any exit does, and a new host is loaded at once. Ends once either has happened.
    /// </summary>
    private async Task StopAbandoned(HostProcess host, long id, Task<EngineHostAnswer?> abandoned)
    {
        var grace = Task.Delay(abandonGrace);
        _ = host.Send(new EngineHostRequest(id, EngineHostWire.Abandon));
        if (await Task.WhenAny(abandoned, grace).ConfigureAwait(false) != abandoned)
        {
            host.End();
            // Its exit handled, so the next step goes to the host that replaces it.
            await Exited([host]).ConfigureAwait(false);
        }
    }

    private sealed record Loaded(HostProcess? Host, StepFailure? Failure);

    /// <summary>A step sent to a host and not yet answered, with the token that abandons it.</summary>
    private sealed class Asked(HostProcess host, long id, Task<EngineHostAnswer?> answer, CancellationToken abandon)
    {
        internal HostProcess Host => host;

        internal long Id => id;

        internal Task<EngineHostAnswer?> Answer => answer;

        internal CancellationToken Abandon => abandon;

        internal bool Stopping { get; set; }
    }

    /// <summary>One host process and the requests it holds.</summary>
    private sealed class HostProcess
    {
        private readonly Process process;
        private readonly Action<HostProcess> exited;
        private readonly Dictionary<long, TaskCompletionSource<EngineHostAnswer?>> held = [];
        private readonly object writing = new();
        private readonly TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool hasExited;
        private bool endedHere;

        private HostProcess(Process process, Action<HostProcess> exited)
        {
            this.process = process;
            this.exited = exited;
        }

        /// <summary>Ends once the process has exited.</summary>
        internal Task Ended => ended.Task;

        /// <summary>Has loaded the models.</summary>
        internal volatile bool Serving;

        /// <summary>Under the engine's gate: the files it was started to load, the steps being sent or awaited on it, and a drain's end.</summary>
        internal HostModels? Models;
        internal int Asking;
        internal TaskCompletionSource? Drained;

        /// <summary>What it was started with.</summary>
        internal HostLaunch Launch { get; private init; } = null!;

        /// <summary>Where it runs, set before its load's result is handed to any step.</summary>
        internal LocalModelsHardware? Placement;

        internal bool HasExited
        {
            get
            {
                lock (held)
                {
                    return hasExited;
                }
            }
        }

        internal static HostProcess Start(string path, HostLaunch launch, Action<HostProcess> exited)
        {
            var start = new ProcessStartInfo(path, launch.HostArguments)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = new UTF8Encoding(false),
                WorkingDirectory = Path.GetDirectoryName(path),
            };
            var process = Process.Start(start) ?? throw new InvalidOperationException("The engine host did not start.");
            var host = new HostProcess(process, exited) { Launch = launch };
            // Read and dropped, so a full error pipe never stops the host; nothing of it is kept (R4).
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            _ = Task.Run(host.ReadAnswers);
            return host;
        }

        /// <summary>
        /// Null when the host had already exited and nothing was sent; otherwise the answer to <paramref name="request"/>,
        /// which is null once the host exits without one.
        /// </summary>
        internal Task<EngineHostAnswer?>? Send(EngineHostRequest request)
        {
            var answer = new TaskCompletionSource<EngineHostAnswer?>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (held)
            {
                if (hasExited)
                {
                    return null;
                }

                if (request.Op != EngineHostWire.Abandon)
                {
                    held[request.Id] = answer;
                }
            }

            // Apart from the held requests, so answers are taken while a long request is written.
            lock (writing)
            {
                try
                {
                    process.StandardInput.WriteLine(EngineHostWire.Line(request));
                    process.StandardInput.Flush();
                }
                catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
                {
                    // The host is gone; its standard output ending answers every held request.
                }
            }

            return answer.Task;
        }

        /// <summary>Was ended by this process (<see cref="End"/>) before it had exited, so its exit says nothing of the card.</summary>
        internal bool EndedHere
        {
            get
            {
                lock (held)
                {
                    return endedHere;
                }
            }
        }

        /// <summary>Ends the process on this process's own account: a removal, a shutdown, an abandoned step, a failed load.</summary>
        internal void End()
        {
            lock (held)
            {
                // A process already gone when this is called ended on its own account, though its output's end is still unread.
                endedHere |= !hasExited && !process.HasExited;
            }

            Kill();
        }

        private void Kill()
        {
            try
            {
                process.Kill();
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // Already exited.
            }
        }

        private async Task ReadAnswers()
        {
            try
            {
                while (await process.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
                {
                    if (EngineHostWire.ReadAnswer(line) is not { } answer)
                    {
                        continue;
                    }

                    TaskCompletionSource<EngineHostAnswer?>? waiting;
                    lock (held)
                    {
                        if (held.Remove(answer.Id, out waiting))
                        {
                            waiting.SetResult(answer);
                        }
                    }
                }
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                // The channel broke: the host is treated as exited.
            }

            Kill();
            List<TaskCompletionSource<EngineHostAnswer?>> unanswered;
            lock (held)
            {
                hasExited = true;
                unanswered = [.. held.Values];
                held.Clear();
            }

            exited(this);
            foreach (var waiting in unanswered)
            {
                waiting.SetResult(null);
            }

            process.WaitForExit();
            process.Dispose();
            ended.SetResult();
        }
    }
}
