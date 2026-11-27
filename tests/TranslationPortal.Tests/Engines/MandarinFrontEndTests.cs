using TranslationPortal.EngineHost;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The engine host's Mandarin front end, which needs no model (R8): every word and number of the text comes out as sound
/// the voice model speaks, so the translation shown is what is voiced (G18, S11), or the text is refused.
/// </summary>
public sealed class MandarinFrontEndTests
{
    private static readonly EnglishFrontEnd English = EnglishFrontEnd.Load();
    private static readonly MandarinFrontEnd FrontEnd = MandarinFrontEnd.Load(English);

    [Fact]
    public void A_latin_name_and_digits_inside_a_sentence_are_said()
    {
        var phonemes = FrontEnd.Phonemes("我用Apex打倒了3个人", "zf_xiaobei");

        Assert.Equal(FrontEnd.Phonemes("我用", "zf_xiaobei") + " " + English.Phonemes("Apex", "af_heart") + " " + FrontEnd.Phonemes("打倒了三个人", "zf_xiaobei"), phonemes);
        Assert.Contains("sa→n", phonemes, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2026年", "二零二六年")]
    [InlineData("10年", "十年")]
    [InlineData("１０００５人", "一万零五人")]
    [InlineData("1,000", "一千")]
    [InlineData("500，1000", "五百，一千")]
    [InlineData("1.5倍", "一点五倍")]
    [InlineData("50%", "百分之五十")]
    [InlineData("¥500", "五百元")]
    [InlineData("JP¥500", "五百日元")]
    [InlineData("$20", "二十美元")]
    [InlineData("气温是-5度", "气温是负五度")]
    [InlineData("007", "零零七")]
    [InlineData("二〇二六年", "二零二六年")]
    [InlineData("去〇号门", "去零号门")]
    [InlineData("等5～10分钟", "等5到10分钟")]
    [InlineData("等5〜10分钟", "等5到10分钟")]
    [InlineData("调整到12½", "调整到十二又二分之一")]
    [InlineData("3⁄4", "四分之三")]
    [InlineData("24/7", "二十四斜杠七")]
    public void Numbers_are_said_as_the_words_they_stand_for(string digits, string words) =>
        Assert.Equal(FrontEnd.Phonemes(words, "zf_xiaobei"), FrontEnd.Phonemes(digits, "zf_xiaobei"));

    [Theory]
    [InlineData("你好，世界！欢迎使用。")]
    [InlineData("我们在《Apex Legends》里玩吧！Wi-Fi呢？")]
    [InlineData("Captain M说：去B-12，现在！")]
    [InlineData("好球🔥，不错。")]
    public void Every_symbol_given_to_the_voice_model_is_one_it_speaks(string text)
    {
        var phonemes = FrontEnd.Phonemes(text, "zf_xiaobei")!;

        Assert.Equal(phonemes.Trim().Length, KokoroPhonemes.Passes(phonemes).Single().Length);
    }

    [Fact]
    public void A_translation_several_times_one_pass_keeps_every_symbol_across_passes()
    {
        var phonemes = FrontEnd.Phonemes(string.Concat(Enumerable.Repeat("右边有两个敌人，小心。", 40)) + "这是最后一句话。", "zf_xiaobei")!;

        var passes = KokoroPhonemes.Passes(phonemes);

        Assert.True(passes.Count >= 3, $"{passes.Count} passes");
        Assert.Equal(phonemes.Length - (passes.Count - 1), passes.Sum(pass => pass.Length));
        Assert.EndsWith(FrontEnd.Phonemes("这是最后一句话。", "zf_xiaobei")!, phonemes, StringComparison.Ordinal);
    }

    [Theory]
    // Characters the table has no reading for: kana, Hangul, a CJK extension hanzi, Cyrillic.
    [InlineData("こんにちは")]
    [InlineData("안녕，你好")]
    [InlineData("㐀")]
    [InlineData("𠮷")]
    [InlineData("去Москва")]
    public void A_text_with_a_character_that_cannot_be_said_has_no_phonemes(string text) =>
        Assert.Null(FrontEnd.Phonemes(text, "zf_xiaobei"));

    [Theory]
    [InlineData("af_heart")]
    [InlineData("jf_alpha")]
    public void A_voice_that_is_not_mandarin_has_no_mandarin_phonemes(string voice) =>
        Assert.Null(FrontEnd.Phonemes("你好。", voice));
}
