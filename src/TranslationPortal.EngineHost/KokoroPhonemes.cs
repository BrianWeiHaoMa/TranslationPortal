using System.Globalization;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Kokoro-82M v1.0's phoneme alphabet (its `config.json` vocabulary, Apache-2.0), and how a phoneme string is cut into
/// the inputs it takes in one pass: at most <see cref="MaxPerPass"/> symbols each, so a long translation is spoken whole
/// across several passes rather than cut at the bound (Composition Engines, S11).
/// </summary>
public static class KokoroPhonemes
{
    /// <summary>The symbols one pass takes: the model's 512 positions less the padding at each end.</summary>
    public const int MaxPerPass = 510;

    private const string SentenceEnds = ".!?…";
    private const string ClauseEnds = ",;:—";
    private const long Space = 16;

    private static readonly Dictionary<char, long> Vocabulary = new()
    {
        [';'] = 1,
        [':'] = 2,
        [','] = 3,
        ['.'] = 4,
        ['!'] = 5,
        ['?'] = 6,
        ['—'] = 9,
        ['…'] = 10,
        ['"'] = 11,
        ['('] = 12,
        [')'] = 13,
        ['“'] = 14,
        ['”'] = 15,
        [' '] = 16,
        ['̃'] = 17,
        ['ʣ'] = 18,
        ['ʥ'] = 19,
        ['ʦ'] = 20,
        ['ʨ'] = 21,
        ['ᵝ'] = 22,
        ['ꭧ'] = 23,
        ['A'] = 24,
        ['I'] = 25,
        ['O'] = 31,
        ['Q'] = 33,
        ['S'] = 35,
        ['T'] = 36,
        ['W'] = 39,
        ['Y'] = 41,
        ['ᵊ'] = 42,
        ['a'] = 43,
        ['b'] = 44,
        ['c'] = 45,
        ['d'] = 46,
        ['e'] = 47,
        ['f'] = 48,
        ['h'] = 50,
        ['i'] = 51,
        ['j'] = 52,
        ['k'] = 53,
        ['l'] = 54,
        ['m'] = 55,
        ['n'] = 56,
        ['o'] = 57,
        ['p'] = 58,
        ['q'] = 59,
        ['r'] = 60,
        ['s'] = 61,
        ['t'] = 62,
        ['u'] = 63,
        ['v'] = 64,
        ['w'] = 65,
        ['x'] = 66,
        ['y'] = 67,
        ['z'] = 68,
        ['ɑ'] = 69,
        ['ɐ'] = 70,
        ['ɒ'] = 71,
        ['æ'] = 72,
        ['β'] = 75,
        ['ɔ'] = 76,
        ['ɕ'] = 77,
        ['ç'] = 78,
        ['ɖ'] = 80,
        ['ð'] = 81,
        ['ʤ'] = 82,
        ['ə'] = 83,
        ['ɚ'] = 85,
        ['ɛ'] = 86,
        ['ɜ'] = 87,
        ['ɟ'] = 90,
        ['ɡ'] = 92,
        ['ɥ'] = 99,
        ['ɨ'] = 101,
        ['ɪ'] = 102,
        ['ʝ'] = 103,
        ['ɯ'] = 110,
        ['ɰ'] = 111,
        ['ŋ'] = 112,
        ['ɳ'] = 113,
        ['ɲ'] = 114,
        ['ɴ'] = 115,
        ['ø'] = 116,
        ['ɸ'] = 118,
        ['θ'] = 119,
        ['œ'] = 120,
        ['ɹ'] = 123,
        ['ɾ'] = 125,
        ['ɻ'] = 126,
        ['ʁ'] = 128,
        ['ɽ'] = 129,
        ['ʂ'] = 130,
        ['ʃ'] = 131,
        ['ʈ'] = 132,
        ['ʧ'] = 133,
        ['ʊ'] = 135,
        ['ʋ'] = 136,
        ['ʌ'] = 138,
        ['ɣ'] = 139,
        ['ɤ'] = 140,
        ['χ'] = 142,
        ['ʎ'] = 143,
        ['ʒ'] = 147,
        ['ʔ'] = 148,
        ['ˈ'] = 156,
        ['ˌ'] = 157,
        ['ː'] = 158,
        ['ʰ'] = 162,
        ['ʲ'] = 164,
        ['↓'] = 169,
        ['→'] = 171,
        ['↗'] = 172,
        ['↘'] = 173,
        ['ᵻ'] = 177,
    };

