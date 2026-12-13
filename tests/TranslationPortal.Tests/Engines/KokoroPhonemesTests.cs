using TranslationPortal.EngineHost;

namespace TranslationPortal.Tests.Engines;

/// <summary>How the engine host cuts a phoneme string into the voice model's passes ("gives one whole clip"), which needs no model (R8).</summary>
public sealed class KokoroPhonemesTests
{
    private const string Sentence = "tˈu ˈɛnəmiz ˈɔn ðə ɹˈIt, wˈɑʧ ˈWt.";

    [Fact]
    public void A_string_several_times_the_bound_is_kept_whole_across_passes_each_cut_after_a_sentence()
    {
        var phonemes = string.Join(' ', Enumerable.Repeat(Sentence, 60)) + " lˈæst wˈɜɹd";

        var passes = KokoroPhonemes.Passes(phonemes);

        Assert.True(passes.Count >= 4, $"{passes.Count} passes");
        Assert.All(passes, pass => Assert.InRange(pass.Length, 1, KokoroPhonemes.MaxPerPass));
        // Joined with the spaces dropped at each cut, the passes are every symbol in order, the last word included.
        var whole = KokoroPhonemes.Passes(phonemes.Replace(" ", "", StringComparison.Ordinal)).SelectMany(pass => pass);
        Assert.Equal(whole, passes.SelectMany(pass => pass.Where(symbol => symbol != Symbols("a a")[1])));
        Assert.All(passes.SkipLast(1), pass => Assert.Equal(Symbol('.'), pass[^1]));
        Assert.Equal(Symbols("lˈæst wˈɜɹd"), passes[^1][^Symbols("lˈæst wˈɜɹd").Length..]);
    }

    [Fact]
    public void Without_a_sentence_end_a_pass_is_cut_after_a_clause_then_a_space_then_at_the_bound()
    {
        var clauses = string.Join(", ", Enumerable.Repeat("tˈu ˈɛnəmiz", 60));
        var words = string.Join(' ', Enumerable.Repeat("ˈɛnəmiz", 100));
        var unbroken = new string('a', 1_200);

        Assert.All(KokoroPhonemes.Passes(clauses).SkipLast(1), pass => Assert.Equal(Symbol(','), pass[^1]));
        Assert.All(KokoroPhonemes.Passes(words).SkipLast(1), pass => Assert.Equal(Symbol('z'), pass[^1]));
        Assert.Equal([510, 510, 180], KokoroPhonemes.Passes(unbroken).Select(pass => pass.Length));
    }

    // A sound outside the model's alphabet fails loudly instead of being dropped, so nothing shown goes unvoiced (G18): a
    // symbol Kokoro cannot speak is refused, where it was once left out as Kokoro's own pipeline does.
    [Theory]
    [InlineData("a❓b")]
    [InlineData("t̪a")]
    [InlineData("ɱa")]
    [InlineData("a5")]
    [InlineData("aZ")]
    [InlineData("«a»")]
    [InlineData("a\nb")]
    public void A_symbol_outside_the_alphabet_is_refused_and_the_refusal_quotes_none_of_it(string phonemes)
    {
        var refused = Assert.Throws<ArgumentException>(() => KokoroPhonemes.Passes(phonemes));

        Assert.Equal("A phoneme is outside the voice model's alphabet. (Parameter 'phonemes')", refused.Message);
    }

    [Fact]
    public void Nothing_to_speak_gives_no_pass()
    {
        Assert.Empty(KokoroPhonemes.Passes(""));
        Assert.Empty(KokoroPhonemes.Passes("   "));
    }

    [Fact]
    public void Whitespace_becomes_a_space_and_punctuation_and_pictographs_outside_the_alphabet_are_left_out_but_no_sound_is()
    {
        Assert.Equal("a b c ab", KokoroPhonemes.WithoutSilentMarks("a\nb\tc «a»[b]"));
        Assert.Equal("ab", KokoroPhonemes.WithoutSilentMarks("¿a¡b"));
        Assert.Equal("a, (b)!", KokoroPhonemes.WithoutSilentMarks("a, (b)!"));
        Assert.Equal("ab", KokoroPhonemes.WithoutSilentMarks("a~♥♪b"));
        Assert.Equal("a+ɱt̪5", KokoroPhonemes.WithoutSilentMarks("a+ɱt̪5"));
    }

    private static long Symbol(char symbol) => Assert.Single(Assert.Single(KokoroPhonemes.Passes(symbol.ToString())));

    private static long[] Symbols(string phonemes) => Assert.Single(KokoroPhonemes.Passes(phonemes));
}
