using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Numbers in English text read as words by a routine written for the app (T5), since the voice front end's own
/// number verbalization does not ship (R9, S12): "3 enemies" is "three enemies", "1.5" is "one point five", "$1.50" is
/// "one dollar and fifty cents".
/// </summary>
public static partial class SpokenNumbers
{
    private static readonly string[] Ones =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
    ];

    private static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    private static readonly (long Size, string Name)[] Scales =
        [(1_000_000_000_000, "trillion"), (1_000_000_000, "billion"), (1_000_000, "million"), (1_000, "thousand")];

    // Each currency's unit and hundredth, singular then plural; a currency whose hundredths go unnamed in speech reads its
    // decimals as a number. A bare "¥" is yen: translation from Mandarin writes yuan as "CN¥".
    private static readonly Dictionary<string, (string One, string Many, string? Hundredth, string? Hundredths)> Currencies = new()
    {
        ["$"] = ("dollar", "dollars", "cent", "cents"),
        ["£"] = ("pound", "pounds", "penny", "pence"),
        ["€"] = ("euro", "euros", "cent", "cents"),
        ["¥"] = ("yen", "yen", null, null),
        ["JP¥"] = ("yen", "yen", null, null),
        ["CN¥"] = ("yuan", "yuan", null, null),
    };

    private static readonly Dictionary<string, string> TemperatureScales = new() { ["C"] = "Celsius", ["F"] = "Fahrenheit" };

    private static readonly Dictionary<string, string> IrregularOrdinals = new()
    {
        ["one"] = "first",
        ["two"] = "second",
        ["three"] = "third",
        ["five"] = "fifth",
        ["eight"] = "eighth",
        ["nine"] = "ninth",
        ["twelve"] = "twelfth",
    };

    /// <summary>
    /// <paramref name="text"/> with every number in words: whole numbers with or without thousands separators, a sign,
    /// decimals with or without a whole part, ordinals ("3rd"), percentages (adjacent or spaced), and numeric <c>&lt;</c>/<c>&gt;</c>
    /// comparisons, in any script's decimal digits, full-width ones included; an amount with a leading or trailing currency
    /// sign, with its unit; degrees, with a temperature scale after them; a fraction ("1⁄2", as "½" normalizes, is "one half";
    /// "1 1⁄2" is "one and one half"); and the signs between or before numbers that would otherwise go unsaid ("1/2" is "one
    /// slash two", "2×" is "two times", "#1" is "number one"). A number touching letters, or a number after it, is set apart
    /// by spaces.
    /// </summary>
    public static string English(string text)
    {
        var said = ReplaceComparisons(text, "less than", "greater than");
        said = EnglishOperator().Replace(said, match =>
        {
            var words = match.Value[0] switch
            {
                '≥' => "greater than or equal to",
                '≤' => "less than or equal to",
                '≠' or '!' => "does not equal",
                '=' => "equals",
                '÷' => "divided by",
                '+' => "plus",
                _ => throw new InvalidOperationException(),
            };
            var before = match.Index > 0 && !char.IsWhiteSpace(said[match.Index - 1]) ? " " : "";
            return before + words + (match.Index + match.Length < said.Length ? " " : "");
        });
        said = Fraction().Replace(said, fraction => (fraction.Groups["units"].Success ? Spoken(Number().Match(fraction.Groups["units"].Value)) + " and " : "") +
            Fraction(fraction.Groups["over"].Value, fraction.Groups["under"].Value));
        said = Slash().Replace(said, " slash ");
        said = Times().Replace(said, " times ");
        said = NumberSign().Replace(said, "number ");
        return Number().Replace(said, number =>
        {
            var words = Words(number);
            var before = number.Index > 0 && char.IsLetter(said[number.Index - 1]) ? " " : "";
            var end = number.Index + number.Length;
            var after = end < said.Length && char.IsLetterOrDigit(said[end]) ? " " : "";
            return before + words + after;
        });
    }

    /// <summary>
    /// Replaces unambiguous numeric <c>&lt;</c> and <c>&gt;</c> comparisons with <paramref name="lessThan"/> and
    /// <paramref name="greaterThan"/>, leaving non-numeric markup and bare signs untouched so callers can refuse them.
    /// </summary>
    internal static string ReplaceComparisons(string text, string lessThan, string greaterThan) =>
        Comparison().Replace(text, match =>
        {
            var before = match.Index > 0 && !char.IsWhiteSpace(text[match.Index - 1]) && !"([\"“«".Contains(text[match.Index - 1]) ? " " : "";
            var word = match.Groups["op"].Value == "<" ? lessThan : greaterThan;
            return before + word + " ";
        });

    /// <summary>Whether <paramref name="text"/> starts with an amount after a bare yen sign, which this routine reads as yen.</summary>
    internal static bool StartsWithYenAmount(string text) =>
        Number().Match(text) is { Success: true, Index: 0 } number && number.Groups["currency"].Value == "¥";

    /// <summary>Whether <paramref name="text"/> ends with an amount before a bare trailing yen sign.</summary>
    internal static bool EndsWithYenAmount(string text)
    {
        Match? last = null;
        foreach (Match match in Number().Matches(text))
        {
            last = match;
        }

        return last is { Success: true } && last.Index + last.Length == text.Length && last.Groups["trailCurrency"].Value == "¥";
    }

    private static string Words(Match number)
    {
        var currency = number.Groups["currency"].Success ? number.Groups["currency"].Value : number.Groups["trailCurrency"].Value;
        return currency.Length > 0 ? Amount(number, currency, Spoken(number)) : Spoken(number);
    }

    private static string Spoken(Match number)
    {
        var whole = Ascii(number.Groups["whole"].Value.Replace(",", "", StringComparison.Ordinal));
        List<string> words = [];
        if (number.Groups["sign"].Success)
        {
            words.Add("minus");
        }

        // A leading zero, as in a code, and digits beyond the scales named here are read one by one.
        if (whole.Length > 0)
        {
            words.Add((whole.Length == 1 || whole[0] != '0') &&
                long.TryParse(whole, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value < 1_000_000_000_000_000
                ? Cardinal(value)
                : Digits(whole));
        }

        if (number.Groups["fraction"].Success)
        {
            words.Add("point");
            words.Add(Digits(Ascii(number.Groups["fraction"].Value)));
        }

        var spoken = string.Join(' ', words);
        if (number.Groups["ordinal"].Success && !number.Groups["fraction"].Success)
        {
            spoken = Ordinal(spoken);
        }

        if (number.Groups["degrees"].Success)
        {
            spoken += spoken == "one" ? " degree" : " degrees";
            return number.Groups["scale"].Success ? spoken + " " + TemperatureScales[number.Groups["scale"].Value.ToUpperInvariant()] : spoken;
        }

        return number.Groups["percent"].Success ? spoken + " percent" : spoken;
    }

    // An amount in a currency: whole units, and hundredths when there are exactly two decimals; otherwise the number as
    // it is read, then the unit.
    private static string Amount(Match number, string currency, string spoken)
    {
        var (one, many, hundredth, hundredths) = Currencies[currency.ToUpperInvariant()];
        var sign = number.Groups["sign"].Success ? "minus " : "";
        var whole = Ascii(number.Groups["whole"].Value.Replace(",", "", StringComparison.Ordinal));
        var fraction = Ascii(number.Groups["fraction"].Value);
        if (hundredth is null || hundredths is null || fraction.Length != 2 || whole.Length == 0 ||
            !long.TryParse(whole, NumberStyles.None, CultureInfo.InvariantCulture, out var units))
        {
            return spoken + " " + (spoken == "one" ? one : many);
        }

        var cents = int.Parse(fraction, CultureInfo.InvariantCulture);
        List<string> parts = [];
        if (units != 0 || cents == 0)
        {
            parts.Add(Cardinal(units) + " " + (units == 1 ? one : many));
        }

        if (cents != 0)
        {
            parts.Add(Cardinal(cents) + " " + (cents == 1 ? hundredth : hundredths));
        }

        return sign + string.Join(" and ", parts);
    }

    // "one half", "three quarters", "five eighths".
    private static string Fraction(string over, string under)
    {
        var numerator = Ascii(over);
        var denominator = Ascii(under);
        if (!long.TryParse(numerator, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count >= 1_000_000_000_000_000 ||
            !long.TryParse(denominator, NumberStyles.None, CultureInfo.InvariantCulture, out var parts) || parts is < 2 or >= 1_000_000_000_000_000)
        {
            return $"{over} slash {under}";
        }

        var part = parts switch
        {
            2 => count == 1 ? "half" : "halves",
            4 => count == 1 ? "quarter" : "quarters",
            _ => Ordinal(Cardinal(parts)) + (count == 1 ? "" : "s"),
        };
        return Cardinal(count) + " " + part;
    }

    private static string Cardinal(long value)
    {
        if (value < 20)
        {
            return Ones[value];
        }

        if (value < 100)
        {
            return Tens[value / 10] + (value % 10 == 0 ? "" : "-" + Ones[value % 10]);
        }

        if (value < 1_000)
        {
            return Ones[value / 100] + " hundred" + (value % 100 == 0 ? "" : " " + Cardinal(value % 100));
        }

        var (size, name) = Scales.First(scale => value >= scale.Size);
        return Cardinal(value / size) + " " + name + (value % size == 0 ? "" : " " + Cardinal(value % size));
    }

    private static string Digits(string digits) => string.Join(' ', digits.Select(digit => Ones[digit - '0']));

    // Every decimal digit the pattern admits, of any script, as its ASCII digit.
    private static string Ascii(string digits) =>
        string.Concat(digits.Select(digit => char.IsDigit(digit) ? (char)('0' + (int)char.GetNumericValue(digit)) : digit));

    // The last word takes the ordinal ending: "twenty-one" is "twenty-first", "forty" is "fortieth".
    private static string Ordinal(string cardinal)
    {
        var start = cardinal.LastIndexOfAny([' ', '-']) + 1;
        var last = cardinal[start..];
        var ordinal = IrregularOrdinals.TryGetValue(last, out var irregular) ? irregular
            : last.EndsWith('y') ? last[..^1] + "ieth"
            : last + "th";
        return cardinal[..start] + ordinal;
    }

    // A sign, hyphen-minus or minus, only where it cannot be a hyphen or a range: at the start or after a space or an
    // opening bracket. A decimal without a whole part only where a word cannot end before its point.
    [GeneratedRegex(
        @"(?<sign>(?<=^|[\s(\[])[-−])?(?:(?<currency>(?:CN|JP)?¥|[$£€])[ \t]?)?(?:(?<whole>\d{1,3}(?:,\d{3})+(?!\d)|\d+)(?:\.(?<fraction>\d+))?|(?<=^|[\s(\[\-−$£€¥])\.(?<fraction>\d+))" +
        @"(?:(?<ordinal>st|nd|rd|th)(?!\p{L}))?(?:[ \t]*(?<percent>%)|\s?(?<degrees>°)(?:(?<scale>[CF])(?!\p{L}))?|(?(currency)|(?(ordinal)|(?:(?<trailCurrency>(?:CN|JP)?¥|[$£€])|[ \t](?<trailCurrency>(?:CN|JP)?¥|[$£€])(?![ \t]?(?:\d|\.\d))))))?",
        RegexOptions.IgnoreCase)]
    private static partial Regex Number();

    // Unambiguous numeric < or > comparison, excluding <<, >>, <>, ><, <=, >=, ->, and =>.
    [GeneratedRegex(@"(?<![<>=-])(?<op>[<>])[ \t]*(?=[-−]?(?:(?:CN|JP)?¥|[$£€])?[ \t]?(?:\d|\.\d))", RegexOptions.IgnoreCase)]
    private static partial Regex Comparison();

    // Plus can also follow a word or number ("C++", "5+"). Leave other incomplete signs for the front end to reject.
    [GeneratedRegex(@"(?:!=|[≥≤≠=÷])[ \t]*(?=[-−]?(?:[\p{L}\d(]|\.\d|[$£€¥]))|\+[ \t]*")]
    private static partial Regex EnglishOperator();

    // A fraction written with the fraction slash, as Unicode's fraction characters normalize, after any whole units.
    [GeneratedRegex(@"(?:(?<units>\d+) )?(?<over>\d+)⁄(?<under>\d+)")]
    private static partial Regex Fraction();

    [GeneratedRegex(@"(?<=\d)\s?/\s?(?=\d)")]
    private static partial Regex Slash();

    [GeneratedRegex(@"(?<=\d)\s?×\s?|\s?×\s?(?=\d)")]
    private static partial Regex Times();

    [GeneratedRegex(@"#(?=\d)")]
    private static partial Regex NumberSign();
}
