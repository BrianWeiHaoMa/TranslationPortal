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
    // About -60 dBFS: below any speech a headset microphone carries. Whisper writes words such as "Thank you." over silence,
    // so sound that never rises above this is no speech without asking the model.
    private const float SilentPeak = 0.001f;

    /// <summary>Whether <paramref name="samples"/> never rise above the level of silence.</summary>
    public static bool IsSilent(ReadOnlySpan<float> samples)
    {
        foreach (var sample in samples)
        {
            if (!(Math.Abs(sample) < SilentPeak))
            {
                return false;
            }
        }

        return true;
    }

    public static string? From(IEnumerable<string> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        // A same-language profile voices these words as they stand (G17), so they hold nothing the voice reads as a control.
        var words = ReplyText.WithoutInlineForms(string.Join(" ", segments
            .Select(segment => Annotation().Replace(segment, " ").Trim())
            .Where(segment => segment.Length > 0)));
        return words.EnumerateRunes().Any(Rune.IsLetterOrDigit) ? words : null;
    }

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|（[^）]*）|【[^】]*】|\*[^*]*\*")]
    private static partial Regex Annotation();
}
