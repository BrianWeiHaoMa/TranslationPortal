using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The stand-in at the Engines boundary (R8). Speech steps record what they were given and stay open until the check
/// ends them. Preparation succeeds immediately unless the check holds the next call.
/// </summary>
public class ScriptedEngine(EngineName name) : IEngine, IEngineReloads
{
    private readonly object gate = new();
    private readonly List<ScriptedStep> steps = [];
    private readonly Queue<ScriptedPreparation> nextPreparations = new();
    private int preparationCount;
    private int reloadCount;
    private bool setSwitchPending;
    private bool otherBuildsPending;
    private bool ready;
    private IReadOnlySet<Language> languages = new HashSet<Language> { Language.English, Language.Japanese, Language.MandarinChinese };

    public event Action? ReadinessChanged;

    public EngineName Name { get; } = name;

    public Action? ReadinessSampled { get; set; }

    public Action? ReadingLanguages { get; set; }

    public bool IsReady
    {
        get
        {
            bool sampled;
            lock (gate)
            {
                sampled = ready;
            }

            ReadinessSampled?.Invoke();
            return sampled;
        }
    }

    public IReadOnlySet<Language> Languages
    {
        get
        {
            ReadingLanguages?.Invoke();
            lock (gate)
            {
                return languages;
            }
        }
    }

    /// <summary>Every speech step asked for, in order, each with what it was given.</summary>
    public IReadOnlyList<ScriptedStep> Steps
    {
        get
        {
            lock (gate)
            {
                return [.. steps];
            }
        }
    }

    public int PreparationCount => Volatile.Read(ref preparationCount);

    /// <summary>Put before each voice's name, so two engines can offer voices of different names.</summary>
    public string VoicePrefix { get; init; } = "";

    /// <summary>How many synthetic voices to offer per language.</summary>
    public int VoiceCount { get; init; } = 2;

    /// <summary>How many synthetic voices to offer for a language, where it differs from <see cref="VoiceCount"/>.</summary>
    public IReadOnlyDictionary<Language, int> VoiceCounts { get; init; } = new Dictionary<Language, int>();

    public bool PreparesAutomatically
    {
        get
        {
            lock (gate)
            {
                return nextPreparations.Count == 0;
            }
        }
    }

    /// <summary>Controls the next prepare call at the engine boundary, including its work before returning a task.</summary>
    public ScriptedPreparation HoldPreparation(bool blockBeforeReturning = false)
    {
        var held = new ScriptedPreparation(blockBeforeReturning);
        lock (gate)
        {
            nextPreparations.Enqueue(held);
        }

        return held;
    }

    public void WaitForStep<TGiven>() =>
        ObservedChange.Wait(gate, () => steps.Any(step => step.IsOpen && step.Given is TGiven), $"The engine did not receive {typeof(TGiven).Name}.");

    public event Action? ReloadsChanged;

    public bool SetSwitchPending
    {
        get
        {
            lock (gate)
            {
                return setSwitchPending;
            }
        }
    }

    public bool ReloadPending
    {
        get
        {
            lock (gate)
            {
                return setSwitchPending || otherBuildsPending;
            }
        }
    }

    /// <summary>How many times Directions reloaded it.</summary>
    public int ReloadCount
    {
        get
        {
            lock (gate)
            {
                return reloadCount;
            }
        }
    }

    /// <summary>A reload brings in the chosen model set; the processing choice still waits for a release, as the local engine's does.</summary>
    public void Reload()
    {
        lock (gate)
        {
            reloadCount++;
            setSwitchPending = false;
        }

        ReloadsChanged?.Invoke();
    }

    /// <summary>
    /// What its loaded models would lag once chosen, telling whoever listens: another model set (<paramref name="set"/>), or
    /// another processing preference or a graphics-card attempt.
    /// </summary>
    public void PendReload(bool set)
    {
        lock (gate)
        {
            setSwitchPending |= set;
            otherBuildsPending |= !set;
        }

        ReloadsChanged?.Invoke();
    }

    /// <summary>Its loaded models released, as the composition's release does: nothing is left to reload.</summary>
    public void Unload()
    {
        lock (gate)
        {
            setSwitchPending = false;
            otherBuildsPending = false;
        }

        ReloadsChanged?.Invoke();
    }

    /// <summary>Makes it ready or not, telling whoever listens, as an engine does when its models arrive or its key goes.</summary>
    public void SetReady(bool isReady)
    {
        lock (gate)
        {
            ready = isReady;
        }

        ReadinessChanged?.Invoke();
    }

    public void SetLanguages(params Language[] offered)
    {
        lock (gate)
        {
            languages = new HashSet<Language>(offered);
        }

        ReadinessChanged?.Invoke();
    }