    private static readonly HashSet<long> SentenceEndIds = [.. SentenceEnds.Select(symbol => Vocabulary[symbol])];
    private static readonly HashSet<long> ClauseEndIds = [.. ClauseEnds.Select(symbol => Vocabulary[symbol])];

    /// <summary>
    /// <paramref name="phonemes"/> as a front end's marks that are not sounds leave them for <see cref="Passes"/>: every
    /// whitespace character a space, and punctuation and pictographs outside the alphabet (Japanese brackets, Spanish
    /// opening marks, a slash, a tilde or a heart a front end passes on) left out; a letter, digit, combining mark, or a
    /// mathematical or currency sign, each of which stands for a sound or a word, stays for <see cref="Passes"/> to refuse.
    /// </summary>
    public static string WithoutSilentMarks(string phonemes) =>
        new([.. phonemes.Select(symbol => char.IsWhiteSpace(symbol) ? ' ' : symbol)
            .Where(symbol => Vocabulary.ContainsKey(symbol) || !IsSilent(symbol))]);

    /// <summary>
    /// <paramref name="phonemes"/> as the model's symbol numbers, in passes of at most <see cref="MaxPerPass"/>, each cut
    /// after the last sentence end that fits, else the last clause end, else the last space, else at the bound; spaces at a
    /// cut are dropped, and nothing to speak gives no pass. A symbol outside the alphabet throws rather than being left
    /// out, so a sound the model cannot make is never silently dropped from what is shown as voiced (G18).
    /// </summary>
    /// <exception cref="ArgumentException">A symbol of <paramref name="phonemes"/> is outside the alphabet; the message quotes nothing of it.</exception>
    public static IReadOnlyList<long[]> Passes(string phonemes)
    {
        var symbols = phonemes.Select(symbol => Vocabulary.TryGetValue(symbol, out var id)
            ? id
            : throw new ArgumentException("A phoneme is outside the voice model's alphabet.", nameof(phonemes))).ToList();
        List<long[]> passes = [];
        var start = 0;
        while (true)
        {
            while (start < symbols.Count && symbols[start] == Space)
            {
                start++;
            }

            if (symbols.Count - start <= MaxPerPass)
            {
                if (start < symbols.Count)
                {
                    passes.Add([.. symbols.Skip(start)]);
                }

                return passes;
            }

            var end = CutAfter(symbols, start, SentenceEndIds.Contains) ?? CutAfter(symbols, start, ClauseEndIds.Contains)
                ?? CutAfter(symbols, start, symbol => symbol == Space) ?? start + MaxPerPass;
            var length = end - start;
            while (symbols[start + length - 1] == Space)
            {
                length--;
            }

            passes.Add([.. symbols.GetRange(start, length)]);
            start = end;
        }
    }

    // Punctuation, pictographs, modifier signs, and the tilde Japanese and Mandarin write to draw a word out ("谢谢～").
    private static bool IsSilent(char symbol) =>
        char.IsPunctuation(symbol) || symbol == '~'
        || CharUnicodeInfo.GetUnicodeCategory(symbol) is UnicodeCategory.OtherSymbol or UnicodeCategory.ModifierSymbol;

    // The position just after the last symbol matching within one pass from start, if any.
    private static int? CutAfter(List<long> symbols, int start, Func<long, bool> matches)
    {
        for (var at = start + MaxPerPass - 1; at > start; at--)
        {
            if (matches(symbols[at]))
            {
                return at + 1;
            }
        }

        return null;
    }
}
