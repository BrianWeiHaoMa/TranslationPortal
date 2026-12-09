namespace TranslationPortal.Engines;

/// <summary>Why an engine step failed: <c>no speech</c>, <c>provider unreachable</c>, <c>key rejected</c>, or <c>engine error</c>.</summary>
public enum FailureCause
{
    NoSpeech,
    ProviderUnreachable,
    KeyRejected,
    EngineError,
}

/// <summary>A step's failure: its one cause, and one sentence for the transcript that quotes nothing of the utterance.</summary>
public sealed record StepFailure(FailureCause Cause, string Sentence)
{
    internal static readonly StepFailure EngineStopped = new(FailureCause.EngineError, "The engine stopped with an error.");
}

/// <summary>How a step ended: its value, or its failure; exactly one is set.</summary>
public sealed record StepResult<T>
{
    private StepResult(T? value, StepFailure? failure)
    {
        Value = value;
        Failure = failure;
    }

    public T? Value { get; }

    public StepFailure? Failure { get; }

    /// <summary>Where the local engine's models served the step; null for a step no graphics card could serve, and for a cloud engine.</summary>
    public LocalModelsHardware? ServedOn { get; init; }

    public static StepResult<T> Done(T value) =>
        new(value ?? throw new ArgumentNullException(nameof(value)), null);

    public static StepResult<T> Failed(StepFailure failure) =>
        new(default, failure ?? throw new ArgumentNullException(nameof(failure)));
}

/// <summary>Which way an utterance went: from the user's microphone to the call, or from the call to the user.</summary>
public enum Direction
{
    Outgoing,
    Incoming,
}

/// <summary>One utterance of the recent conversation as an engine is given it: its direction, its recognized text, and its translated text if it has one.</summary>
public sealed record ConversationTurn(Direction Direction, string RecognizedText, string? TranslatedText);

/// <summary>What <see cref="IEngine.Synthesize"/> returns: the whole clip, mono 32-bit float samples at their rate.</summary>
public sealed record SynthesizedClip(float[] Samples, int SampleRate);
