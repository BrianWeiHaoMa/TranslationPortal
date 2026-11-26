using System.Text.RegularExpressions;

namespace TranslationPortal.EngineHost;

/// <summary>
/// What local <c>translate</c> returns: only plain words, with nothing the voice front end reads as a control
/// (Composition Engines, S11). The rule sits here, inside translation, because the transcript shows the very string
/// given to <c>synthesize</c> (G18).
/// </summary>
public static partial class ReplyText
{
    /// <summary>
    /// <paramref name="reply"/> with each of misaki's inline forms, <c>[words](feature)</c>, replaced by its words: the
    /// feature too, in brackets, unless it is one misaki reads (a stress number, <c>/phonemes/</c> or <c>#flags#</c>, or
    /// nothing), so no word of the reply is lost. Repeated until none is left, since removing one can join brackets
    /// around it into another.
    /// </summary>
    public static string Plain(string reply)
    {
        var plain = reply;
        for (var previous = ""; previous != plain;)
        {
            previous = plain;
            plain = InlineForm().Replace(plain, form => Feature().IsMatch(form.Groups["feature"].Value)
                ? form.Groups["words"].Value
                : $"{form.Groups["words"].Value} ({form.Groups["feature"].Value})");
        }

        return plain.Trim();
    }

    // misaki's link pattern, as MisakiSharp's English front end matches it.
    [GeneratedRegex(@"\[(?<words>[^\]]+)\]\((?<feature>[^\)]*)\)")]
    private static partial Regex InlineForm();

    // The features MisakiSharp's English front end reads (EnglishG2P.ParseFeature): a whole stress number or a half,
    // phonemes, number flags; it drops any other feature silently.
    [GeneratedRegex(@"^(?:[+-]?\d+|[+-]?0\.5|/.*/|#.*#|\s*)$")]
    private static partial Regex Feature();
}
