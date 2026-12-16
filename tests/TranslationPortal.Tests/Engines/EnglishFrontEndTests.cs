using TranslationPortal.EngineHost;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// The engine host's English front end, which needs no model (R8): every word of the text comes out as sound the voice
/// model speaks, so the translation shown is what is voiced (G18, T5, S11).
/// </summary>
public sealed class EnglishFrontEndTests
{
    private static readonly EnglishFrontEnd FrontEnd = EnglishFrontEnd.Load();

    [Theory]
    // A made-up name, Z-O-R-B-L-A-X, in American and in British English.
    [InlineData("Zorblax", "af_heart", "zˌiˌOˌɑɹbˌiˌɛlˌAˈɛks")]
    [InlineData("Zorblax", "bf_emma", "zˌiːˌQˌɑːbˌiːˌɛlˌAˈɛks")]
    // An abbreviation in capitals, X-Q-Z.
    [InlineData("XQZ", "am_michael", "ˌɛkskjˌuzˈi")]
    // Accents set aside: Z-O-R-B-L-E-X; and an unaccented Latin letter made plain: Z-O-R-B-L-A-X.
    [InlineData("Zörblëx", "af_heart", "zˌiˌOˌɑɹbˌiˌɛlˌiˈɛks")]
    [InlineData("Zørblax", "af_heart", "zˌiˌOˌɑɹbˌiˌɛlˌAˈɛks")]
    public void A_word_the_lexicon_lacks_is_spelled_letter_by_letter(string word, string voice, string spelled) =>
        Assert.Equal(spelled, FrontEnd.Phonemes(word, voice));

