using System.Collections.Frozen;

namespace TranslationPortal.Engines;

internal static class GeminiCatalogue
{
    private static readonly FrozenDictionary<Language, string> TranscriptionCodes =
        new Dictionary<Language, string>
        {
            [Language.English] = "en-US",
            [Language.Japanese] = "ja-JP",
            [Language.MandarinChinese] = "cmn-Hans-CN",
        }.ToFrozenDictionary();

    internal static IReadOnlySet<Language> Languages { get; } = TranscriptionCodes.Keys.ToFrozenSet();

    internal static IReadOnlyList<string> Voices { get; } = Array.AsReadOnly<string>(
    [
        "Zephyr", "Puck", "Charon", "Kore", "Fenrir", "Leda", "Orus", "Aoede", "Callirrhoe", "Autonoe",
        "Enceladus", "Iapetus", "Umbriel", "Algieba", "Despina", "Erinome", "Algenib", "Rasalgethi",
        "Laomedeia", "Achernar", "Alnilam", "Schedar", "Gacrux", "Pulcherrima", "Achird", "Zubenelgenubi",
        "Vindemiatrix", "Sadachbia", "Sadaltager", "Sulafat",
    ]);

    internal static string TranscriptionCode(Language language) =>
        TranscriptionCodes.TryGetValue(language, out var code) ? code : throw new ArgumentOutOfRangeException(nameof(language));

    internal static string SynthesisCode(Language language) =>
        language == Language.MandarinChinese ? "cmn-CN" : TranscriptionCode(language);
}
