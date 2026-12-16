using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DotNetG2P.Spanish;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Kokoro's Spanish front end (S11, Foundations Local inference): DotNetG2P.Spanish's rules, with its own reading of
/// numbers, dates, times and abbreviations, in Latin American Spanish with the softened b, d and g Kokoro's Spanish voices
/// were trained on. What the library would leave unsaid or misread is guarded here first, and anything it gives outside
/// the sounds mapped here makes the text unsayable, so what is shown is what is voiced (G18). Kokoro's Spanish voices
/// are named <c>e…</c>.
/// </summary>
public sealed partial class SpanishFrontEnd
{
    // Shared: the library says its engine is stateless after construction and safe across threads.
    private static readonly SpanishG2PEngine Rules = new(new SpanishG2POptions(
        SpanishDialect.LatinAmerican, includeStress: true, enableAllophones: true, enableTextNormalization: true,
        enableExceptionDictionary: true, separator: " ", allophoneFeatures: SpanishAllophoneFeatures.Lenition));

    // The library's sounds, as Kokoro's alphabet writes them; any other symbol it gives is not said.
    private static readonly Dictionary<string, string> Sounds = new()
    {
        ["tʃ"] = "ʧ",
    };

    private const string KokoroSounds = "aeioujwpbtdkɡfsxʝmnɲlrɾθʎβðɣʃʧzŋ";
    private const string Vowels = "aeiou";

    // Currencies the library does not say, by sign, singular then plural; "CN¥" is how a reply from Mandarin writes yuan.
    private static readonly Dictionary<string, (string One, string Many)> Currencies = new()
    {
        ["£"] = ("libra", "libras"),
        ["¥"] = ("yen", "yenes"),
        ["JP¥"] = ("yen", "yenes"),
        ["CN¥"] = ("yuan", "yuanes"),
        ["₩"] = ("won", "wones"),
    };

    private static readonly string[] Ordinals = ["primer", "segund", "tercer", "cuart", "quint", "sext", "séptim", "octav", "noven", "décim"];

    private SpanishFrontEnd()
    {
    }

    /// <summary>Loads the library's rules and exception table, so no step waits on them.</summary>
    public static SpanishFrontEnd Load()
    {
        var front = new SpanishFrontEnd();
        _ = front.Phonemes("Listo.", "ef_dora");
        return front;
    }

    /// <summary>
    /// <paramref name="text"/> as the phonemes <paramref name="voice"/> speaks, numbers, dates and times in words; null when
    /// the voice is not a Spanish one, or a word cannot be said: a letter of another script, a number too long to read, or
    /// anything the library would drop or answer with a sound outside Kokoro's alphabet.
    /// </summary>
    public string? Phonemes(string text, string voice)
    {
        if (!voice.StartsWith('e') || Ordinal(text) is not { } ordinals || LatinWords.Prepared(ordinals) is not { } prepared)
        {
            return null;
        }

        var spoken = new StringBuilder();
        var chunk = new StringBuilder();
        for (var at = 0; at < prepared.Length; at++)
        {
            var symbol = prepared[at];
            if (Mark(prepared, at) is not { } mark || (mark == "." && Abbreviation(chunk.ToString(), prepared[(at + 1)..])))
            {
                chunk.Append(symbol);
                continue;
            }

            if (Said(chunk.ToString()) is not { } words)
            {
                return null;
            }

            spoken.Append(words).Append(' ').Append(mark).Append(' ');
            chunk.Clear();
        }

        // Marks sit against the words they follow or open, as Kokoro's other front ends write them.
        return Said(chunk.ToString()) is { } last
            ? Opened().Replace(Closed().Replace(Spaces().Replace(spoken.Append(last).ToString(), " "), "$1"), "$1").Trim()
            : null;
    }

