using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The voices each engine offers for each language, which the Voices view lists as they are (P3: Kokoro's 28 English,
/// 5 Japanese and 8 Mandarin voices; P4: Gemini's 30 prebuilt voices for each language), each with its default among them.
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
}
