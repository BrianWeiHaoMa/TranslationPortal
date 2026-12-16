using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MisakiSharp;

namespace TranslationPortal.EngineHost;

/// <summary>
/// Numbers in Japanese and Mandarin text read as the language's words before its front end sees them, so that every digit
/// shown is voiced (G18): whole numbers with or without thousands separators, decimals, a sign, numeric <c>&lt;</c>/<c>&gt;</c>
/// comparisons, a percentage (adjacent or spaced), and an amount with a leading or trailing currency sign, in any script's
/// decimal digits; a fraction, and the range sign and slash between two numbers. A number past the copied routines' bounds,
/// or one written with leading zeros, is read digit by digit.
/// </summary>
public static partial class SpokenNumbers
{
    private static readonly Dictionary<string, string> JapaneseCurrencies = new()
    {
        ["$"] = "ドル",
        ["£"] = "ポンド",
        ["€"] = "ユーロ",
        ["¥"] = "円",
        ["JP¥"] = "円",
        ["CN¥"] = "元",
    };

    private static readonly Dictionary<string, string> MandarinCurrencies = new()
    {
        ["$"] = "美元",
        ["£"] = "英镑",
        ["€"] = "欧元",
        ["¥"] = "元",
        ["JP¥"] = "日元",
        ["CN¥"] = "元",
    };

    /// <summary>
    /// <paramref name="text"/> with every number in Japanese: whole numbers in kanji numerals, joined to the counter after
    /// them, which the dictionary then reads as one (三人 is さんにん, 二人 ふたり, 三つ みっつ), as kana do not; decimals and
    /// digits read one by one in kana.
    /// </summary>
    public static string Japanese(string text)
    {
        // Katakana head + 成り keeps UniDic's reading (しょうなり / だいなり) and keeps a following 十分 read as minutes rather than じゅうぶん (G18).
        var said = Between(ReplaceComparisons(text, "ショー成り", "ダイ成り"), "{0}と{2}分の{1}", "から", "スラッシュ");
        return AsianNumber().Replace(said, number =>
        {
            var spoken = new StringBuilder();
            spoken.Append(number.Groups["sign"].Success ? "マイナス" : "");
            var whole = number.Groups["whole"].Success ? PlainDigits(number.Groups["whole"].Value) : "0";
            spoken.Append(whole.Length > 16 || (whole.Length > 1 && whole[0] == '0') ? KanaDigits(whole) : JapaneseNumerals(whole));
            if (number.Groups["fraction"].Success)
            {
                spoken.Append(" 点 ").Append(KanaDigits(PlainDigits(number.Groups["fraction"].Value)));
            }

            spoken.Append(number.Groups["percent"].Success ? " パーセント" : "");
            var currency = number.Groups["currency"].Success ? number.Groups["currency"].Value : number.Groups["trailCurrency"].Value;
            spoken.Append(currency.Length > 0 ? JapaneseCurrencies[currency.ToUpperInvariant()] : "");
            return spoken.ToString();
        });
    }

    /// <summary>
    /// <paramref name="text"/> with every number in hanzi: four digits with no separator before 年 are a year, read digit
    /// by digit, as the copied front end reads one.
    /// </summary>
    public static string Mandarin(string text)
    {
        // The 年 is looked for in the text the match came from: a slash or a fraction said in words moves every later number.
        var said = Between(ReplaceComparisons(text, "小于", "大于"), "{0}又{2}分之{1}", "到", "斜杠");
        return AsianNumber().Replace(said, number => MandarinNumber(number, said));
    }