    // The mark Kokoro reads for the punctuation at, an empty one for marks it has none for; null when the character stays
    // in its words, as the comma of "3,5", the colon of "3:15", or the periods of "a. m.".
    private static string? Mark(string text, int at)
    {
        var symbol = text[at];
        var betweenDigits = at > 0 && at + 1 < text.Length && char.IsAsciiDigit(text[at - 1]) && char.IsAsciiDigit(text[at + 1]);
        return symbol switch
        {
            ',' or ';' or ':' when !betweenDigits => symbol.ToString(),
            '.' when EndsSentence(text, at) => ".",
            '!' or '?' or '…' or '—' or '(' or ')' or '"' or '“' or '”' => symbol.ToString(),
            '–' => "—",
            '«' => "“",
            '»' => "”",
            '¿' or '¡' => "",
            _ => null,
        };
    }

    // A period ends a sentence at the end, or where a space and then a capital or an opening mark follow it; one inside a
    // sentence ("p. ej. un libro", "a. m. mañana", "pág. 5", "EE.UU.") is the library's to read.
    private static bool EndsSentence(string text, int at)
    {
        var next = text[(at + 1)..].TrimStart();
        return next.Length == 0
            || (next.Length < text.Length - at - 1 && (char.IsUpper(next[0]) || "¿¡\"“«(".Contains(next[0])));
    }

    // A period the library reads as part of an abbreviation, alone ("Sr. López") or with the word after it ("EE. UU."),
    // stays in its words and ends no sentence: the library reads the two apart otherwise than together.
    private static bool Abbreviation(string words, string rest)
    {
        var next = rest.TrimStart().Split(' ', 2)[0];
        return Spaces().Replace(Rules.ToIPA($"{words}. {next}"), " ").Trim()
            != Spaces().Replace($"{Rules.ToIPA(words)} {Rules.ToIPA(next)}", " ").Trim();
    }

    // One stretch between marks as its phonemes; null when a word of it cannot be said.
    private static string? Said(string chunk)
    {
        if (Guarded(chunk) is not { } guarded)
        {
            return null;
        }

        if (!guarded.Any(char.IsLetterOrDigit))
        {
            return "";
        }

        var ipa = Rules.ToIPA(Apart(guarded));
        return string.IsNullOrWhiteSpace(ipa) ? null : Kokoro(ipa);
    }

    // A number written against letters that the library would leave unsaid ("MP3", "3D", "5G") set apart by a hyphen,
    // which its readings of units ignore; one it reads with them ("5km", "10h30", "25 m2") stays. The library's own reading
    // decides: the number is unsaid when the text reads the same without its digits.
    private static string Apart(string text)
    {
        foreach (var token in NumberAgainstLetters().Matches(text).Reverse())
        {
            var without = text.Remove(token.Index, token.Length).Insert(token.Index, new string([.. token.Value.Where(symbol => !char.IsAsciiDigit(symbol))]));
            if (Rules.ToIPA(without) == Rules.ToIPA(text))
            {
                text = text.Remove(token.Index, token.Length).Insert(token.Index, DigitBesideLetter().Replace(token.Value, "-"));
            }
        }

        return text;
    }

