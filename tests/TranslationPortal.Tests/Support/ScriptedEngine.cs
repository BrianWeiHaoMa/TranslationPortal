using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The stand-in at the Engines boundary (R8). A check makes it ready or not and sets its languages; every step it is
/// asked for is recorded with what it was given and stays open until the check ends it in a result or a failure, so
/// several steps, of several utterances or of an engine no longer selected, can be open at once.
/// </summary>
public sealed class ScriptedEngine(EngineName name) : IEngine
{
    private readonly object gate = new();
    private readonly List<ScriptedStep> steps = [];
    private bool ready;
    private IReadOnlySet<Language> languages = new HashSet<Language> { Language.English, Language.Japanese, Language.MandarinChinese };

    public event Action? ReadinessChanged;

    public EngineName Name { get; } = name;

    public bool IsReady
    {
        get
        {
            lock (gate)
            {
                return ready;
            }
        }
    }

    public IReadOnlySet<Language> Languages
    {
        get
        {
            lock (gate)
            {
                return languages;
            }
        }
    }

    /// <summary>Every step asked for, in order, each with what it was given.</summary>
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

    public IReadOnlyList<string> Voices(Language language) => [VoiceName(language, 1), VoiceName(language, 2)];

    public string DefaultVoice(Language language) => VoiceName(language, 1);

    public Task<StepResult<string>> Recognize(float[] samples, Language language, CancellationToken abandon) =>
        Open<string>(new RecognizeGiven(samples, language), abandon);

    public Task<StepResult<string>> Translate(
        string text, Language from, Language to, string context, IReadOnlyList<ConversationTurn> conversation, CancellationToken abandon) =>
        Open<string>(new TranslateGiven(text, from, to, context, [.. conversation]), abandon);

    public Task<StepResult<SynthesizedClip>> Synthesize(string text, Language language, string voice, CancellationToken abandon) =>
        Open<SynthesizedClip>(new SynthesizeGiven(text, language, voice), abandon);

    public async Task<StepFailure?> Prepare(CancellationToken abandon)
    {
        var result = await Open<bool>(new PrepareGiven(), abandon);
        return result.Failure;
    }

    private static string VoiceName(Language language, int number) => $"{language.Name()}-voice-{number}";

    private Task<StepResult<T>> Open<T>(object given, CancellationToken abandon)
    {
        var step = new ScriptedStep<T>(given, abandon);
        lock (gate)
        {
            steps.Add(step);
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

    public void Succeed(T value) => completion.SetResult(StepResult<T>.Done(value));

    public override void Fail(FailureCause cause, string sentence) =>
        completion.SetResult(StepResult<T>.Failed(new StepFailure(cause, sentence)));
}

public sealed record RecognizeGiven(float[] Samples, Language Language);

public sealed record TranslateGiven(string Text, Language From, Language To, string Context, ConversationTurn[] Conversation);

public sealed record SynthesizeGiven(string Text, Language Language, string Voice);

public sealed record PrepareGiven;
