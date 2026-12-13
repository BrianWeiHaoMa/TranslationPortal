using System.Collections.Frozen;

namespace TranslationPortal.Engines;

internal static class GeminiCatalogue
{
    // The one home of the models Gemini serves each step with; whatever describes the engine reads them here.
    internal const string RecognitionModel = "gemini-transcribe-1";
    internal const string TranslationModel = "gemini-3.5-flash-lite";
    internal const string SynthesisModel = "gemini-3.8-flash-lite-tts";

    private static readonly FrozenDictionary<Language, string> TranscriptionCodes =
        new Dictionary<Language, string>
        {
            [Language.English] = "en-US",
            [Language.Japanese] = "ja-JP",
            [Language.MandarinChinese] = "cmn-Hans-CN",
            [Language.Korean] = "ko-KR",
            // The transcription model lists Spanish only by region (Latin America, United States); Latin America's is the wider.
            [Language.Spanish] = "es-419",
            [Language.BrazilianPortuguese] = "pt-BR",
            [Language.French] = "fr-FR",
            [Language.German] = "de-DE",
            [Language.Russian] = "ru-RU",
            [Language.Italian] = "it-IT",
            [Language.Polish] = "pl-PL",
            [Language.Turkish] = "tr-TR",
            [Language.Vietnamese] = "vi-VN",
            [Language.Indonesian] = "id-ID",
            [Language.Dutch] = "nl-NL",
            [Language.Hindi] = "hi-IN",
            // Cantonese is listed in traditional characters, as spoken in Hong Kong.
            [Language.Cantonese] = "yue-Hant-HK",
            [Language.Filipino] = "fil-PH",
        }.ToFrozenDictionary();

    internal static IReadOnlySet<Language> Languages { get; } = TranscriptionCodes.Keys.ToFrozenSet();

    /// <summary>Each offered language's short code and its name, in the languages' order: "en is English, ja is Japanese, …".</summary>
    internal static string LanguageCodesInWords { get; } = string.Join(", ",
        Enum.GetValues<Language>().Where(Languages.Contains).Select(language => $"{language.Name()} is {language.Words()}"));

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
