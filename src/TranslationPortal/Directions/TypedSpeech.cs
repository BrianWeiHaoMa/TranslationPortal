using System.Text;
using TranslationPortal.Clock;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>
/// Type to speak (G7, G29): one line the user types in the main window, spoken while translating or in a ready
/// headphone test as an outgoing utterance that begins and ends at its submission, stamped then (the stamp entry), its
/// text standing as its recognized text without recognition, and taken through the same queue as spoken ones, in the
/// order they began. The text is never written anywhere but the transcript in memory (N3, R4).
/// </summary>
public sealed partial class DirectionsPart
{
    // A ready test only: while its preparation runs no stamp would carry its line (G29).
    private bool CanSayText => mode == OutgoingMode.Translating || HeadphoneTestActive;

    private IntentAnswer? SayTextIntent(Intent intent)
    {
        if (intent.Name != Intent.SayTextName)
        {
            return null;
        }

        if (intent.Arguments is not { Count: 1 or 2 } arguments
            || !arguments.TryGetValue(Intent.SayTextText, out var typed)
            || (arguments.Count == 2 && arguments.GetValueOrDefault(Intent.SayTextTest) != "true"))
        {
            return IntentAnswer.No("Type to speak takes only the text, and test as \"true\" from a headphone test.");
        }

        if (!CanSayText)
        {
            return IntentAnswer.No("Typed lines are spoken while translating or during a headphone test.");
        }

        // Typed in a test that translating has since replaced: it was meant for the headphones only (G29).
        if (arguments.Count == 2 && mode == OutgoingMode.Translating)
        {
            return IntentAnswer.No("The headphone test ended before the line was sent, so it was not spoken to the call.");
        }

        if (TypedLines.Refusal(typed) is { } refusal)
        {
            return IntentAnswer.No(refusal);
        }

        // Behind every captured sound already handled, as a press would be, so it stays in order with them.
        var at = Latest(clock.Now, capturedThrough);
        if (stamps.At(at)?.Utterance is not { } stamp)
        {
            return IntentAnswer.No("The engine cannot speak a typed line now.");
        }

        outgoing.BeginTyped(at, stamp, isTest: mode != OutgoingMode.Translating, typed.Trim());
        Publish();
        return IntentAnswer.Yes;
    }
}

internal sealed partial class OutgoingUtterances
{
    /// <summary>
    /// Opens a typed line submitted at <paramref name="at"/>: its entry carries <paramref name="text"/> as recognized
    /// from the first revision, and it waits behind every older utterance for its steps (the "Whole, in order" entry).
    /// </summary>
    public void BeginTyped(Instant at, UtteranceStamp stamp, bool isTest, string text)
    {
        var utterance = Open(at, stamp, isTest, detected: true, typed: text);
        utterance.Submit(at);
        utterance.CaptureCompletedOrder = coordination.NextCaptureOrder();
        // Under a same-language profile the first revision already carries the text voiced (G17): the page may
        // acknowledge it while the line still waits its turn (the G18 entry).
        if (stamp.Profile.IsSameLanguage)
        {
            utterance.TextRevision = transcript.LatestRevision(utterance.Number);
        }

        StartNextSteps();
        WakeAtNextLatestStart();
    }
}

/// <summary>What a typed line must be to be spoken: one whole line with words, no longer than a context.</summary>
internal static class TypedLines
{
    /// <summary>Why <paramref name="typed"/> cannot be spoken, or null when its trimmed text can.</summary>
    public static string? Refusal(string typed)
    {
        if (!SettingsRules.IsWholeText(typed))
        {
            return "The text ends or breaks in half a character.";
        }

        // Checked before trimming, so a tab or line break at either end is refused, never silently dropped.
        if (typed.Any(character => char.IsControl(character) || character is '\u2028' or '\u2029'))
        {
            return "Type one line: no line breaks or tabs.";
        }

        // Only spaces are left to trim once control characters and line separators are refused.
        var text = typed.Trim();
        if (text.Length > SettingsRules.MaxContextLength)
        {
            return $"A typed line holds at most {SettingsRules.MaxContextLength:N0} characters.";
        }

        return text.EnumerateRunes().Any(Rune.IsLetterOrDigit) ? null : "Type some words to speak.";
    }
}