    /// <summary>Voices offered by name for a language, in place of the synthetic ones; the first is the default.</summary>
    public IReadOnlyDictionary<Language, IReadOnlyList<string>> NamedVoices { get; init; } = new Dictionary<Language, IReadOnlyList<string>>();

    public IReadOnlyList<string> Voices(Language language) => NamedVoices.TryGetValue(language, out var named)
        ? named
        : [.. Enumerable.Range(1, VoiceCounts.GetValueOrDefault(language, VoiceCount)).Select(n => VoiceName(language, n))];

    public string DefaultVoice(Language language) => NamedVoices.TryGetValue(language, out var named) ? named[0] : VoiceName(language, 1);

    public Task<StepResult<string>> Recognize(float[] samples, Language language, CancellationToken abandon) =>
        Open<string>(new RecognizeGiven(samples, language), abandon);

    public Task<StepResult<string>> Translate(
        string text, Language from, Language to, string context, IReadOnlyList<ConversationTurn> conversation, CancellationToken abandon) =>
        Open<string>(new TranslateGiven(text, from, to, context, conversation), abandon);

    public Task<StepResult<SynthesizedClip>> Synthesize(
        string text, Language language, string voice, CancellationToken abandon, string style = "", VoiceSpeed speed = VoiceSpeed.Normal) =>
        Open<SynthesizedClip>(new SynthesizeGiven(text, language, voice, style, speed), abandon);

    public Task<StepFailure?> Prepare(CancellationToken abandon)
    {
        Interlocked.Increment(ref preparationCount);
        ScriptedPreparation? held;
        lock (gate)
        {
            nextPreparations.TryDequeue(out held);
        }

        return held?.Begin(abandon) ?? Task.FromResult<StepFailure?>(null);
    }

    private string VoiceName(Language language, int number) => $"{VoicePrefix}{language.Name()}-voice-{number}";

    private Task<StepResult<T>> Open<T>(object given, CancellationToken abandon)
    {
        var step = new ScriptedStep<T>(given, abandon);
        lock (gate)
        {
            steps.Add(step);
            Monitor.PulseAll(gate);
        }

        return step.Result;
    }
}

/// <summary>One step asked of a <see cref="ScriptedEngine"/>: what it was given, and the means to end it.</summary>
public abstract class ScriptedStep(object given, CancellationToken abandon)
{
    public object Given { get; } = given;

    /// <summary>Whether the caller abandoned the step.</summary>
    public bool IsAbandoned => abandon.IsCancellationRequested;

    public abstract bool IsOpen { get; }

    public abstract void Fail(FailureCause cause, string sentence);
}

public sealed class ScriptedStep<T> : ScriptedStep
{
    // Continuations run as the check ends the step, so whatever the caller hands on is handed before the check goes on.
    private readonly TaskCompletionSource<StepResult<T>> completion = new();

    public ScriptedStep(object given, CancellationToken abandon)
        : base(given, abandon)
    {
    }

    public Task<StepResult<T>> Result => completion.Task;

    public override bool IsOpen => !completion.Task.IsCompleted;

    /// <summary>Ends the step with <paramref name="value"/>, served on <paramref name="servedOn"/> as the local engine says.</summary>
    public void Succeed(T value, LocalModelsHardware? servedOn = null) =>
        completion.SetResult(StepResult<T>.Done(value) with { ServedOn = servedOn });

    public override void Fail(FailureCause cause, string sentence) =>
        completion.SetResult(StepResult<T>.Failed(new StepFailure(cause, sentence)));
}

public sealed record RecognizeGiven(float[] Samples, Language Language);

public sealed record TranslateGiven(string Text, Language From, Language To, string Context, IReadOnlyList<ConversationTurn> Conversation);

public sealed record SynthesizeGiven(string Text, Language Language, string Voice, string Style = "", VoiceSpeed Speed = VoiceSpeed.Normal);

public sealed class ScriptedPreparation(bool blockBeforeReturning) : IDisposable
{
    private readonly TaskCompletionSource<CancellationToken> entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource releaseEntry = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<StepFailure?> result = new();

    public Task<CancellationToken> Entered => entered.Task;

    public void AllowReturn() => releaseEntry.TrySetResult();

    public void Finish(StepFailure? failure = null) => result.SetResult(failure);

    internal Task<StepFailure?> Begin(CancellationToken abandon)
    {
        entered.SetResult(abandon);
        if (blockBeforeReturning)
        {
            releaseEntry.Task.GetAwaiter().GetResult();
        }

        return result.Task;
    }

    public void Dispose()
    {
        AllowReturn();
        result.TrySetResult(null);
    }
}