    private static string MandarinNumber(Match number, string said)
    {
        var spoken = new StringBuilder();
        spoken.Append(number.Groups["percent"].Success ? "百分之" : "");
        spoken.Append(number.Groups["sign"].Success ? "负" : "");
        if (number.Groups["whole"].Success)
        {
            var whole = PlainDigits(number.Groups["whole"].Value);
            var year = number.Groups["whole"].Length == 4 && said[(number.Index + number.Length)..].StartsWith('年');
            spoken.Append(year || (whole.Length > 1 && whole[0] == '0') ? ChineseG2P.DigitsToHanzi(whole) : ChineseG2P.IntegerToHanzi(whole));
        }
        else
        {
            spoken.Append('零');
        }

        if (number.Groups["fraction"].Success)
        {
            spoken.Append('点').Append(ChineseG2P.DigitsToHanzi(PlainDigits(number.Groups["fraction"].Value)));
        }

        var currency = number.Groups["currency"].Success ? number.Groups["currency"].Value : number.Groups["trailCurrency"].Value;
        return spoken.Append(currency.Length > 0 ? MandarinCurrencies[currency.ToUpperInvariant()] : "").ToString();
    }

    // What lies between numbers in words, the numbers left in digits, by the English routine's patterns where it has one:
    // a fraction (its whole part, numerator and denominator), the range sign ("5〜10") and the slash ("24/7"), which the
    // voice would otherwise leave unsaid.
    private static string Between(string text, string fraction, string range, string slash)
    {
        var said = Fraction().Replace(text, part => string.Format(
            CultureInfo.InvariantCulture,
            part.Groups["units"].Success ? fraction : fraction[4..],
            part.Groups["units"].Value,
            part.Groups["over"].Value,
            part.Groups["under"].Value));
        return Slash().Replace(Range().Replace(said, range), slash);
    }

    // A whole number of at most sixteen digits in kanji numerals, by groups of four (万, 億, 兆), with no 一 before 十, 百 or 千.
    private static string JapaneseNumerals(string digits)
    {
        if (digits.All(digit => digit == '0'))
        {
            return "ゼロ";
        }

        var spoken = new StringBuilder();
        for (var group = (digits.Length - 1) / 4; group >= 0; group--)
        {
            var four = digits[Math.Max(0, digits.Length - (group * 4) - 4)..(digits.Length - (group * 4))];
            if (four.All(digit => digit == '0'))
            {
                continue;
            }

            for (var at = 0; at < four.Length; at++)
            {
                var unit = (four.Length - 1 - at) switch { 3 => "千", 2 => "百", 1 => "十", _ => "" };
                if (four[at] != '0')
                {
                    spoken.Append(four[at] == '1' && unit.Length > 0 ? "" : "〇一二三四五六七八九"[four[at] - '0'].ToString()).Append(unit);
                }
            }

            spoken.Append(group == 0 ? "" : "万億兆"[group - 1]);
        }

        return spoken.ToString();
    }

    // Digits one by one in kana, as a number past the numerals' range or with leading zeros is read.
    private static string KanaDigits(string digits) => string.Join(" ", digits.Select(digit => JapaneseG2P.NumberToKana(digit.ToString())));

    // Any script's decimal digits as ASCII ones, thousands separators left out.
    private static string PlainDigits(string digits) => Ascii(digits.Replace(",", "", StringComparison.Ordinal));

    [GeneratedRegex(@"(?<=\d)\s*[〜～~]\s*(?=\d)")]
    private static partial Regex Range();

    // A number, with a sign only where no Latin letter or digit comes before it, a hyphen joining it to a Latin letter
    // taken with it unsaid ("B-12" is B and twelve), a leading or trailing currency sign, and an adjacent or spaced
    // percent sign.
    [GeneratedRegex(
        @"(?:(?<=[A-Za-z])-|(?<![A-Za-z0-9])(?<sign>[-−]))?(?:(?<currency>CN¥|JP¥|[$£€¥])[ \t]?)?(?:(?<whole>\d{1,3}(?:,\d{3})+(?!\d)|\d+)(?:\.(?<fraction>\d+))?|\.(?<fraction>\d+))" +
        @"(?:[ \t]*(?<percent>%)|(?(currency)|(?:(?<trailCurrency>CN¥|JP¥|[$£€¥])|[ \t](?<trailCurrency>CN¥|JP¥|[$£€¥])(?![ \t]?(?:\d|\.\d)))))?",
        RegexOptions.IgnoreCase)]
    private static partial Regex AsianNumber();
}
