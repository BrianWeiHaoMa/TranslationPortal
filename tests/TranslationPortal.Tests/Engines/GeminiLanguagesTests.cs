using System.Text.Json;
using TranslationPortal.Engines;
using static TranslationPortal.Tests.Support.ScriptedGeminiReplies;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// Each language Gemini offers beyond the first three is served by every step (G4, P4): recognition is told that
/// language's own code and never guesses (Composition Engines), translation names it in a form its instruction explains,
/// and synthesis sends its request and returns the clip. The transcription codes are those Gemini's transcription model
/// lists (S11). Gemini offers eighteen languages, Arabic and Hebrew not among them; `LocalEngineTests` pins the local engine's four.
/// </summary>
public sealed class GeminiLanguagesTests
{
    /// <summary>Every language Gemini offers, by code and name, in the order every list shows them.</summary>
    internal const string EveryCodeInWords =
        "en is English, ja is Japanese, zh is Mandarin Chinese, ko is Korean, es is Spanish, pt is Brazilian Portuguese, "
        + "fr is French, de is German, ru is Russian, it is Italian, pl is Polish, tr is Turkish, vi is Vietnamese, "
        + "id is Indonesian, nl is Dutch, hi is Hindi, yue is Cantonese, fil is Filipino";

    public static TheoryData<Language, string, string> NewLanguages { get; } = new()
    {
        { Language.Korean, "ko-KR", "문은 오른쪽에 있어요." },
        { Language.Spanish, "es-419", "La puerta está a la derecha." },
        { Language.BrazilianPortuguese, "pt-BR", "A porta fica à direita." },
        { Language.French, "fr-FR", "La porte est à droite." },
        { Language.German, "de-DE", "Die Tür ist rechts." },
        { Language.Russian, "ru-RU", "Дверь справа." },
        { Language.Italian, "it-IT", "La porta è a destra." },
        { Language.Polish, "pl-PL", "Drzwi są po prawej." },
        { Language.Turkish, "tr-TR", "Kapı sağda." },
        { Language.Vietnamese, "vi-VN", "Cửa ở bên phải." },
        { Language.Indonesian, "id-ID", "Pintunya di sebelah kanan." },
        { Language.Dutch, "nl-NL", "De deur is rechts." },
        { Language.Hindi, "hi-IN", "दरवाज़ा दाईं ओर है।" },
        { Language.Cantonese, "yue-Hant-HK", "道門喺右邊。" },
        { Language.Filipino, "fil-PH", "Nasa kanan ang pinto." },
    };

    [Theory]
    [MemberData(nameof(NewLanguages))]
    public async Task Recognition_is_asked_in_the_languages_own_code(Language language, string code, string words)
    {
        var sends = 0;
        var speech = SpeechWith(TextReply(words), request =>
        {
            sends++;
            var transcription = request.GetProperty("generation_config").GetProperty("transcription_config");
            Assert.Equal(code, Assert.Single(transcription.GetProperty("language_codes").EnumerateArray()).GetString());
        });

        var result = await speech.Recognize([-1, -0.25f, 0, 0.5f, 1], language, default);

        Assert.Equal(1, sends);
        Assert.Equal(words, result.Value);
    }

    public static TheoryData<Language, string> NewLanguageSentences()
    {
        var sentences = new TheoryData<Language, string>();
        foreach (var row in NewLanguages)
        {
            sentences.Add((Language)row[0], (string)row[2]);
        }

        return sentences;
    }

    [Theory]
    [MemberData(nameof(NewLanguageSentences))]
    public async Task Translation_names_the_language_as_source_and_as_target_in_words_its_instruction_explains(Language language, string words)
    {
        var asked = new List<(string Source, string Target, string Instruction)>();
        void Inspect(JsonElement request)
        {
            using var input = JsonDocument.Parse(request.GetProperty("input").GetString()!);
            asked.Add((input.RootElement.GetProperty("source_language").GetString()!,
                input.RootElement.GetProperty("target_language").GetString()!,
                request.GetProperty("system_instruction").GetString()!));
        }

        var from = await SpeechWith(TextReply("The door is on the right."), Inspect)
            .Translate(words, language, Language.English, "", [], default);
        var into = await SpeechWith(TextReply(words), Inspect)
            .Translate("The door is on the right.", Language.English, language, "", [], default);

        Assert.Equal("The door is on the right.", from.Value);
        Assert.Equal(words, into.Value);
        Assert.Equal((language.Name(), "en"), (asked[0].Source, asked[0].Target));
        Assert.Equal(("en", language.Name()), (asked[1].Source, asked[1].Target));
        Assert.All(asked, request =>
        {
            Assert.Contains($"{language.Name()} is {language.Words()}", request.Instruction, StringComparison.Ordinal);
            Assert.Contains("en is English", request.Instruction, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void The_translation_instruction_explains_the_code_of_every_language_Gemini_offers()
    {
        Assert.Equal(EveryCodeInWords, GeminiCatalogue.LanguageCodesInWords);
    }

    [Fact]
    public void Gemini_offers_eighteen_languages_without_Arabic_or_Hebrew()
    {
        Assert.Equal(
            ["en", "ja", "zh", "ko", "es", "pt", "fr", "de", "ru", "it", "pl", "tr", "vi", "id", "nl", "hi", "yue", "fil"],
            Enum.GetValues<Language>().Where(GeminiCatalogue.Languages.Contains).Select(language => language.Name()));
        Assert.Equal(Enum.GetValues<Language>().Length, GeminiCatalogue.Languages.Count);
        Assert.All(new[] { "ar", "he", "iw" }, code => Assert.False(LanguageNames.TryParse(code, out _)));
    }

    [Theory]
    [InlineData("pl", Language.Polish, "Polish")]
    [InlineData("tr", Language.Turkish, "Turkish")]
    [InlineData("vi", Language.Vietnamese, "Vietnamese")]
    [InlineData("id", Language.Indonesian, "Indonesian")]
    [InlineData("nl", Language.Dutch, "Dutch")]
    [InlineData("hi", Language.Hindi, "Hindi")]
    [InlineData("yue", Language.Cantonese, "Cantonese")]
    [InlineData("fil", Language.Filipino, "Filipino")]
    public void An_added_language_is_stored_by_its_short_code_and_named_in_words(string code, Language language, string words)
    {
        Assert.True(LanguageNames.TryParse(code, out var parsed));
        Assert.Equal(language, parsed);
        Assert.Equal(code, language.Name());
        Assert.Equal(words, language.Words());
    }

    [Theory]
    [MemberData(nameof(NewLanguages))]
    public async Task Synthesis_sends_its_request_and_returns_the_clip(Language language, string code, string words)
    {
        var sends = 0;
        var speech = SpeechWith(AudioReply(Wave(24_000, [-32768, 0, 16384])), request =>
        {
            sends++;
            Assert.Equal("gemini-3.8-flash-lite-tts", request.GetProperty("model").GetString());
            var part = Assert.Single(Assert.Single(request.GetProperty("input").EnumerateArray()).GetProperty("content").EnumerateArray());
            Assert.Equal(words, part.GetProperty("text").GetString());
            var spec = Assert.Single(request.GetProperty("generation_config").GetProperty("speech_config").EnumerateArray());
            Assert.Equal("Kore", spec.GetProperty("voice").GetString());
            Assert.Equal(code, spec.GetProperty("language").GetString());
        });

        var result = await speech.Synthesize(words, language, "Kore", default);

        Assert.Equal(1, sends);
        Assert.Null(result.Failure);
        Assert.Equal([-1f, 0f, 0.5f], result.Value!.Samples);
    }
}
