using System.Text;
using System.Text.RegularExpressions;

namespace TranslationPortal.EngineHost;

/// <summary>A piece of a word as Whisper writes it, and how probable Whisper held it.</summary>
public readonly record struct RecognizedToken(string Text, float Probability)
{
    /// <summary>Whisper's tokens for text come before this one; from it on they mark the end, languages and times.</summary>
    internal const int EndOfText = 50_257;
}

/// <summary>A segment as Whisper gives it: its text, where it puts it in the recording, and the tokens of that text.</summary>
public sealed record RecognizedSegment(string Text, TimeSpan Start, TimeSpan End, IReadOnlyList<RecognizedToken> Tokens)
{
    /// <summary>How probable Whisper held the segment's opening: its tokens through the first with a letter or digit.</summary>
    public double Opening
    {
        get
        {
            var opening = 1.0;
            foreach (var token in Tokens)
            {
                opening *= token.Probability;
                if (token.Text.EnumerateRunes().Any(Rune.IsLetterOrDigit))
                {
                    break;
                }
            }

            return opening;
        }
    }
}

/// <summary>
/// What recognition found, from Whisper's segments: their words, or null when there are none, which is
/// <c>no speech</c> (Composition Engines). Whisper writes sound without words as a bracketed annotation, such as
/// <c>[BLANK_AUDIO]</c>, <c>(silence)</c>, <c>（咳嗽）</c> or <c>[Music]</c>, or invents a phrase for it, such as
/// 「ご視聴ありがとうございました」; neither holds words that were said.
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

    // Over noise Whisper guesses an opening and is then nearly sure of the phrase it knows from there, so only the opening
    // tells. Speech can open less surely than that, so the detector is asked too. Fitted to 250 segments large-v3-turbo made
    // of generated noise and speech in the four languages: hiss opened at up to 0.82 with no speech heard, coughs mostly
    // below 0.4 with under half a second of it, single words at 0.2 to 1 with 0.3 to 0.7 s, and sentences at any opening
    // with more. The two overlap a little: a cough told Mandarin passes as 「啊」 at 0.54 to 0.63, and a quiet "Sí." does not.
    // Whisper's own no-speech probability is no help: this model's is the same over noise and speech.
    private const double SureOpening = 0.9;
    private static readonly TimeSpan CertainSpeech = TimeSpan.FromSeconds(0.7);

    // How far Whisper's times stray from the speech they belong to.
    private static readonly TimeSpan Stray = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The words of the <paramref name="segments"/> that were said, given every run of <paramref name="speech"/> in the
    /// recording; null when none was. Each segment is judged alone, so noise in a pause costs the speech around it nothing.
    /// </summary>
    public static string? From(IReadOnlyList<RecognizedSegment> segments, IReadOnlyList<SpeechRun> speech)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(speech);
        return From(segments.Where((segment, i) =>
        {
            // Speech between two segments belongs to the nearer, and speech far from both to neither.
            var from = segment.Start - (i == 0 ? Stray : Least(Stray, (segment.Start - segments[i - 1].End) / 2));
            var to = segment.End + (i == segments.Count - 1 ? Stray : Least(Stray, (segments[i + 1].Start - segment.End) / 2));
            return WasSaid(segment.Opening, LongestWithin(speech, from, to));
        }).Select(segment => segment.Text));
    }

    /// <summary>
    /// Whether words with this <paramref name="opening"/> were said, where the longest run of speech heard lasts
    /// <paramref name="heard"/>: the opening must be sure where none is, may be less so the longer the speech, and does not
    /// matter once the speech is certain.
    /// </summary>
    public static bool WasSaid(double opening, TimeSpan heard) =>
        opening >= SureOpening * (1 - Math.Pow(heard / CertainSpeech, 1.5));

    // Whisper can end one segment and start the next in the middle of a run: at least half of it counts as the whole.
    private static TimeSpan LongestWithin(IReadOnlyList<SpeechRun> speech, TimeSpan from, TimeSpan to) =>
        speech.Select(run =>
        {
            var within = (run.End < to ? run.End : to) - (run.Start > from ? run.Start : from);
            return within * 2 >= run.End - run.Start ? run.End - run.Start : within;
        }).Append(TimeSpan.Zero).Max();

    private static TimeSpan Least(TimeSpan first, TimeSpan second) => first < second ? first : second;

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
