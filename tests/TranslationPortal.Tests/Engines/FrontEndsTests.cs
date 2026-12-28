using TranslationPortal.EngineHost;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The engine host's four front ends together, which need no model (R8): what local translate returns must be text its
/// own synthesize speaks (Composition Engines), so a reply holding a word the target language's voice cannot say fails
/// translation rather than being shown and then not voiced.
/// </summary>
public sealed class FrontEndsTests
{
    private static readonly FrontEnds FrontEnds = FrontEnds.Load();

    [Theory]
    [InlineData("We need ≥5", "We need greater than or equal to five", "We need ≤5", "We need less than or equal to five")]
    [InlineData("HP≤20", "HP less than or equal to twenty", "HP≥20", "HP greater than or equal to twenty")]
    [InlineData("x≠y", "x does not equal y", "x=y", "x equals y")]
    [InlineData("If 5!=6, continue.", "If five does not equal six, continue.", "If 5=6, continue.", "If five equals six, continue.")]
    [InlineData("5=5", "five equals five", "5≠5", "five does not equal five")]
    [InlineData("10÷2", "ten divided by two", "10=2", "ten equals two")]
    [InlineData("2<3", "two less than three", "2>3", "two greater than three")]
    [InlineData("5+5", "five plus five", "5=5", "five equals five")]
    [InlineData("Age 5+", "Age five plus", "Age 5", "Age five")]
    [InlineData("Do 3×4", "Do three times four", "Do 3÷4", "Do three divided by four")]
    [InlineData("Price 5€", "Price five euros", "Price 5", "Price five")]
    [InlineData("We need 5%", "We need five percent", "We need 5", "We need five")]
    [InlineData("Stage ①", "Stage one", "Stage ②", "Stage two")]
    [InlineData("x=-5", "x equals minus five", "x=5", "x equals five")]
    [InlineData("Price ≥-CN¥5", "Price greater than or equal to minus five yuan", "Price ≥5", "Price greater than or equal to five")]
    [InlineData("Price ≤ $1.⁵⁰", "Price less than or equal to one dollar and fifty cents", "Price ≤ $1", "Price less than or equal to one dollar")]
    [InlineData("50%+ - members only.", "fifty percent plus - members only.", "50% - members only.", "fifty percent - members only.")]
    public void English_signs_reach_the_voice_as_their_words(string left, string leftWords, string right, string rightWords)
    {
        foreach (var voice in new[] { "af_heart", "bm_george" })
        {
            var first = Symbols(left, voice);
            var second = Symbols(right, voice);
            Assert.Equal(Symbols(leftWords, voice), first);
            Assert.Equal(Symbols(rightWords, voice), second);
            Assert.NotEqual(first, second);
        }
    }

    [Theory]
    [InlineData("Let's go~", "Let's go")]
    [InlineData("Yay~ We did it!", "Yay We did it!")]
    [InlineData("Hey～ 10 enemies!", "Hey ten enemies!")]
    [InlineData("So cool~~!", "So cool!")]
    [InlineData("Really?~", "Really?")]
    [InlineData("Okay~; see you tomorrow.", "Okay; see you tomorrow.")]
    [InlineData("See you later ~", "See you later ")]
    [InlineData("Nice shot♪~", "Nice shot ")]
    public void A_tilde_that_only_draws_a_word_out_changes_nothing_said(string text, string words)
    {
        foreach (var voice in new[] { "af_heart", "bm_george" })
        {
            Assert.Equal(Symbols(words, voice), Symbols(text, voice));
        }
    }

    private static long[] Symbols(string text, string voice)
    {
        Assert.True(FrontEnds.CanSay(text, "en"));
        var phonemes = FrontEnds.Phonemes(text, "en", voice);
        Assert.NotNull(phonemes);
        var symbols = Assert.Single(KokoroPhonemes.Passes(phonemes));
        Assert.NotEmpty(symbols);
        return symbols;
    }

    [Theory]
    [InlineData("Price 5₹")]
    [InlineData("Pay ₨50")]
    [InlineData("I owe you $")]
    [InlineData("Take 5±2")]
    [InlineData("Calculate 5*2")]
    [InlineData("Calculate x^2")]
    [InlineData("Stage ❶")]
    [InlineData("Stage ❷")]
    [InlineData("5²")]
    [InlineData("x=-y")]
    [InlineData("x≠-y")]
    [InlineData("x *y")]
    [InlineData("x* y")]
    [InlineData("Add 5➕2")]
    [InlineData("Take 5➖2")]
    [InlineData("Divide 5➗2")]
    [InlineData("Multiply 5✖️2")]
    [InlineData("Check 5🟰2")]
    [InlineData("x≈y")]
    [InlineData("Price ∞")]
    [InlineData("5 ≤")]
    [InlineData("5 ≥")]
    [InlineData("5 ≠")]
    [InlineData("5 =")]
    [InlineData("5 ÷")]
    [InlineData("a < b")]
    [InlineData("x>=5")]
    [InlineData("Use <tag> here.")]
    [InlineData("Wait 5~10 minutes")]
    [InlineData("About ~20 people")]
    [InlineData("Wait ~an hour")]
    [InlineData("Open 7~")]
    [InlineData("Open 7pm~")]
    [InlineData("Open 7 pm~")]
    [InlineData("Wait 5 min~ 10 min.")]
    [InlineData("Open report.txt~")]
    [InlineData("Monday~Friday")]
    [InlineData("Monday ~ Friday")]
    [InlineData("rate~.5")]
    [InlineData("Use addr~!=5")]
    [InlineData("x~ y")]
    [InlineData("~")]
    public void Unreadable_English_signs_fail_translation_preflight_and_synthesis(string text)
    {
        Assert.False(FrontEnds.CanSay(text, "en"));
        Assert.Null(FrontEnds.Phonemes(text, "en", "af_heart"));
        Assert.Null(FrontEnds.Phonemes(text, "en", "bm_george"));
    }

