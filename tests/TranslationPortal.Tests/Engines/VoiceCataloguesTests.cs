using TranslationPortal.Engines;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The voices each engine offers for each language, which the Voices view lists as they are (P3: Kokoro's 28 English,
/// 5 Japanese and 8 Mandarin voices; P4: Gemini's 30 prebuilt voices for each language), each with its default among them;
/// and how the view describes a catalogued voice while every request and saved choice keeps its engine's name for it.
/// </summary>
public sealed class VoiceCataloguesTests
{
    [Theory]
    [InlineData(Language.English, 28)]
    [InlineData(Language.Japanese, 5)]
    [InlineData(Language.MandarinChinese, 8)]
    public void The_local_engine_offers_Kokoros_voices_of_each_language(Language language, int count)
    {
        Assert.Equal(count, LocalVoices.Of(language).Distinct().Count());
        Assert.Contains(LocalVoices.DefaultOf(language), LocalVoices.Of(language));
    }

    [Fact]
    public void Gemini_offers_its_thirty_prebuilt_voices()
    {
        Assert.Equal(30, GeminiCatalogue.Voices.Distinct().Count());
    }

    // Google's speech-generation documentation's word for each voice, and Cloud Text-to-Speech's gender for the same
    // voice, in the documentation's order.
    public static TheoryData<string, string, string> GeminiVoiceDescriptions() => new()
    {
        { "Zephyr", "Bright", "female" }, { "Puck", "Upbeat", "male" }, { "Charon", "Informative", "male" },
        { "Kore", "Firm", "female" }, { "Fenrir", "Excitable", "male" }, { "Leda", "Youthful", "female" },
        { "Orus", "Firm", "male" }, { "Aoede", "Breezy", "female" }, { "Callirrhoe", "Easy-going", "female" },
        { "Autonoe", "Bright", "female" }, { "Enceladus", "Breathy", "male" }, { "Iapetus", "Clear", "male" },
        { "Umbriel", "Easy-going", "male" }, { "Algieba", "Smooth", "male" }, { "Despina", "Smooth", "female" },
        { "Erinome", "Clear", "female" }, { "Algenib", "Gravelly", "male" }, { "Rasalgethi", "Informative", "male" },
        { "Laomedeia", "Upbeat", "female" }, { "Achernar", "Soft", "female" }, { "Alnilam", "Firm", "male" },
        { "Schedar", "Even", "male" }, { "Gacrux", "Mature", "female" }, { "Pulcherrima", "Forward", "female" },
        { "Achird", "Friendly", "male" }, { "Zubenelgenubi", "Casual", "male" }, { "Vindemiatrix", "Gentle", "female" },
        { "Sadachbia", "Lively", "male" }, { "Sadaltager", "Knowledgeable", "male" }, { "Sulafat", "Warm", "female" },
    };

    [Theory]
    [MemberData(nameof(GeminiVoiceDescriptions))]
    public void Each_Gemini_voice_is_shown_by_its_name_over_Googles_style_and_its_gender(string voice, string style, string gender)
    {
        Assert.Contains(voice, GeminiCatalogue.Voices);
        Assert.Equal((voice, $"{style} · {gender}"), VoiceMessages.Shown(EngineName.Gemini, voice));
    }

    [Fact]
    public void Geminis_voice_names_stay_the_ones_requests_and_saved_choices_use_in_the_documentations_order()
    {
        Assert.Equal(GeminiVoiceDescriptions().Select(row => (string)row[0]), GeminiCatalogue.Voices);
    }

    [Theory]
    [InlineData(EngineName.Gemini, "en-voice-1")]
    [InlineData(EngineName.Gemini, "kore")]
    [InlineData(EngineName.Gemini, " Kore")]
    [InlineData(EngineName.Gemini, "af_heart")]
    [InlineData(EngineName.Local, "Kore")]
    [InlineData(EngineName.Local, "en-voice-1")]
    public void A_voice_its_engines_catalogue_does_not_list_is_shown_as_itself_with_no_description(EngineName engine, string voice)
    {
        Assert.Equal((voice, (string?)null), VoiceMessages.Shown(engine, voice));
    }
}
