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
    private static readonly FrontEnds FrontEnds = FrontEnds.Load();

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
    // A year is told by the 年 after it in the text as said, where a slash or a fraction is already words.
    [InlineData("12/12/2026", "十二斜杠十二斜杠二千零二十六")]
    [InlineData("1/2026", "一斜杠二千零二十六")]
    [InlineData("2026年1月", "二零二六年一月")]
    [InlineData("24/7，2026年", "二十四斜杠七，二零二六年")]
    [InlineData("1⁄2，2026年", "二分之一，二零二六年")]
    // A number written with a thousands separator is a quantity, never a year.
    [InlineData("已有1,000年历史", "已有一千年历史")]
    [InlineData("24/7开放，已有1,000年历史", "二十四斜杠七开放，已有一千年历史")]
    [InlineData("我们还有50 %血", "我们还有50%血")]
    [InlineData("我们还有50  %血", "我们还有50%血")]
    [InlineData("价格5€", "价格五欧元")]
    [InlineData("价格5 €", "价格五欧元")]
    [InlineData("500¥", "五百元")]
    [InlineData("500 JP¥", "五百日元")]
    [InlineData("2🏆1", "2 1")]
    [InlineData("Go🔥now", "Go now")]
    [InlineData("谢谢❤️", "谢谢")]
    [InlineData("谢谢❤", "谢谢")]
    [InlineData("重󠄀庆", "重庆")]
    [InlineData("我们还有>10个", "我们还有大于十个")]
    [InlineData("我们还有<10个", "我们还有小于十个")]
    [InlineData("5<1⁄2", "五小于二分之一")]
    public void Numbers_are_said_as_the_words_they_stand_for(string digits, string words) =>
        Assert.Equal(FrontEnd.Phonemes(words, "zf_xiaobei"), FrontEnd.Phonemes(digits, "zf_xiaobei"));

    [Theory]
    [InlineData("12/12/2026")]
    [InlineData("1/2026")]
    [InlineData("2026年1月")]
    [InlineData("24/7，2026年")]
    [InlineData("1⁄2，2026年")]
    public void A_date_or_a_year_after_a_slash_or_a_fraction_passes_translation_as_text_the_voice_says(string text)
    {
        Assert.True(FrontEnds.CanSay(text, "zh"));
        Assert.NotNull(FrontEnd.Phonemes(text, "zf_xiaobei"));
    }

    [Theory]
    [InlineData("你好，世界！欢迎使用。")]
    [InlineData("我们在《Apex Legends》里玩吧！Wi-Fi呢？")]
    [InlineData("Captain M说：去B-12，现在！")]
    [InlineData("好球🔥，不错。")]
    [InlineData("谢谢❤️")]
    [InlineData("谢谢❤")]
    public void Every_symbol_given_to_the_voice_model_is_one_it_speaks(string text)
    {
        var phonemes = FrontEnd.Phonemes(text, "zf_xiaobei")!;

        Assert.True(FrontEnds.CanSay(text, "zh"));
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
    public void A_text_with_a_character_that_cannot_be_said_has_no_phonemes(string text)
    {
        Assert.Null(FrontEnd.Phonemes(text, "zf_xiaobei"));
        Assert.False(FrontEnds.CanSay(text, "zh"));
    }

    [Theory]
    [InlineData("使用<tag>")]
    [InlineData("a < b")]
    [InlineData("10 >")]
    [InlineData("<10>")]
    public void Non_numeric_angle_brackets_and_bare_signs_cannot_be_said(string text) =>
        Assert.False(FrontEnds.CanSay(text, "zh"));

    [Fact]
    public void Emoji_and_comparison_signs_keep_adjacent_numbers_and_directions_distinct()
    {
        Assert.NotEqual(FrontEnd.Phonemes("21", "zf_xiaobei"), FrontEnd.Phonemes("2🏆1", "zf_xiaobei"));
        Assert.NotEqual(FrontEnd.Phonemes("我们还有<10个", "zf_xiaobei"), FrontEnd.Phonemes("我们还有>10个", "zf_xiaobei"));
        Assert.NotEqual(FrontEnd.Phonemes("价格5", "zf_xiaobei"), FrontEnd.Phonemes("价格5€", "zf_xiaobei"));
        Assert.NotEqual(FrontEnd.Phonemes("我们还有50血", "zf_xiaobei"), FrontEnd.Phonemes("我们还有50 %血", "zf_xiaobei"));
    }

    [Theory]
    [InlineData("af_heart")]
    [InlineData("jf_alpha")]
    public void A_voice_that_is_not_mandarin_has_no_mandarin_phonemes(string voice) =>
        Assert.Null(FrontEnd.Phonemes("你好。", voice));
}
