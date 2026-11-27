using TranslationPortal.EngineHost;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The engine host's Japanese front end, which needs no model (R8): every word and number of the text comes out as sound
/// the voice model speaks, so the translation shown is what is voiced (G18, S11), or the text is refused.
/// </summary>
public sealed class JapaneseFrontEndTests
{
    private static readonly EnglishFrontEnd English = EnglishFrontEnd.Load();
    private static readonly JapaneseFrontEnd FrontEnd = JapaneseFrontEnd.Load(English);

    [Fact]
    public void A_latin_name_and_digits_inside_a_sentence_are_said()
    {
        var phonemes = FrontEnd.Phonemes("Apexで3人倒した", "jf_alpha");

        // The name as English says it, the number as the same sentence written in kanji says it (さんにん).
        Assert.Equal(English.Phonemes("Apex", "af_heart") + " " + FrontEnd.Phonemes("で三人倒した", "jf_alpha"), phonemes);
        Assert.Contains("saɴ ɲiɴ", phonemes, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2026年", "二千二十六年")]
    [InlineData("3つ", "三つ")]
    [InlineData("7時30分", "七時三十分")]
    [InlineData("１０００５人", "一万五人")]
    [InlineData("12,345円", "一万二千三百四十五円")]
    [InlineData("12345678901人", "百二十三億四千五百六十七万八千九百一人")]
    [InlineData("1.5倍", "一 点 ご倍")]
    [InlineData("50%", "五十パーセント")]
    [InlineData("¥500", "五百円")]
    [InlineData("$20", "二十ドル")]
    [InlineData("気温は-5度", "気温はマイナス五度")]
    [InlineData("007", "ゼロ ゼロ なな")]
    [InlineData("敵が2人いる", "敵が二人いる")]
    [InlineData("1人です", "一人です")]
    [InlineData("5〜10分待って", "5から10分待って")]
    [InlineData("5～10分待って", "5から10分待って")]
    [InlineData("12½点です", "十二と二分の一点です")]
    [InlineData("3⁄4", "四分の三")]
    [InlineData("24/7", "二十四スラッシュ七")]
    [InlineData("12345678901234567", "いち に さん よん ご ろく なな はち きゅう ゼロ いち に さん よん ご ろく なな")]
    public void Numbers_are_said_as_the_words_they_stand_for(string digits, string words) =>
        Assert.Equal(FrontEnd.Phonemes(words, "jf_alpha"), FrontEnd.Phonemes(digits, "jf_alpha"));

    [Theory]
    [InlineData("右に敵が二人いる、気をつけて。")]
    [InlineData("「Apex Legends」で遊ぼう！Wi-Fiは？")]
    [InlineData("Captain Mが言った：B-12へ、今すぐ！")]
    [InlineData("ナイス🔥、いいね。")]
    public void Every_symbol_given_to_the_voice_model_is_one_it_speaks(string text)
    {
        var phonemes = FrontEnd.Phonemes(text, "jf_alpha")!;

        // The voice model's input leaves out a symbol outside its alphabet; none may be there to leave out.
        Assert.Equal(phonemes.Trim().Length, KokoroPhonemes.Passes(phonemes).Single().Length);
    }

    [Fact]
    public void A_translation_several_times_one_pass_keeps_every_symbol_across_passes()
    {
        var phonemes = FrontEnd.Phonemes(string.Concat(Enumerable.Repeat("右に敵が二人いる、気をつけて。", 30)) + "これが最後の言葉です。", "jf_alpha")!;

        var passes = KokoroPhonemes.Passes(phonemes);

        Assert.True(passes.Count >= 3, $"{passes.Count} passes");
        // Only the space at each cut is left out.
        Assert.Equal(phonemes.Length - (passes.Count - 1), passes.Sum(pass => pass.Length));
        Assert.EndsWith(FrontEnd.Phonemes("これが最後の言葉です。", "jf_alpha")!, phonemes, StringComparison.Ordinal);
    }

    [Theory]
    // Words the front end has no sound for: a kanji outside the Basic Multilingual Plane, Hangul, Cyrillic.
    [InlineData("𠮷野家に行く")]
    [InlineData("안녕、元気？")]
    [InlineData("Москваに行く")]
    public void A_text_with_a_word_that_cannot_be_said_has_no_phonemes(string text) =>
        Assert.Null(FrontEnd.Phonemes(text, "jf_alpha"));

    [Theory]
    [InlineData("af_heart")]
    [InlineData("zf_xiaobei")]
    public void A_voice_that_is_not_japanese_has_no_japanese_phonemes(string voice) =>
        Assert.Null(FrontEnd.Phonemes("こんにちは。", voice));
}
