using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MisakiSharp;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Kokoro's English front end (S11, Foundations Local inference): MisakiSharp's, as its source builds it without the
/// parts R9 excludes, after the app's own number routine (T5). An American voice reads American English and a British
/// voice British English, as Kokoro's voices are named: <c>a…</c> and <c>b…</c>.
/// </summary>
public sealed partial class EnglishFrontEnd
{
    // What the front end gives a word it could not say.
    private const string Unknown = "❓";

    private readonly EnglishG2P american;
    private readonly EnglishG2P british;

    private EnglishFrontEnd(EnglishG2P american, EnglishG2P british)
    {
        this.american = american;
        this.british = british;
    }

    /// <summary>Loads both lexicons, the tokenizer and the tagger, so no step waits on them.</summary>
    public static EnglishFrontEnd Load()
    {
        var front = new EnglishFrontEnd(new EnglishG2P(british: false, unk: Unknown), new EnglishG2P(british: true, unk: Unknown));
        _ = front.Phonemes("Ready.", "af");
        _ = front.Phonemes("Ready.", "bf");
        return front;
    }

    /// <summary>
    /// <paramref name="text"/> as the phonemes <paramref name="voice"/> speaks, numbers in words and every word the
    /// lexicon lacks spelled; null when the voice is not an English one, or a word cannot be said, as one in another
    /// script, since the translation shown must be what is voiced (G18); null too when the text holds an inline form misaki
    /// reads as a control, as a typed line under a same-language profile can (Composition Engines). Silent emoji clusters
    /// separate surrounding words and numbers without being said.
    /// </summary>
    public string? Phonemes(string text, string voice)
    {
        var dialect = voice.StartsWith('a') ? american : voice.StartsWith('b') ? british : null;
        if (dialect is null || HasUnsupportedSign(text) || HasUnreadableSupplementary(text.Normalize(NormalizationForm.FormKC))
            || ReplyText.HoldsInlineForm(text))
        {
            return null;
        }

        var normalized = DrawnOutWord().Replace(Normalized(text), "");
        if (UnsupportedArithmetic().IsMatch(normalized))
        {
            return null;
        }

        var said = SpokenNumbers.English(normalized);
        // Misaki can silently discard a sign in punctuation or while spelling a word. Check the text while we still have it.
        if (ReplyText.HoldsInlineForm(said)
            || said.Any(c => char.IsNumber(c) || char.GetUnicodeCategory(c) is UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol))
        {
            return null;
        }

        var phonemes = dialect.Phonemize(said).Phonemes;
        return phonemes.Contains(Unknown, StringComparison.Ordinal) ? null : phonemes;
    }

