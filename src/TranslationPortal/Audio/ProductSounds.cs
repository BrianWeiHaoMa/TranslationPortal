namespace TranslationPortal.Audio;

/// <summary>
/// The product's sounds, played only on the headphones (G30, G19, G33). Each has its own samples.
/// </summary>
public enum ProductSound
{
    EnteredTranslating,
    EnteredPassThrough,
    WentOff,
    IncomingTurnedOn,
    IncomingTurnedOff,

    /// <summary>Played instead of a mode's sound when a switch is refused or a direction is turned off (G21).</summary>
    Warning,

    /// <summary>An outgoing or test utterance failed (G19).</summary>
    Failure,

    /// <summary>The control beside the headphones' chooser (G33).</summary>
    HeadphonesTest,

    /// <summary>A cancel stopped voicing or discarded an utterance (G12, G30).</summary>
    Cancelled,

    /// <summary>An incoming or listening utterance failed (G19), told apart from an outgoing failure (G30).</summary>
    IncomingFailure,

    /// <summary>The clear-memory hotkey emptied the recent conversation (G11, G24, G30).</summary>
    ConversationEmptied,
}

/// <summary>The samples of each <see cref="ProductSound"/>: short tones, mono, at <see cref="SampleRate"/>, made once.</summary>
internal static class ProductSounds
{
    public const int SampleRate = 48_000;

    private const double Level = 0.3;

    // Rising for translating, one tone for pass-through, falling for off, a rising fifth for incoming on, a falling
    // fifth for incoming off, three quick low beeps for the warning, a low falling pair for an outgoing failure, a longer
    // two-tone chord for the test, one soft short low tone for a cancel, a lower repeated note falling away for an
    // incoming failure, and three quick high notes stepping down for memory emptied: told apart without a look at the window.
    private static readonly IReadOnlyDictionary<ProductSound, float[]> Made = new Dictionary<ProductSound, float[]>
    {
        [ProductSound.EnteredTranslating] = Tones((660, 0, 90), (880, 0, 120)),
        [ProductSound.EnteredPassThrough] = Tones((660, 0, 150)),
        [ProductSound.WentOff] = Tones((880, 0, 90), (440, 0, 120)),
        [ProductSound.IncomingTurnedOn] = Tones((523, 0, 80), (784, 0, 110)),
        [ProductSound.IncomingTurnedOff] = Tones((784, 0, 80), (523, 0, 110)),
        [ProductSound.Warning] = Tones((400, 0, 70), (0, 0, 40), (400, 0, 70), (0, 0, 40), (400, 0, 70)),
        [ProductSound.Failure] = Tones((330, 0, 150), (220, 0, 220)),
        [ProductSound.HeadphonesTest] = Tones((523, 659, 600)),
        [ProductSound.Cancelled] = Tones((587, 0, 60)),
        [ProductSound.IncomingFailure] = Tones((247, 0, 100), (0, 0, 30), (247, 0, 100), (165, 0, 220)),
        [ProductSound.ConversationEmptied] = Tones((988, 0, 50), (784, 0, 50), (587, 0, 80)),
    };

    public static float[] Samples(ProductSound sound) => Made[sound];

    /// <summary>Segments of one or two summed tones (0 for none) lasting the given milliseconds, each faded in and out.</summary>
    private static float[] Tones(params (double First, double Second, int Milliseconds)[] segments)
    {
        var samples = new List<float>();
        foreach (var (first, second, milliseconds) in segments)
        {
            var count = SampleRate * milliseconds / 1_000;
            var fade = SampleRate * 5 / 1_000;
            var voices = (first > 0 ? 1 : 0) + (second > 0 ? 1 : 0);
            for (var index = 0; index < count; index++)
            {
                var time = (double)index / SampleRate;
                var envelope = Math.Min(1.0, Math.Min(index, count - 1 - index) / (double)fade);
                var value = (first > 0 ? Math.Sin(2 * Math.PI * first * time) : 0) + (second > 0 ? Math.Sin(2 * Math.PI * second * time) : 0);
                samples.Add(voices == 0 ? 0f : (float)(Level * envelope * value / voices));
            }
        }

        return [.. samples];
    }
}
