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
    // tells. Speech can open less surely than that, so the detector is asked too: how long it hears speech, and for how long
    // it is sure, which tells a word from a cough of the same length and which a whispered word seldom gets.
    // Fitted to what large-v3-turbo and the detector made of recorded one-word answers, coughs and other noises, held and
    // cut as open mic cuts them, and of generated noise and speech in the four languages. Hiss opened at up to 0.82 with no
    // speech heard; coughs mostly below 0.3, the detector sure for 0.32 s at most; words of 0.3 to 0.6 s at 0.1 to 0.9, the
    // detector sure for most of them. A little overlaps: some words that open below 0.2 are dropped, and a cough told
    // Mandarin can pass as 「啊」, as can a fit of coughing whose second segment repeats the first.
    // They rest on what SpeechInRecording.Hear prepares: a lone word or cough after the sound open mic captured before it,
    // after part of its pause, or after faint noise. A quiet 「はい」 cut inside its first sound is heard in pieces of 0.1 to
    // 0.3 s, the detector sure of none, and passes only because it opens at about 0.9 there; with nothing before it, it
    // opened at 0.4 to 0.7 and was dropped.
    // Whisper's own no-speech probability is no help: this model's is the same over noise and speech.
    private const double SureOpening = 0.9;
    private static readonly TimeSpan CertainHeard = TimeSpan.FromSeconds(0.7);
    internal static readonly TimeSpan CertainSure = TimeSpan.FromSeconds(0.4);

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
            return WasSaid(segment.Opening, speech, from, to);
        }).Select(segment => segment.Text));
    }

    /// <summary>
    /// Whether words with this <paramref name="opening"/> were said, where the detector hears an unbroken run of speech that
    /// lasts <paramref name="heard"/> and is <paramref name="sure"/> of it for that long: the opening must be sure where there
    /// is none, may be less so the longer either lasts, and does not matter once one of them is certain.
    /// </summary>
    public static bool WasSaid(double opening, TimeSpan heard, TimeSpan sure) =>
        opening >= SureOpening * (1 - Math.Pow(Math.Max(heard / CertainHeard, sure / CertainSure), 1.25));

    private static bool WasSaid(double opening, IReadOnlyList<SpeechRun> speech, TimeSpan from, TimeSpan to) =>
        WasSaid(opening, TimeSpan.Zero, TimeSpan.Zero) || speech.Any(run =>
        {
            // Whisper can end one segment and start the next in the middle of a run: at least half of it counts as the whole,
            // and less as the time that lies within, which need not be where the detector was sure.
            var within = Least(run.End, to) - (run.Start > from ? run.Start : from);
            return within > TimeSpan.Zero && (within * 2 >= run.End - run.Start
                ? WasSaid(opening, run.End - run.Start, run.Sure)
                : WasSaid(opening, within, TimeSpan.Zero));
        });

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
