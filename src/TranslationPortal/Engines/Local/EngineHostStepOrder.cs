namespace TranslationPortal.Engines;

/// <summary>
/// Preserves local-engine step ordering without inserting timer waits (TECHNICAL_SPECIFICATION G5): <c>recognize</c>
/// submissions preserve their caller order into the host process, and completed speech steps are delivered to callers'
/// synchronous continuations in the exact order the host answered them, so an earlier-completed incoming recognition is
/// posted to Directions' thread before a later-completed outgoing recognition snapshots the recent conversation.
/// </summary>
internal sealed partial class LocalEngineHost
{
    private readonly OrderedActionQueue answerDelivery = new();
    private readonly object recognizeSendGate = new();
    private Task recognizeSendTail = Task.CompletedTask;

    /// <summary>
    /// Runs one speech step off the caller's thread and delivers its mapped <see cref="StepResult{T}"/> through
    /// <see cref="answerDelivery"/> in the order the host answered it.
    /// </summary>
    private Task<StepResult<T>> StepOrdered<T>(
        Func<long, EngineHostRequest> buildRequest,
        Func<EngineHostAnswer?, StepFailure?, LocalModelsHardware?, StepResult<T>> map,
        CancellationToken abandon,
        bool preserveSendOrder = false)
    {
        if (abandon.IsCancellationRequested)
        {
            return Task.FromCanceled<StepResult<T>>(abandon);
        }

        // Default options let Directions' ExecuteSynchronously continuation post directly onto DirectionsThread inside
        // answerDelivery before the next host answer is delivered.
        var done = new TaskCompletionSource<StepResult<T>>();
        Task? previousSend = null;
        TaskCompletionSource? releaseNextSend = null;
        if (preserveSendOrder)
        {
            releaseNextSend = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (recognizeSendGate)
            {
                previousSend = recognizeSendTail;
                recognizeSendTail = releaseNextSend.Task;
            }
        }

        _ = Task.Run(() => DispatchOrderedAsync(buildRequest, map, done, abandon, previousSend, releaseNextSend));
        return done.Task;
    }

    private async Task DispatchOrderedAsync<T>(
        Func<long, EngineHostRequest> buildRequest,
        Func<EngineHostAnswer?, StepFailure?, LocalModelsHardware?, StepResult<T>> map,
        TaskCompletionSource<StepResult<T>> done,
        CancellationToken abandon,
        Task? previousSend,
        TaskCompletionSource? releaseNextSend)
    {
        try
        {
            if (previousSend is not null)
            {
                await previousSend.WaitAsync(abandon).ConfigureAwait(false);
            }

            while (true)
            {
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
                    var failure = loaded.Failure;
                    answerDelivery.Enqueue(() => done.TrySetResult(map(null, failure, null)));
                    return;
                }

                var host = loaded.Host!;
                var request = buildRequest(NextId());
                abandon.ThrowIfCancellationRequested();
                if (TrySendOrdered(host, request, map, done, abandon))
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (abandon.IsCancellationRequested)
        {
            done.TrySetCanceled(abandon);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            answerDelivery.Enqueue(() => done.TrySetException(error));
        }
        finally
        {
            releaseNextSend?.TrySetResult();
        }
    }

    private bool TrySendOrdered<T>(
        HostProcess host,
        EngineHostRequest request,
        Func<EngineHostAnswer?, StepFailure?, LocalModelsHardware?, StepResult<T>> map,
        TaskCompletionSource<StepResult<T>> done,
        CancellationToken abandon)
    {
        // Counted before it is sent, so a reload's drain waits for it (EngineHostHandoff.cs).
        lock (gate)
        {
            host.Asking++;
        }

        var state = new OrderedStepState();
        Task<EngineHostAnswer?>? answerTask;
        try
        {
            answerTask = host.Send(request, answer => DeliverAnswer(host, request.Id, state, answer, map, done, abandon));
        }
        catch
        {
            lock (gate)
            {
                Answered(host);
            }

            throw;
        }

        if (answerTask is null)
        {
            lock (gate)
            {
                Answered(host);
            }

            return false;
        }

        lock (gate)
        {
            if (!state.Settled)
            {
                state.Asked = new Asked(host, request.Id, answerTask, abandon);
                inFlight[request.Id] = state.Asked;
            }
        }

        var registration = abandon.Register(() => CancelOrdered(host, request.Id, state, done, abandon));
        bool disposeNow;
        lock (gate)
        {
            state.Registration = registration;
            disposeNow = state.Settled;
        }

        if (disposeNow)
        {
            registration.Dispose();
        }

        return true;
    }

    private void DeliverAnswer<T>(
        HostProcess host,
        long requestId,
        OrderedStepState state,
        EngineHostAnswer? answer,
        Func<EngineHostAnswer?, StepFailure?, LocalModelsHardware?, StepResult<T>> map,
        TaskCompletionSource<StepResult<T>> done,
        CancellationToken abandon)
    {
        CancellationTokenRegistration registration;
        lock (gate)
        {
            if (state.Settled)
            {
                return;
            }

            state.Settled = true;
            if (state.Asked is not null)
            {
                inFlight.Remove(requestId);
            }

            registration = state.Registration;
            Answered(host);
        }

        registration.Dispose();
        if (abandon.IsCancellationRequested)
        {
            done.TrySetCanceled(abandon);
            return;
        }

        StepResult<T> result;
        try
        {
            result = answer is null ? map(null, StepFailure.EngineStopped, null) : map(answer, null, host.Placement);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            result = map(null, StepFailure.EngineStopped, null);
        }

        done.TrySetResult(result);
    }

    private void CancelOrdered<T>(
        HostProcess host,
        long requestId,
        OrderedStepState state,
        TaskCompletionSource<StepResult<T>> done,
        CancellationToken abandon)
    {
        lock (gate)
        {
            if (state.Settled)
            {
                return;
            }

            state.Settled = true;
            if (state.Asked is { } current)
            {
                Stop(current);
                inFlight.Remove(requestId);
            }

            Answered(host);
        }

        done.TrySetCanceled(abandon);
    }

    private sealed class OrderedStepState
    {
        internal bool Settled;
        internal Asked? Asked;
        internal CancellationTokenRegistration Registration;
    }

    /// <summary>Runs queued callbacks strictly one at a time in FIFO order without blocking callers or retaining task chains.</summary>
    private sealed class OrderedActionQueue
    {
        private readonly object gate = new();
        private readonly Queue<Action> pending = [];
        private bool draining;

        internal void Enqueue(Action work)
        {
            bool start;
            lock (gate)
            {
                pending.Enqueue(work);
                start = !draining;
                draining = true;
            }

            if (start)
            {
                _ = Task.Run(Drain);
            }
        }

        private void Drain()
        {
            while (true)
            {
                Action next;
                lock (gate)
                {
                    if (pending.Count == 0)
                    {
                        draining = false;
                        return;
                    }

                    next = pending.Dequeue();
                }

                try
                {
                    next();
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    // Keep draining later answers if one callback throws.
                }
            }
        }
    }
}