    private static bool HasUnsupportedSign(string text)
    {
        var followsBase = false;
        foreach (var rune in text.EnumerateRunes())
        {
            // Normalization can turn a currency into letters (₨ → Rs) or discard an arithmetic sign as silent emoji.
            // It also flattens powers (5² → 52), but superscript cents after a decimal point are digits.
            var category = Rune.GetUnicodeCategory(rune);
            if ((category == UnicodeCategory.CurrencySymbol && char.GetUnicodeCategory(rune.ToString().Normalize(NormalizationForm.FormKC), 0) != category)
                || (rune.Value > 0xFFFF && category == UnicodeCategory.MathSymbol)
                || (followsBase && rune.Value is '¹' or '²' or '³' or '⁰' or >= '⁴' and <= '⁹')
                || rune.Value is '➕' or '➖' or '➗' or '✖' or 0x1F7F0)
            {
                return true;
            }

            followsBase = Rune.IsLetterOrDigit(rune) || rune.Value == ')';
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="composed"/> (already NFKC-normalized) holds a supplementary letter, digit, or number that
    /// the BMP voice front ends cannot read and must refuse rather than drop silently (G18).
    /// </summary>
    internal static bool HasUnreadableSupplementary(string composed)
    {
        foreach (var rune in composed.EnumerateRunes())
        {
            if (rune.Value > 0xFFFF && (Rune.IsLetterOrDigit(rune) || Rune.IsNumber(rune)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="rune"/> (already NFKC-normalized) belongs to a silent emoji/pictograph cluster:
    /// supplementary non-letter/non-number symbols (excluding Ideographic Variation Selectors <c>U+E0100..U+E01EF</c>),
    /// BMP <see cref="UnicodeCategory.OtherSymbol"/> pictographs other than the spoken degree sign (<c>°</c>),
    /// variation selectors (<c>U+FE0E</c>, <c>U+FE0F</c>), zero-width joiner (<c>U+200D</c>), and combining enclosing
    /// keycap (<c>U+20E3</c>).
    /// </summary>
    internal static bool IsSilentEmoji(Rune rune) =>
        rune.Value > 0xFFFF
            ? rune.Value is < 0xE0100 or > 0xE01EF && !Rune.IsLetterOrDigit(rune) && !Rune.IsNumber(rune)
            : rune.Value is 0xFE0E or 0xFE0F or 0x200D or 0x20E3
              || (rune.Value != '°' && Rune.GetUnicodeCategory(rune) == UnicodeCategory.OtherSymbol);

    /// <summary>
    /// <paramref name="text"/> as the front end reads it: compatibility forms as the characters they stand for ("𝟚" is "2",
    /// "½" is "1⁄2", and "1½" is "1 1⁄2", not "11⁄2"); Ideographic Variation Selectors (<c>U+E0100..U+E01EF</c>) drop
    /// without splitting words; silent emoji clusters (supplementary and BMP pictographs with their variation selectors and
    /// joiners) act as a space boundary between surrounding non-whitespace characters so adjacent digits or words never
    /// merge, while a standalone silent emoji normalizes to empty.
    /// </summary>
    internal static string Normalized(string text)
    {
        var whole = FractionAfterDigit().Replace(text, " ").Normalize(NormalizationForm.FormKC);
        var normalized = new StringBuilder(whole.Length);
        var pendingSeparator = false;
        foreach (var rune in whole.EnumerateRunes())
        {
            if (rune.Value is >= 0xE0100 and <= 0xE01EF)
            {
                // Kanji glyph selectors must not split place names or compounds ("葛󠄀飾", "重󠄀庆").
                continue;
            }

            if (IsSilentEmoji(rune))
            {
                pendingSeparator = normalized.Length > 0 && !char.IsWhiteSpace(normalized[^1]);
                continue;
            }

            if (rune.Value > 0xFFFF)
            {
                pendingSeparator = false;
                continue;
            }

            var symbol = (char)rune.Value;
            if (pendingSeparator)
            {
                if (!char.IsWhiteSpace(symbol))
                {
                    normalized.Append(' ');
                }

                pendingSeparator = false;
            }

            normalized.Append(symbol);
        }

        return normalized.ToString();
    }

    // Between a digit and one of Unicode's fraction characters.
    [GeneratedRegex(@"(?<=\d)(?=[¼-¾⅐-⅞])")]
    private static partial Regex FractionAfterDigit();

    // The tilde of "Let's go~" or "See you later ~" draws a word out and says nothing. One that can stand for a range or
    // an approximation ("5~10", "~20", "7 pm~", "Monday ~ Friday") or belong to a name ("report.txt~") stays, for the
    // front end to reject. Taking each run whole keeps a long one from being read again from every tilde in it.
    [GeneratedRegex(@"(?<!~)(?>~+)(?:(?<=" + WordBeforeTilde + @"~+)(?=" + ClosingMarks + @"(?:\s|$))" +
        "|(?<=" + WordBeforeTilde + @"[ \t]+~+)(?=" + ClosingMarks + @"\s*$))")]
    private static partial Regex DrawnOutWord();

    private const string ClosingMarks = @"[.,;:!?'""”)]*";
    private const string WordBeforeTilde = @"(?<![^\s(""“'‘-])(?<!\p{N}[ \t]*)\p{L}[\p{L}\p{M}'’]+" + ClosingMarks;

    // ASCII operators can look like emphasis or hyphens. Include uneven spacing between variables and
    // a minus before a nonnumeric operand, leaving signed amounts (including -CN¥ and -JP¥) to SpokenNumbers.
    [GeneratedRegex(@"[\p{L}\d)](?:[*^]+|\s+[*^]+\s+)[-−]?[\p{L}\d(]|\d\s*[*^]+|[*^]+\s*[-−]?\d" +
        @"|\b\p{L}\s*[*^]+\s*\p{L}\b|\p{Sm}\s*-(?!\p{L}{2}¥)[(\p{L}]")]
    private static partial Regex UnsupportedArithmetic();
}
