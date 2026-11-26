using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Numbers in English text read as words by a routine written for the app (T5), since the voice front end's own
/// number verbalization does not ship (R9, S12): "3 enemies" is "three enemies", "1.5" is "one point five".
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
    /// decimals with or without a whole part, ordinals ("3rd") and percentages, in any script's decimal digits, full-width
    /// ones included. A number touching letters is set apart from them by spaces.
    /// </summary>
    public static string English(string text) =>
        Number().Replace(text, number =>
        {
            var words = Words(number);
            var before = number.Index > 0 && char.IsLetter(text[number.Index - 1]) ? " " : "";
            var end = number.Index + number.Length;
            var after = end < text.Length && char.IsLetter(text[end]) ? " " : "";
            return before + words + after;
        });

    private static string Words(Match number)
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

        return number.Groups["percent"].Success ? spoken + " percent" : spoken;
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
        @"(?<sign>(?<=^|[\s(\[])[-−])?(?:(?<whole>\d{1,3}(?:,\d{3})+(?!\d)|\d+)(?:\.(?<fraction>\d+))?|(?<=^|[\s(\[\-−])\.(?<fraction>\d+))" +
        @"(?:(?<ordinal>st|nd|rd|th)(?!\p{L}))?(?<percent>%)?",
        RegexOptions.IgnoreCase)]
    private static partial Regex Number();
}
