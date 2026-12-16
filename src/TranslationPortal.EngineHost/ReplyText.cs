using System.Text.RegularExpressions;

namespace TranslationPortal.EngineHost;

/// <summary>
/// What local <c>translate</c> returns: only plain words, with nothing the voice front end reads as a control
/// (Composition Engines, S11). The rule sits here, inside translation, because the transcript shows the very string
/// given to <c>synthesize</c> (G18); recognition takes the same forms out (<see cref="RecognizedText"/>).
/// </summary>
public static partial class ReplyText
{
    /// <summary>
    /// <paramref name="reply"/> as <see cref="WithoutInlineForms"/> gives it. A yen sign translated from Mandarin is
    /// written <c>CN¥</c>, since the voice reads a bare one as yen and is not told the source language.
    /// </summary>
    public static string Plain(string reply, string? from)
    {
        var written = from != "zh" ? reply : YenSign().Replace(reply, sign =>
        {
            var prefix = EnglishFrontEnd.Normalized(reply[..(sign.Index + sign.Length)]);
            if (prefix.EndsWith("JP¥", StringComparison.OrdinalIgnoreCase)
                || prefix.EndsWith("CN¥", StringComparison.OrdinalIgnoreCase))
            {
                return sign.Value;
            }

            return SpokenNumbers.StartsWithYenAmount(EnglishFrontEnd.Normalized(reply[sign.Index..]))
                || SpokenNumbers.EndsWithYenAmount(prefix)
                    ? "CN¥"
                    : sign.Value;
        });
        return WithoutInlineForms(written);
    }

    /// <summary>
    /// <paramref name="text"/> with each of misaki's inline forms, <c>[words](feature)</c>, replaced by its words: the
    /// feature too, in brackets, unless it is one misaki reads (a stress number, <c>/phonemes/</c> or <c>#flags#</c>, or
    /// nothing), so no word of the text is lost. A form counts as the voice front end sees it, after its normalization,
    /// so "［words］（feature）" is one; brackets that make no form stay as written. Repeated until none is left, since
    /// removing one can join brackets around it into another.
    /// </summary>
    public static string WithoutInlineForms(string text)
    {
        var units = Units(text);
        for (Match form; (form = InlineForm().Match(Seen(units))).Success;)
        {
            var words = Slice(units, form.Groups["words"].Index, form.Groups["words"].Length);
            var feature = Slice(units, form.Groups["feature"].Index, form.Groups["feature"].Length);
            List<(string Shown, string Seen)> plain = [.. words];
            if (!IsControlFeature(feature))
            {
                plain = [.. words, (" (", " ("), .. feature, (")", ")")];
            }

            units = [.. Slice(units, 0, form.Index), .. plain, .. Slice(units, form.Index + form.Length, Seen(units).Length - form.Index - form.Length)];
        }

        return string.Concat(units.Select(unit => unit.Shown)).Trim();
    }

    /// <summary>
    /// Whether <paramref name="read"/> holds one of misaki's inline forms, either as written or after collapsing silent
    /// emoji and compatibility brackets as <see cref="WithoutInlineForms"/> does.
    /// </summary>
    public static bool HoldsInlineForm(string read)
    {
        if (InlineForm().IsMatch(read))
        {
            return true;
        }

        var units = Units(read);
        foreach (Match form in InlineForm().Matches(Seen(units)))
        {
            var feature = Slice(units, form.Groups["feature"].Index, form.Groups["feature"].Length);
            if (IsControlFeature(feature))
            {
                return true;
            }
        }

        return false;
    }

    // Each character of the text as shown and as the front end sees it where that matters to a form: as its
    // normalization when that holds a bracket or nothing, as an emoji the front end sets aside. Any other character is
    // seen as shown, so the brackets stay as written wherever they make no form.
    private static List<(string Shown, string Seen)> Units(string text)
    {
        List<(string Shown, string Seen)> units = [];
        for (var at = 0; at < text.Length; at += units[^1].Shown.Length)
        {
            var shown = char.IsSurrogatePair(text, at) ? text.Substring(at, 2) : text[at].ToString();
            var seen = char.IsSurrogate(shown[0]) && shown.Length == 1 ? shown : EnglishFrontEnd.Normalized(shown);
            units.Add((shown, seen.Length == 0 || seen.AsSpan().IndexOfAny("[]()") >= 0 ? seen : shown));
        }

        return units;
    }

    // Keep emoji boundaries next to the opening and closing parentheses so "（🔥42）" stays a spaced aside, not "42".
    private static bool IsControlFeature(List<(string Shown, string Seen)> feature)
    {
        var shown = string.Concat(feature.Select(unit => unit.Shown));
        return Feature().IsMatch(EnglishFrontEnd.Normalized($"({shown})")[1..^1]);
    }

    private static string Seen(List<(string Shown, string Seen)> units) => string.Concat(units.Select(unit => unit.Seen));

    // The units covering seen characters [start, start + length): a unit only partly covered is cut to its seen part, and
    // one seen as nothing is kept at either end, so only one between a form's halves goes with the form.
    private static List<(string Shown, string Seen)> Slice(List<(string Shown, string Seen)> units, int start, int length)
    {
        List<(string Shown, string Seen)> slice = [];
        var end = start + length;
        var at = 0;
        foreach (var (shown, seen) in units)
        {
            var first = Math.Max(start, at);
            var last = Math.Min(end, at + seen.Length);
            if (seen.Length == 0 ? at >= start && at <= end : first == at && last == at + seen.Length)
            {
                slice.Add((shown, seen));
            }
            else if (last > first)
            {
                var part = seen[(first - at)..(last - at)];
                slice.Add((part, part));
            }

            at += seen.Length;
        }

        return slice;
    }

    // misaki's link pattern, as MisakiSharp's English front end matches it.
    [GeneratedRegex(@"\[(?<words>[^\]]+)\]\((?<feature>[^\)]*)\)")]
    private static partial Regex InlineForm();

    // The features MisakiSharp's English front end reads (EnglishG2P.ParseFeature): a whole stress number or a half,
    // phonemes, number flags; it drops any other feature silently.
    [GeneratedRegex(@"^(?:[+-]?\d+|[+-]?0\.5|/.*/|#.*#|\s*)$")]
    private static partial Regex Feature();

    // A yen sign, or its full-width form, not already written as yen or yuan.
    [GeneratedRegex(@"(?<!CN|JP)[¥￥]", RegexOptions.IgnoreCase)]
    private static partial Regex YenSign();
}
