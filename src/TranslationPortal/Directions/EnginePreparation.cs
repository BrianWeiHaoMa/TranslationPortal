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
        _ = Task.Run(async () =>
        {
            StepFailure? failure;
            try
            {
                abandon.ThrowIfCancellationRequested();
                failure = await engine.Prepare(abandon).ConfigureAwait(false);
            }
            catch (Exception thrown) when (thrown is not OutOfMemoryException)
            {
                failure = StepFailure.EngineStopped;
            }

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
        });
    }
}

/// <summary>A preparation failure belongs to one utterance. Later utterances stamped with this result may retry.</summary>
internal sealed class FailedPreparation(StepFailure initialFailure)
{
    private StepFailure? failure = initialFailure;

    public bool Recovered { get; set; }

    public StepFailure? TakeFailure()
    {
        var taken = failure;
        failure = null;
        return taken;
    }
}
