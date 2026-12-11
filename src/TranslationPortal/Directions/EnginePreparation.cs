using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>Runs engine preparation away from Directions, including any work before the engine returns its task.</summary>
internal sealed class EnginePreparation
{
    private readonly CancellationTokenSource abandon = new();

    public void Start(IEngine engine, Func<Action, bool> handBack, Action<StepFailure?> completed) =>
        Start(engine, abandon.Token, handBack, completed);

    public void Abandon() => _ = abandon.CancelAsync();

    public static void Start(IEngine engine, CancellationToken abandon, Func<Action, bool> handBack, Action<StepFailure?> completed)
    {
        // Run preparation on its own background thread so ThreadPool load cannot stall engine startup or switches.
        var thread = new Thread(() => RunPreparation(engine, abandon, handBack, completed))
        {
            IsBackground = true,
            Name = "TranslationPortal.EnginePreparation",
        };
        thread.Start();
    }

    private static void RunPreparation(IEngine engine, CancellationToken abandon, Func<Action, bool> handBack, Action<StepFailure?> completed)
    {
        Task<StepFailure?> task;
        try
        {
            abandon.ThrowIfCancellationRequested();
            task = engine.Prepare(abandon);
        }
        catch (Exception thrown) when (thrown is not OutOfMemoryException)
        {
            Deliver(abandon, handBack, completed, StepFailure.EngineStopped);
            return;
        }

        if (task.IsCompleted)
        {
            Deliver(abandon, handBack, completed, ResultOf(task));
            return;
        }

        _ = task.ContinueWith(
            finished => Deliver(abandon, handBack, completed, ResultOf(finished)),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static StepFailure? ResultOf(Task<StepFailure?> task) =>
        task.IsCompletedSuccessfully ? task.Result : StepFailure.EngineStopped;

    private static void Deliver(CancellationToken abandon, Func<Action, bool> handBack, Action<StepFailure?> completed, StepFailure? failure)
    {
        if (!abandon.IsCancellationRequested)
        {
            handBack(() =>
            {
                if (!abandon.IsCancellationRequested)
                {
                    completed(failure);
                }
            });
        }
    }
}

/// <summary>A preparation failure belongs to one utterance. Later utterances stamped with this result may retry.</summary>
internal sealed class FailedPreparation(StepFailure initialFailure)
{
    private StepFailure? failure = initialFailure;

    public bool Recovered { get; set; }

    /// <summary>Whether the failure still waits for an utterance to meet it.</summary>
    public bool Pending => failure is not null;

    public StepFailure? TakeFailure()
    {
        var taken = failure;
        failure = null;
        return taken;
    }
}
