using TranslationPortal.Engines;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// How the window shows the local engine's 44 voices (P3): a readable name over a second line, accent and gender in
/// English, gender alone in Japanese, Mandarin and Spanish, while the publisher's name stays the voice's name (Composition Engines).
/// </summary>
public sealed class LocalVoiceNamesTests
{
    [Theory]
    [InlineData("af_heart", "Heart", "American · female")]
    [InlineData("am_michael", "Michael", "American · male")]
    [InlineData("bf_emma", "Emma", "British · female")]
    [InlineData("bm_george", "George", "British · male")]
    [InlineData("jf_gongitsune", "Gongitsune", "female")]
    [InlineData("jm_kumo", "Kumo", "male")]
    [InlineData("zf_xiaobei", "Xiaobei", "female")]
    [InlineData("zm_yunjian", "Yunjian", "male")]
    [InlineData("ef_dora", "Dora", "female")]
    [InlineData("em_santa", "Santa", "male")]
    public void A_voice_shows_its_name_over_its_accent_and_gender(string voice, string name, string detail) =>
        Assert.Equal((name, detail), LocalVoices.Describe(voice));

    [Fact]
    public void Every_catalogued_voice_has_a_distinct_readable_name_within_its_language()
    {
        Assert.Equal(44, LocalVoices.All.Count);
        foreach (var language in LocalVoices.All.GroupBy(voice => voice.Language))
        {
            var shown = language.Select(voice => LocalVoices.Describe(voice.Name)).ToList();
            Assert.All(shown, described =>
            {
                Assert.NotNull(described);
                Assert.Matches("^[A-Z][a-z]+$", described.Value.Name);
                Assert.Matches(language.Key == Language.English ? "^(American|British) · (female|male)$" : "^(female|male)$", described.Value.Detail);
            });
            Assert.Equal(shown.Count, shown.Select(described => described!.Value.Name).Distinct().Count());
        }
    }

    [Theory]
    [InlineData("Kore")]
    [InlineData("en-voice-1")]
    [InlineData("af")]
    public void A_name_the_catalogue_does_not_list_has_no_description(string voice) =>
        Assert.Null(LocalVoices.Describe(voice));
}
