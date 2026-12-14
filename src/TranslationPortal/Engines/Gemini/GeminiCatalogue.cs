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

    // Google's one word for each prebuilt voice's character, as the speech-generation documentation lists it, and the
    // voice's gender, as Google's Cloud Text-to-Speech lists the same voices; in the order the documentation lists them.
    private static readonly (string Name, string Style, string Gender)[] DescribedVoices =
    [
        ("Zephyr", "Bright", "female"), ("Puck", "Upbeat", "male"), ("Charon", "Informative", "male"),
        ("Kore", "Firm", "female"), ("Fenrir", "Excitable", "male"), ("Leda", "Youthful", "female"),
        ("Orus", "Firm", "male"), ("Aoede", "Breezy", "female"), ("Callirrhoe", "Easy-going", "female"),
        ("Autonoe", "Bright", "female"), ("Enceladus", "Breathy", "male"), ("Iapetus", "Clear", "male"),
        ("Umbriel", "Easy-going", "male"), ("Algieba", "Smooth", "male"), ("Despina", "Smooth", "female"),
        ("Erinome", "Clear", "female"), ("Algenib", "Gravelly", "male"), ("Rasalgethi", "Informative", "male"),
        ("Laomedeia", "Upbeat", "female"), ("Achernar", "Soft", "female"), ("Alnilam", "Firm", "male"),
        ("Schedar", "Even", "male"), ("Gacrux", "Mature", "female"), ("Pulcherrima", "Forward", "female"),
        ("Achird", "Friendly", "male"), ("Zubenelgenubi", "Casual", "male"), ("Vindemiatrix", "Gentle", "female"),
        ("Sadachbia", "Lively", "male"), ("Sadaltager", "Knowledgeable", "male"), ("Sulafat", "Warm", "female"),
    ];

    /// <summary>The prebuilt voices by the names Gemini gives them, which every request and saved choice uses.</summary>
    internal static IReadOnlyList<string> Voices { get; } = Array.AsReadOnly(DescribedVoices.Select(voice => voice.Name).ToArray());

    /// <summary>
    /// What the window says under each prebuilt voice's name: its style, then its gender (<c>Kore</c> is
    /// <c>Firm · female</c>).
    /// </summary>
    internal static IReadOnlyDictionary<string, string> VoiceDetails { get; } =
        DescribedVoices.ToFrozenDictionary(voice => voice.Name, voice => $"{voice.Style} · {voice.Gender}", StringComparer.Ordinal);

    internal static string TranscriptionCode(Language language) =>
        TranscriptionCodes.TryGetValue(language, out var code) ? code : throw new ArgumentOutOfRangeException(nameof(language));

    internal static string SynthesisCode(Language language) =>
        language == Language.MandarinChinese ? "cmn-CN" : TranscriptionCode(language);
}
