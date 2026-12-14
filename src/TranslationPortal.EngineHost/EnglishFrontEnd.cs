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
    /// reads as a control, as a typed line under a same-language profile can (Composition Engines). Symbols that are not
    /// words, as emoji, are not said.
    /// </summary>
    public string? Phonemes(string text, string voice)
    {
        var dialect = voice.StartsWith('a') ? american : voice.StartsWith('b') ? british : null;
        if (dialect is null)
        {
            return null;
        }

        var said = SpokenNumbers.English(Normalized(text));
        if (ReplyText.HoldsInlineForm(said))
        {
            return null;
        }

        var phonemes = dialect.Phonemize(said).Phonemes;
        return phonemes.Contains(Unknown, StringComparison.Ordinal) ? null : phonemes;
    }

    /// <summary>
    /// <paramref name="text"/> as the front end reads it: compatibility forms as the characters they stand for ("𝟚" is "2",
    /// "½" is "1⁄2", and "1½" is "1 1⁄2", not "11⁄2"); then what lies outside the Basic Multilingual Plane, emoji above all,
    /// set aside, as the front end cannot take a character in two halves.
    /// </summary>
    internal static string Normalized(string text)
    {
        var whole = FractionAfterDigit().Replace(text, " ");
        return new string([.. whole.Normalize(NormalizationForm.FormKC).Where(symbol => !char.IsSurrogate(symbol))]);
    }

    // Between a digit and one of Unicode's fraction characters.
    [GeneratedRegex(@"(?<=\d)(?=[¼-¾⅐-⅞])")]
    private static partial Regex FractionAfterDigit();
}
