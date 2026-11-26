using System.Globalization;
using System.Text;

namespace MisakiSharp;

/// <summary>
/// Written for TranslationPortal, in place of MisakiSharp's espeak fallback (R9): a word the lexicon lacks is spelled
/// letter by letter (T5), so the voice says something for every word the transcript shows (G18).
/// </summary>
public sealed partial class EnglishG2P
{
    public sealed partial class Lexicon
    {
        // Latin letters with no accent to set aside, as the English letters they are written for.
        private static readonly Dictionary<char, string> PlainLetters = new()
        {
            ['ß'] = "ss",
            ['æ'] = "ae",
            ['Æ'] = "AE",
            ['œ'] = "oe",
            ['Œ'] = "OE",
            ['ø'] = "o",
            ['Ø'] = "O",
            ['đ'] = "d",
            ['Đ'] = "D",
            ['ł'] = "l",
            ['Ł'] = "L",
            ['ı'] = "i",
            ['þ'] = "th",
            ['Þ'] = "Th",
            ['ð'] = "d",
            ['Ð'] = "D",
        };

        /// <summary>
        /// <paramref name="text"/>'s phonemes: each run of letters in it that the lexicon knows as a word, else each of its
        /// letters by name, accents set aside ("é" is said "E"); null when a letter has no English name, as in another
        /// script, so the text is not voiced with a word missing. Digits never arrive here, since numbers reach the front end
        /// in words.
        /// </summary>
        internal string? Spell(string text)
        {
            List<string> words = [];
            foreach (var run in LetterRuns(text))
            {
                var known = Phonemize(new MToken { Text = run, Tag = "NN", Whitespace = "" }, new TokenContext()).Ps;
                if (known is { Length: > 0 })
                {
                    words.Add(known);
                }
                else if (run.All(Names))
                {
                    words.Add(GetNNP(run).Item1);
                }
                else
                {
                    return null;
                }
            }

            return string.Join(' ', words);
        }

        private bool Names(char letter) => golds.ContainsKey(char.ToUpperInvariant(letter).ToString());

        // Maximal runs of letters, each with its accents removed and its unaccented Latin letters made plain.
        private static IEnumerable<string> LetterRuns(string text)
        {
            var run = new StringBuilder();
            foreach (var symbol in text.Normalize(NormalizationForm.FormD))
            {
                if (char.IsLetter(symbol))
                {
                    run.Append(PlainLetters.TryGetValue(symbol, out var plain) ? plain : symbol);
                }
                else if (CharUnicodeInfo.GetUnicodeCategory(symbol) != UnicodeCategory.NonSpacingMark && run.Length > 0)
                {
                    yield return run.ToString();
                    run.Clear();
                }
            }

            if (run.Length > 0)
            {
                yield return run.ToString();
            }
        }
    }
}
