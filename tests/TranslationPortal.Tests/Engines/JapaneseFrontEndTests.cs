using MisakiSharp;
using TranslationPortal.EngineHost;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The engine host's Japanese front end, which needs no model (R8): every word and number of the text comes out as sound
/// the voice model speaks, so the translation shown is what is voiced (G18, S11), or the text is refused.
/// </summary>
[Collection(RealLocalEngine.Collection)]
public sealed class JapaneseFrontEndTests
{
    private static readonly EnglishFrontEnd English = EnglishFrontEnd.Load();
    private static readonly JapaneseFrontEnd FrontEnd = JapaneseFrontEnd.Load(English);
    private static readonly FrontEnds FrontEnds = FrontEnds.Load();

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
    [InlineData("HPは50 %です", "HPは50%です")]
    [InlineData("HPは50  %です", "HPは50%です")]
    [InlineData("価格は5€です", "価格は五ユーロです")]
    [InlineData("価格は5 €です", "価格は五ユーロです")]
    [InlineData("500¥", "五百円")]
    [InlineData("500 CN¥", "五百元")]
    [InlineData("2🏆1", "2 1")]
    [InlineData("Go🔥now", "Go now")]
    [InlineData("2❤️3⭐", "2 3")]
    [InlineData("葛󠄀飾に行く", "葛飾に行く")]
    [InlineData("残り>10", "残り ダイ成り 十")]
    [InlineData("残り<10", "残り ショー成り 十")]
    [InlineData("参加者は<10人です", "参加者は ショー成り 十人です")]
    [InlineData("5<1⁄2", "五 ショー成り 二分の一")]
    [InlineData("5<6", "五 ショー成り 六")]
    [InlineData("5 < 6", "五 ショー成り 六")]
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
    [InlineData("<tag>を使う")]
    [InlineData("a < b")]
    [InlineData("10 >")]
    [InlineData("<10>")]
    public void Non_numeric_angle_brackets_and_bare_signs_cannot_be_said(string text) =>
        Assert.False(FrontEnds.CanSay(text, "ja"));

    [Fact]
    public void Emoji_and_comparison_signs_keep_adjacent_numbers_and_directions_distinct()
    {
        Assert.NotEqual(FrontEnd.Phonemes("21", "jf_alpha"), FrontEnd.Phonemes("2🏆1", "jf_alpha"));
        Assert.NotEqual(FrontEnd.Phonemes("残り<10", "jf_alpha"), FrontEnd.Phonemes("残り>10", "jf_alpha"));
        Assert.NotEqual(FrontEnd.Phonemes("価格は5です", "jf_alpha"), FrontEnd.Phonemes("価格は5€です", "jf_alpha"));
        Assert.NotEqual(FrontEnd.Phonemes("HPは50です", "jf_alpha"), FrontEnd.Phonemes("HPは50 %です", "jf_alpha"));
    }