    [Theory]
    [InlineData("你看过《ちいかわ》吗？", "zh", false)]
    [InlineData("你看过《Chiikawa》吗？", "zh", true)]
    [InlineData("안녕、元気？", "ja", false)]
    [InlineData("Apexで3人倒した。", "ja", true)]
    [InlineData("Ping 東京 now.", "en", false)]
    [InlineData("Two enemies on the right.", "en", true)]
    public void Only_text_every_word_of_which_the_languages_voice_says_can_be_said(string text, string language, bool said) =>
        Assert.Equal(said, FrontEnds.CanSay(text, language));

    // Punctuation and whitespace the front ends pass on are not sounds: text holding them is said, and what preflight
    // accepts synthesis speaks, every symbol in the voice model's alphabet.
    [Theory]
    [InlineData("（テスト）", "ja", "jf_alpha")]
    [InlineData("「はい」と言った。【注意】", "ja", "jm_kumo")]
    [InlineData("《ちいかわ》を見た。", "ja", "jf_alpha")]
    [InlineData("你好/世界", "zh", "zf_xiaobei")]
    [InlineData("你好-世界[注意]", "zh", "zf_xiaobei")]
    [InlineData("12/12/2026", "zh", "zm_yunxi")]
    [InlineData("1/2026", "zh", "zf_xiaobei")]
    [InlineData("24/7，2026年", "zh", "zf_xiaobei")]
    [InlineData("Two enemies\non the right.\n\tWatch out!", "en", "af_heart")]
    [InlineData("Two  enemies,\r\nright.", "en", "bf_emma")]
    [InlineData("¿Dónde está? ¡Ahí!", "es", "ef_dora")]
    [InlineData("Dijo «hola» (dos veces) y se fue…", "es", "em_alex")]
    [InlineData("谢谢～", "zh", "zf_xiaobei")]
    [InlineData("谢谢♥☆", "zh", "zf_xiaobei")]
    [InlineData("谢谢❤️", "zh", "zf_xiaobei")]
    [InlineData("谢谢❤", "zh", "zf_xiaobei")]
    [InlineData("我们还有50 %血", "zh", "zf_xiaobei")]
    [InlineData("我们还有>10个", "zh", "zf_xiaobei")]
    [InlineData("价格5€", "zh", "zf_xiaobei")]
    [InlineData("ありがとう♪", "ja", "jf_alpha")]
    [InlineData("HPは50 %です", "ja", "jf_alpha")]
    [InlineData("残り<10", "ja", "jf_alpha")]
    [InlineData("価格は5€です", "ja", "jf_alpha")]
    [InlineData("We have >10 left.", "en", "af_heart")]
    [InlineData("Price 5€ or 50 % off.", "en", "af_heart")]
    [InlineData("Me quedan 2❤️3⭐", "es", "ef_dora")]
    [InlineData("Tenemos >10 y 5€ y 50 %.", "es", "ef_dora")]
    public void Text_with_punctuation_and_whitespace_is_said_and_preflight_agrees_with_synthesis(string text, string language, string voice)
    {
        Assert.True(FrontEnds.CanSay(text, language));
        var phonemes = FrontEnds.Phonemes(text, language, voice);
        Assert.NotNull(phonemes);
        Assert.NotEmpty(KokoroPhonemes.Passes(phonemes));
    }

    // A front end that passes on a symbol that is no sound and no punctuation leaves it for the alphabet to refuse:
    // preflight then refuses the text, as synthesis would, rather than voicing it without that symbol.
    [Theory]
    [InlineData("你好<世界", "zh", "zf_xiaobei")]
    public void Text_whose_phonemes_hold_a_symbol_outside_the_alphabet_is_refused_by_preflight_as_by_synthesis(
        string text, string language, string voice)
    {
        var phonemes = FrontEnds.Phonemes(text, language, voice);

        Assert.NotNull(phonemes);
        Assert.Throws<ArgumentException>(() => KokoroPhonemes.Passes(phonemes));
        Assert.False(FrontEnds.CanSay(text, language));
    }

    [Theory]
    [InlineData("", "es")]
    [InlineData("¿¡", "es")]
    [InlineData("「」", "ja")]
    [InlineData("🏆", "en")]
    [InlineData("❤️", "zh")]
    public void Text_with_nothing_to_speak_is_refused_by_preflight_as_by_synthesis(string text, string language) =>
        Assert.False(FrontEnds.CanSay(text, language));

    [Theory]
    [InlineData("¿Hola?", "es", "ef_dora")]
    [InlineData("你好。", "zh", "zf_xiaobei")]
    [InlineData("こんにちは。", "ja", "jm_kumo")]
    [InlineData("Hello.", "en", "bf_emma")]
    public void Each_language_is_spoken_by_its_own_front_end_in_its_own_voices(string text, string language, string voice)
    {
        Assert.NotNull(FrontEnds.Phonemes(text, language, voice));
        Assert.Null(FrontEnds.Phonemes(text, language, language == "en" ? "jf_alpha" : "af_heart"));
        Assert.Null(FrontEnds.Phonemes(text, language, language == "es" ? "zf_xiaobei" : "ef_dora"));
        Assert.Null(FrontEnds.Phonemes(text, "fr", voice));
    }
}
