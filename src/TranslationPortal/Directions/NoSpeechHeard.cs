using TranslationPortal.Engines;

namespace TranslationPortal.Directions;

/// <summary>
/// An utterance in which the engine recognizes no words (G19): no failure. Its recognition ends in <c>no speech</c>; it
/// voices nothing, plays no sound, and leaves its utterance no transcript entry (the "Whole, in order" entry).
/// </summary>
internal static class NoWords
{
    /// <summary>Whether a step's failure means the engine recognized no words, the one way an utterance has none.</summary>
    public static bool Recognized(StepFailure failure) => failure.Cause == FailureCause.NoSpeech;
}

/// <summary>
/// Whether the window says no speech was heard (G19): after an outgoing utterance, a test's included (G29), with no
/// words, until the next outgoing utterance begins, and through nothing else: no mode, profile, or engine change and no
/// incoming utterance ends it. One that ends with no words after a later one began says nothing. Directions' thread only.
/// </summary>
internal sealed class NoSpeechHeard
{
    private int newestBegun;

    public bool Shown { get; private set; }

    /// <summary>Outgoing utterance <paramref name="number"/> began.</summary>
    public void Began(int number)
    {
        newestBegun = number;
        Shown = false;
    }

    /// <summary>Outgoing utterance <paramref name="number"/> ended with no words.</summary>
    public void EndedWithoutWords(int number) => Shown |= number == newestBegun;
}

public sealed partial class DirectionsPart
{
    private readonly NoSpeechHeard noSpeechHeard = new();
}
