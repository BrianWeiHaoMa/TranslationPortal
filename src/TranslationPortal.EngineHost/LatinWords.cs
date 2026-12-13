using System.Text;
using System.Text.RegularExpressions;

namespace TranslationPortal.EngineHost;

/// <summary>
/// The Latin-script words inside Japanese or Mandarin text, as a name like "Apex", which those front ends pass on as raw
/// letters Kokoro's alphabet partly lacks; they are said by the English front end instead, so the name shown is voiced
/// (G18). Also the one preparation the Japanese, Mandarin and Spanish front ends share.
/// </summary>
public static partial class LatinWords
{
    /// <summary>
    /// <paramref name="text"/> prepared for a Japanese, Mandarin or Spanish front end: compatibility forms as the characters they
    /// stand for, by the English front end's normalization, but the full-width comma, which would otherwise join the numbers
    /// on either side ("500，1000"); emoji and other symbols outside the Basic Multilingual Plane set aside; null when such a
    /// character is a letter or digit, which the front ends cannot read and would leave unsaid.
    /// </summary>
    public static string? Prepared(string text)
    {
        var composed = text.Normalize(NormalizationForm.FormKC);
        for (var at = 0; at < composed.Length; at++)
        {
            if (char.IsSurrogatePair(composed, at) && char.IsLetterOrDigit(composed, at))
            {
                return null;
            }
        }

        return string.Join('，', text.Split('，').Select(EnglishFrontEnd.Normalized));
    }

    /// <summary>
    /// <paramref name="text"/> as its phonemes: each run of Latin words through <paramref name="english"/> in American
    /// English, every other run through <paramref name="other"/>; null when either cannot say a run.
    /// </summary>
    public static string? Phonemes(string text, EnglishFrontEnd english, Func<string, string?> other)
    {
        List<string> parts = [];
        var at = 0;
        foreach (Match run in Run().Matches(text))
        {
            if (!Said(text[at..run.Index], other, parts) || english.Phonemes(run.Value, "a") is not { } latin)
            {
                return null;
            }

            parts.Add(latin);
            at = run.Index + run.Length;
        }

        return Said(text[at..], other, parts) ? Spaces().Replace(string.Join(' ', parts), " ").Trim() : null;
    }

    private static bool Said(string run, Func<string, string?> other, List<string> parts)
    {
        if (run.Length == 0)
        {
            return true;
        }

        var said = other(run);
        if (said is not null)
        {
            parts.Add(said);
        }

        return said is not null;
    }

    // Latin words, with what joins them inside a name or phrase ("Apex Legends", "Wi-Fi", "don't").
    [GeneratedRegex(@"[A-Za-z\u00C0-\u00D6\u00D8-\u00F6\u00F8-\u024F\u1E00-\u1EFF]+(?:['’.\- ]+[A-Za-z\u00C0-\u00D6\u00D8-\u00F6\u00F8-\u024F\u1E00-\u1EFF]+)*")]
    private static partial Regex Run();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
