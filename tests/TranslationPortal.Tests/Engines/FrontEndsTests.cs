using TranslationPortal.EngineHost;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The engine host's three front ends together, which need no model (R8): what local translate returns must be text its
/// own synthesize speaks (Composition Engines), so a reply holding a word the target language's voice cannot say fails
/// translation rather than being shown and then not voiced.
/// </summary>
public sealed class FrontEndsTests
{
    private static readonly FrontEnds FrontEnds = FrontEnds.Load();

    [Theory]
    [InlineData("你看过《ちいかわ》吗？", "zh", false)]
    [InlineData("你看过《Chiikawa》吗？", "zh", true)]
    [InlineData("안녕、元気？", "ja", false)]
    [InlineData("Apexで3人倒した。", "ja", true)]
    [InlineData("Ping 東京 now.", "en", false)]
    [InlineData("Two enemies on the right.", "en", true)]
    public void Only_text_every_word_of_which_the_languages_voice_says_can_be_said(string text, string language, bool said) =>
        Assert.Equal(said, FrontEnds.CanSay(text, language));

    [Theory]
    [InlineData("你好。", "zh", "zf_xiaobei")]
    [InlineData("こんにちは。", "ja", "jm_kumo")]
    [InlineData("Hello.", "en", "bf_emma")]
    public void Each_language_is_spoken_by_its_own_front_end_in_its_own_voices(string text, string language, string voice)
    {
        Assert.NotNull(FrontEnds.Phonemes(text, language, voice));
        Assert.Null(FrontEnds.Phonemes(text, language, language == "en" ? "jf_alpha" : "af_heart"));
        Assert.Null(FrontEnds.Phonemes(text, "fr", voice));
    }
}
