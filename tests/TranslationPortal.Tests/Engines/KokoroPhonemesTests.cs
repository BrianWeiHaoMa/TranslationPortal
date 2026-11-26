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

    [Fact]
    public void A_symbol_outside_the_alphabet_is_left_out_and_nothing_to_speak_gives_no_pass()
    {
        Assert.Equal(Symbols("ab"), Assert.Single(KokoroPhonemes.Passes("a❓b")));
        Assert.Empty(KokoroPhonemes.Passes("   "));
        Assert.Empty(KokoroPhonemes.Passes("❓"));
    }

    private static long Symbol(char symbol) => Assert.Single(Assert.Single(KokoroPhonemes.Passes(symbol.ToString())));

    private static long[] Symbols(string phonemes) => Assert.Single(KokoroPhonemes.Passes(phonemes));
}
