using System.Text;
using System.Text.RegularExpressions;

namespace TranslationPortal.EngineHost;

/// <summary>
/// What recognition found, from Whisper's segments: their words, or null when there are none, which is
/// <c>no speech</c> (Composition Engines). Whisper writes sound without words as a bracketed annotation, such as
/// <c>[BLANK_AUDIO]</c>, <c>(silence)</c>, <c>（咳嗽）</c> or <c>[Music]</c>; such a segment holds no words.
/// </summary>
public static partial class RecognizedText
{
    public static string? From(IEnumerable<string> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        var words = string.Join(" ", segments
            .Select(segment => Annotation().Replace(segment, " ").Trim())
            .Where(segment => segment.Length > 0));
        return words.EnumerateRunes().Any(Rune.IsLetterOrDigit) ? words : null;
    }

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|（[^）]*）|【[^】]*】|\*[^*]*\*")]
    private static partial Regex Annotation();
}