    [Theory]
    [InlineData("残り>10", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData("5>6", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData("5 > 6", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData(">10", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData("参加者は>10人です", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData("5>1⁄2", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData("残り>-5", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData("残り>¥500", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData("HP>50%", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData("「>10」", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData("5.5>2.5", "dai naɾʲi", "oːnaɾʲi")]
    [InlineData("残り<10", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("5<6", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("5 < 6", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("<10", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("参加者は<10人です", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("5<1⁄2", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("残り<-5", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("残り<¥500", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("HP<50%", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("「<10」", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("5.5<2.5", "ɕoː naɾʲi", "ko naɾʲi")]
    [InlineData("残り時間は<10分", "ɕoː naɾʲi ʥɨː pɯɴ", "ʥɨːbɯɴ")]
    [InlineData("残り時間は>10分", "dai naɾʲi ʥɨː pɯɴ", "ʥɨːbɯɴ")]
    [InlineData("1人<10分", "ɕoː naɾʲi ʥɨː pɯɴ", "ʥɨːbɯɴ")]
    [InlineData("1人>10分", "dai naɾʲi ʥɨː pɯɴ", "ʥɨːbɯɴ")]
    public void Numeric_comparison_signs_are_read_as_dainari_and_shonari(string text, string expectedReading, string wrongReading)
    {
        var phonemes = FrontEnds.Phonemes(text, "ja", "jf_alpha");

        Assert.NotNull(phonemes);
        Assert.Contains(expectedReading, phonemes, StringComparison.Ordinal);
        Assert.DoesNotContain(wrongReading, phonemes, StringComparison.Ordinal);
        Assert.Equal(phonemes.Trim().Length, KokoroPhonemes.Passes(phonemes).Single().Length);
    }

    [Theory]
    [InlineData("af_heart")]
    [InlineData("zf_xiaobei")]
    public void A_voice_that_is_not_japanese_has_no_japanese_phonemes(string voice) =>
        Assert.Null(FrontEnd.Phonemes("こんにちは。", voice));

    [Theory]
    [InlineData("待ってー", "maʔteː")]
    [InlineData("助けてー！", "tasɨke teː!")]
    [InlineData("ありがとうー", "aɾʲiɡatoː")]
    [InlineData("了解ー", "ɾʲoːkaiː")]
    [InlineData("待ってーー", "maʔteː")]
    [InlineData("待ってー、助けてー！", "maʔteː tasɨke teː!")]
    [InlineData("待ってー今行く", "maʔteː ima ikɯ")]
    public void Drawn_out_vowel_marks_extend_the_preceding_syllable_and_stay_within_kokoros_alphabet(string text, string expected)
    {
        Assert.Equal(expected, JapaneseG2P.Phonemize(text));
        var phonemes = FrontEnd.Phonemes(text, "jf_alpha")!;
        Assert.Equal(expected, phonemes);
        Assert.Equal(phonemes.Trim().Length, KokoroPhonemes.Passes(phonemes).Single().Length);
    }

    [Theory]
    [InlineData("ー")]
    [InlineData("ーー")]
    [InlineData("！ー")]
    [InlineData("、ー")]
    [InlineData("「ー」")]
    [InlineData("待って！ー")]
    [InlineData("待って、ー")]
    [InlineData("ー待って")]
    [InlineData("っー")]
    public void A_drawn_out_vowel_mark_with_no_preceding_voiced_syllable_is_refused(string text)
    {
        Assert.Null(JapaneseG2P.Phonemize(text));
        Assert.Null(FrontEnd.Phonemes(text, "jf_alpha"));
    }

    [Theory]
    [InlineData("来てー", "kʲi teː")]
    [InlineData("やったー", "jaʔtaː")]
    public void Words_already_holding_a_drawn_out_vowel_mark_keep_their_exact_phonemes(string text, string expected)
    {
        Assert.Equal(expected, JapaneseG2P.Phonemize(text));
        Assert.Equal(expected, FrontEnd.Phonemes(text, "jf_alpha"));
    }

    [RealModelsFact]
    public async Task Real_kokoro_synthesizes_words_ending_in_a_drawn_out_vowel_mark_and_refuses_a_bare_mark()
    {
        var set = LocalModelPresets.All.First(candidate =>
        {
            using var probe = LocalModels.Open(RealModelsFactAttribute.DataFolder!, candidate.Manifest, send: null);
            return probe.State.IsReady;
        });
        using var models = LocalModels.Open(RealModelsFactAttribute.DataFolder!, set.Manifest, send: null);
        using var host = new RealEngineHost(EngineHostWire.CpuBuildsOnly);
        var loaded = await host.Answer(host.Send(new EngineHostRequest(
            0, EngineHostWire.Load, RecognitionModel: RealEngineHost.TestModel, VoiceModel: models.VoiceModelPath,
            Voices: new Dictionary<string, string> { ["jf_alpha"] = models.VoicePaths["jf_alpha"] })), TimeSpan.FromSeconds(60));
        Assert.Null(loaded.Cause);

        foreach (var phrase in new[] { "待ってー", "助けてー！", "ありがとうー", "了解ー" })
        {
            var voiced = await host.Answer(
                host.Send(LocalEngineHost.SynthesisRequest(0, phrase, Language.Japanese, "jf_alpha", VoiceSpeed.Normal)),
                TimeSpan.FromSeconds(60));
            Assert.Null(voiced.Cause);
            Assert.Equal(24_000, voiced.SampleRate);
            Assert.NotNull(voiced.Samples);
            Assert.Contains(EngineHostWire.Samples(voiced.Samples!), sample => sample != 0f);
        }

        var bare = await host.Answer(
            host.Send(LocalEngineHost.SynthesisRequest(0, "ー", Language.Japanese, "jf_alpha", VoiceSpeed.Normal)),
            TimeSpan.FromSeconds(60));
        Assert.Equal(EngineHostWire.Causes.StepFailed, bare.Cause);
        Assert.Null(bare.Samples);
    }
}
