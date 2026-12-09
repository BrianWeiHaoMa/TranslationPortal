using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The engine steps of the scripted <c>local</c> and <c>gemini</c> engines, as a check ends or fails them: each helper
/// ends the one open step of its kind and then waits, through <c>settle</c>, until the parts have handled the result.
/// </summary>
public sealed class ScriptedSteps(ScriptedEngine local, ScriptedEngine gemini, Action settle)
{
    /// <summary>The clip <see cref="EndSynthesize"/> gives by default: 200 ms at 0.25, 24 kHz mono.</summary>
    public static SynthesizedClip ShortClip { get; } = new(Signals.Constant(0.25f, TimeSpan.FromMilliseconds(200), 24_000), 24_000);

    /// <summary>Ends the one open <c>recognize</c> step with <paramref name="text"/>; returns what it was given.</summary>
    public RecognizeGiven EndRecognize(string text, LocalModelsHardware? servedOn = null) =>
        (RecognizeGiven)End<RecognizeGiven, string>(text, servedOn);

    /// <summary>Ends the one open <c>translate</c> step with <paramref name="text"/>; returns what it was given.</summary>
    public TranslateGiven EndTranslate(string text, LocalModelsHardware? servedOn = null) =>
        (TranslateGiven)End<TranslateGiven, string>(text, servedOn);

    /// <summary>Ends the one open <c>synthesize</c> step with <paramref name="clip"/>, by default <see cref="ShortClip"/>; returns what it was given.</summary>
    public SynthesizeGiven EndSynthesize(SynthesizedClip? clip = null) =>
        (SynthesizeGiven)End<SynthesizeGiven, SynthesizedClip>(clip ?? ShortClip);

    /// <summary>Fails the one open step given a <typeparamref name="TGiven"/>.</summary>
    public void FailStep<TGiven>(FailureCause cause, string sentence)
    {
        OpenStep<TGiven>().Fail(cause, sentence);
        settle();
    }

    /// <summary>The one open step, of either engine, given a <typeparamref name="TGiven"/>.</summary>
    public ScriptedStep OpenStep<TGiven>()
    {
        var open = local.Steps.Concat(gemini.Steps).Where(step => step.IsOpen && step.Given is TGiven).ToList();
        Assert.True(open.Count == 1, $"{open.Count} open {typeof(TGiven).Name} steps, not one.");
        return open[0];
    }

    /// <summary>Every step of either engine given a <typeparamref name="TGiven"/>, open or ended, in the order each engine was asked.</summary>
    public List<TGiven> Given<TGiven>() =>
        local.Steps.Concat(gemini.Steps).Select(step => step.Given).OfType<TGiven>().ToList();

    private object End<TGiven, T>(T value, LocalModelsHardware? servedOn = null)
    {
        var step = (ScriptedStep<T>)OpenStep<TGiven>();
        step.Succeed(value, servedOn);
        settle();
        return step.Given;
    }
}