    [Fact]
    public void Only_the_words_the_lexicon_lacks_are_spelled()
    {
        Assert.Equal(FrontEnd.Phonemes("Captain", "af_heart") + " zˌiˌOˌɑɹbˌiˌɛlˌAˈɛks", FrontEnd.Phonemes("Captain-Zorblax", "af_heart"));
        Assert.Contains("ˌɛkskjˌuzˈi", FrontEnd.Phonemes("Tell XQZ to move.", "af_heart"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("3 enemies on the left.", "three enemies on the left.")]
    [InlineData("It is 2026.", "It is two thousand twenty-six.")]
    [InlineData("Wait 1.5 seconds.", "Wait one point five seconds.")]
    [InlineData("Take the 3rd door.", "Take the third door.")]
    [InlineData("The buy-in is $1.50.", "The buy-in is one dollar and fifty cents.")]
    [InlineData("Bring $20.", "Bring twenty dollars.")]
    [InlineData("Use the 2× scope.", "Use the two times scope.")]
    [InlineData("He has 1/2 HP.", "He has one slash two HP.")]
    [InlineData("I need ½ HP.", "I need one half HP.")]
    [InlineData("Wait 1½ minutes.", "Wait one and one half minutes.")]
    [InlineData("Ping the 𝟚nd spot.", "Ping the second spot.")]
    [InlineData("Take #1.", "Take number one.")]
    [InlineData("It costs ¥500 or 5 yen.", "It costs five hundred yen or five yen.")]
    [InlineData("It costs ￥500.", "It costs five hundred yen.")]
    [InlineData("It costs CN¥500.", "It costs five hundred yuan.")]
    [InlineData("Temperature is 30°C today.", "Temperature is thirty degrees Celsius today.")]
    [InlineData("Temperature is 30℃, or 86℉.", "Temperature is thirty degrees Celsius, or eighty-six degrees Fahrenheit.")]
    [InlineData("Turn 90° left.", "Turn ninety degrees left.")]
    [InlineData("We have >10 left.", "We have greater than 10 left.")]
    [InlineData("We have <10 left.", "We have less than 10 left.")]
    [InlineData("Price 5€.", "Price 5 euros.")]
    [InlineData("Price 5 €.", "Price 5 euros.")]
    [InlineData("We have 50 % left.", "We have 50% left.")]
    [InlineData("We have 50  % left.", "We have 50% left.")]
    [InlineData("2🏆1", "2 1")]
    [InlineData("Go🔥now", "Go now")]
    [InlineData("2❤️3⭐", "2 3")]
    [InlineData("1️⃣2️⃣", "1 2")]
    public void Numbers_are_spoken_as_the_words_they_stand_for(string text, string words)
    {
        Assert.Equal(FrontEnd.Phonemes(words, "af_heart"), FrontEnd.Phonemes(text, "af_heart"));
        Assert.Equal(FrontEnd.Phonemes(words, "bm_george"), FrontEnd.Phonemes(text, "bm_george"));
    }

    [Theory]
    [InlineData("Captain M said: \"Move to B-12, now!\" — and watch the café (50% off).")]
    [InlineData("Zorblax and XQZ will meet at 3rd street at 7:30 tonight; bring $20.")]
    [InlineData("Nice play 🔥, Đorđe!")]
    public void Every_symbol_given_to_the_voice_model_is_one_it_speaks(string text)
    {
        var phonemes = FrontEnd.Phonemes(text, "af_heart")!;

        // The voice model's input leaves out a symbol outside its alphabet; none may be there to leave out.
        Assert.Equal(phonemes.Trim().Length, KokoroPhonemes.Passes(phonemes).Single().Length);
        Assert.DoesNotContain("❓", phonemes, StringComparison.Ordinal);
    }

    [Theory]
    // A word in a script whose letters have no English names: the whole text is refused rather than voiced without it.
    [InlineData("Ping 東京 now.")]
    [InlineData("Москва is far.")]
    [InlineData("Ping 𠮷 now.")]
    [InlineData("Take 𐒠 now.")]
    [InlineData("Use <tag> here.")]
    [InlineData("a < b")]
    [InlineData("10 >")]
    [InlineData("<10>")]
    [InlineData("->10")]
    public void A_text_with_a_word_that_cannot_be_said_has_no_phonemes(string text) =>
        Assert.Null(FrontEnd.Phonemes(text, "af_heart"));

    [Fact]
    public void Emoji_and_comparison_signs_keep_adjacent_numbers_and_directions_distinct()
    {
        Assert.NotEqual(FrontEnd.Phonemes("21", "af_heart"), FrontEnd.Phonemes("2🏆1", "af_heart"));
        Assert.NotEqual(FrontEnd.Phonemes("We have <10 left.", "af_heart"), FrontEnd.Phonemes("We have >10 left.", "af_heart"));
        Assert.NotEqual(FrontEnd.Phonemes("Price 5", "af_heart"), FrontEnd.Phonemes("Price 5€", "af_heart"));
        Assert.NotEqual(FrontEnd.Phonemes("We have 50 left.", "af_heart"), FrontEnd.Phonemes("We have 50 % left.", "af_heart"));
    }

    // Text that reaches synthesis from no engine step, as a typed line under a same-language profile, can hold misaki's
    // inline form, which would voice other words than those shown (G18): such text has no phonemes, so synthesis fails.
    [Theory]
    [InlineData("Say [hello](/kˈæt/) now.", "af_heart")]
    [InlineData("Say [hello](/kˈæt/) now.", "bf_emma")]
    [InlineData("[Two](+2) enemies.", "af_heart")]
    [InlineData("Wait [3](#a#) seconds.", "am_michael")]
    [InlineData("Move [left](then right).", "af_heart")]
    [InlineData("It is [here]().", "af_heart")]
    [InlineData("Say ［hello］（/kˈæt/） now.", "af_heart")]
    [InlineData("Say [hello]😀(/kˈæt/) now.", "af_heart")]
    [InlineData("Say [hello]❤️(/kˈæt/) now.", "af_heart")]
    [InlineData("Say [Two]😀(+2) now.", "af_heart")]
    [InlineData("Say [Two]❤️(+2) now.", "af_heart")]
    [InlineData("Say ［hello］⑴ now.", "af_heart")]
    [InlineData("Use ［gate］（🔥42）.", "af_heart")]
    public void A_text_holding_an_inline_form_has_no_phonemes(string text, string voice) =>
        Assert.Null(FrontEnd.Phonemes(text, voice));

    [Theory]
    [InlineData("Brackets [alone] and (alone) stay.")]
    [InlineData("Say [hello] (now).")]
    [InlineData("Say ［hello］ now.")]
    [InlineData("Use [A]❤️(for backup).")]
    public void Brackets_that_make_no_inline_form_are_said(string text) =>
        Assert.NotNull(FrontEnd.Phonemes(text, "af_heart"));

    [Theory]
    [InlineData("jf_alpha")]
    [InlineData("zf_xiaobei")]
    public void A_voice_that_is_not_english_has_no_english_phonemes(string voice) =>
        Assert.Null(FrontEnd.Phonemes("Hello.", voice));
}