    // The chunk as the library reads it faithfully: a price in a currency it does not say, numeric < and > comparisons, a
    // minus, microseconds, other Latin letters without their accents, a number with leading zeros digit by digit, "0.5" as
    // a decimal, a fraction's slash, a degree, the letter h, and "no" kept from the library's reading of it as "número";
    // null for another script's letter, a digit other than 0 to 9, a number of more than 15 digits, a dollar or euro sign
    // with no amount, or a mathematical or currency sign the library leaves unsaid.
    private static string? Guarded(string chunk)
    {
        chunk = Priced().Replace(chunk, price =>
        {
            var amount = price.Groups["amount"].Value;
            var (one, many) = Currencies[price.Groups["sign"].Value.ToUpperInvariant()];
            return $"{amount} {(amount == "1" ? one : many)}";
        });
        chunk = SpokenNumbers.ReplaceComparisons(chunk, "menor que", "mayor que");
        chunk = CompatibilityFraction().Replace(chunk, fraction =>
            (fraction.Groups[1].Success ? fraction.Groups[1].Value + "y " : "") +
            $"{fraction.Groups[2].Value} barra {fraction.Groups[3].Value}");
        chunk = Minus().Replace(chunk, "menos ");
        chunk = Microseconds().Replace(chunk, "us");
        if (SignWithoutAmount().IsMatch(chunk))
        {
            return null;
        }

        var letters = new StringBuilder(chunk.Length);
        foreach (var symbol in chunk)
        {
            if (char.IsLetter(symbol))
            {
                if (Letter(symbol) is not { } letter)
                {
                    return null;
                }

                letters.Append(letter);
            }
            else if ((char.IsDigit(symbol) && !char.IsAsciiDigit(symbol)) || UnsaidSign(symbol))
            {
                return null;
            }
            else
            {
                letters.Append(symbol);
            }
        }

        var text = letters.ToString();
        if (LongNumber().IsMatch(text))
        {
            return null;
        }

        text = LeadingZeros().Replace(text, number => string.Join(' ', number.Value.ToCharArray()));
        // The library takes a period before three digits as grouping thousands, even after a lone zero, and drops a
        // leading decimal point with no whole part (".5").
        text = ZeroPoint().Replace(text, "0,");
        text = LeadingDot().Replace(text, "0,$1");
        text = Fraction().Replace(text, "$1 barra $2");
        text = Degrees().Replace(text, " grados");
        text = LetterH().Replace(text, "hache");
        // The library's abbreviation for "número" also matches the word "no" itself, even as "No." before a number; written
        // with its accent the word reads the same and escapes it. "n.º" and "núm." stay the abbreviation.
        return No().Replace(text, match => match.Value[0] + (match.Value[1] == 'O' ? "Ó" : "ó"));
    }

    // A Spanish letter as itself; another Latin letter without its accents ("ç" as "c", "à" as "a"); null for a letter
    // with no Latin letter under it.
    private static char? Letter(char symbol)
    {
        if ("ñÑáéíóúüÁÉÍÓÚÜ".Contains(symbol) || char.IsAsciiLetter(symbol))
        {
            return symbol;
        }

        var bare = symbol.ToString().Normalize(NormalizationForm.FormD)
            .Where(part => CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark).ToArray();
        return bare.Length == 1 && char.IsAsciiLetter(bare[0]) ? bare[0] : null;
    }

    // A sign that stands for a word the library does not say; "+", "=", "×", "$" and "€" it says ("más", "dólares").
    private static bool UnsaidSign(char symbol) =>
        CharUnicodeInfo.GetUnicodeCategory(symbol) is UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol
        && !"+=×$€".Contains(symbol);

    // An ordinal written with its indicator, "1.º" or "3ª", as the word, up to the tenth; null for a larger one.
    private static string? Ordinal(string text)
    {
        var unread = false;
        var read = WrittenOrdinal().Replace(text, match =>
        {
            var number = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            unread |= number < 1 || number > Ordinals.Length;
            return unread ? "" : Ordinals[number - 1] + (match.Groups[2].Value == "ª" ? "a" : "o");
        });
        return unread ? null : read;
    }

    // The library's IPA as Kokoro's: its sounds mapped, the stress mark moved before its syllable's vowel as Kokoro's
    // Spanish voices heard it; null for a symbol not mapped here.
    private static string? Kokoro(string ipa)
    {
        foreach (var (sound, kokoro) in Sounds)
        {
            ipa = ipa.Replace(sound, kokoro, StringComparison.Ordinal);
        }

        var phonemes = new StringBuilder(ipa.Length);
        var stressed = false;
        foreach (var symbol in ipa)
        {
            if (symbol == 'ˈ')
            {
                stressed = true;
                continue;
            }

            if (symbol == ' ')
            {
                stressed = false;
            }
            else if (!KokoroSounds.Contains(symbol))
            {
                return null;
            }
            else if (stressed && Vowels.Contains(symbol))
            {
                phonemes.Append('ˈ');
                stressed = false;
            }

            phonemes.Append(symbol);
        }

        return phonemes.ToString();
    }

    private const string PriceSign = @"(?<sign>(?i:CN|JP)?¥|[£₩])";
    private const string PriceAmount = @"(?<amount>\d(?:[\d.,]*\d)?|\.\d+)";

    [GeneratedRegex(PriceSign + @"[ \t]?" + PriceAmount + "|" + PriceAmount +
        "(?:" + PriceSign + @"|[ \t]" + PriceSign + @"(?![ \t]?(?:\d|\.\d)))")]
    private static partial Regex Priced();

    [GeneratedRegex(@"\d{16,}|\d{1,3}(?:[.,]\d{3}){5,}")]
    private static partial Regex LongNumber();

    // A minus sign or hyphen before a number (or currency + optional space + number, e.g. "-€5", "-€ 5") that follows
    // no letter or digit: "-5", "−5", not "5-10" or "COVID-19".
    [GeneratedRegex(@"(?<![\p{L}\d])[-−](?=(?:[$€][ \t]?)?(?:\d|\.\d))")]
    private static partial Regex Minus();

    // The micro sign, as compatibility forms write it, of microseconds after a number, which the library reads as "us".
    [GeneratedRegex(@"(?<=\d\s?)[µμ]s\b")]
    private static partial Regex Microseconds();

    [GeneratedRegex(@"(?<!\d\s?)[$€](?!\s?\d)")]
    private static partial Regex SignWithoutAmount();

    // A number written with leading zeros, as a code, not inside a date, a time or a decimal: "0042", not "01/02" or "3:05".
    [GeneratedRegex(@"(?<![\d/:.,-])\b0\d+\b(?![/:.,]\d|-\d)")]
    private static partial Regex LeadingZeros();

    [GeneratedRegex(@"\b0\.(?=\d)")]
    private static partial Regex ZeroPoint();

    // A leading decimal point with no whole part (".5", "<.5") written as "0,5" so the library voices zero point five.
    [GeneratedRegex(@"(?<=^|[\s(\[\-−$€])\.(\d+)")]
    private static partial Regex LeadingDot();

    // A slash between two numbers that are not a date's three: "1/2", "24/7".
    [GeneratedRegex(@"(?<![\d/])(\d+)/(\d+)(?![\d/])")]
    private static partial Regex Fraction();

    // A fraction normalized from Unicode's fraction characters ("½" -> "1⁄2", "1½" -> "1 1⁄2").
    [GeneratedRegex(@"(\d+ )?(\d+)⁄(\d+)")]
    private static partial Regex CompatibilityFraction();

    // A degree sign the library reads only before a scale: "20°" alone, not "20 °C".
    [GeneratedRegex(@"°(?!\s*[CcFf]\b)")]
    private static partial Regex Degrees();

    // The letter h alone, which the library leaves silent, but not the hour after a number ("10 h") or in "km/h".
    [GeneratedRegex(@"(?<![\d/]\s*)\b[Hh]\b(?!/)")]
    private static partial Regex LetterH();

    [GeneratedRegex(@"[\p{L}\d]*(?:\p{L}\d|\d\p{L})[\p{L}\d]*")]
    private static partial Regex NumberAgainstLetters();

    [GeneratedRegex(@"(?<=\d)(?=\p{L})|(?<=\p{L})(?=\d)")]
    private static partial Regex DigitBesideLetter();

    [GeneratedRegex(@"\b[Nn][Oo]\b")]
    private static partial Regex No();

    // The number, then "º" or "ª", with or without a period between.
    [GeneratedRegex(@"\b(\d+)\.?([ºª])")]
    private static partial Regex WrittenOrdinal();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@" ([,;:.!?…—)”])")]
    private static partial Regex Closed();

    [GeneratedRegex(@"([(“]) ")]
    private static partial Regex Opened();
}
