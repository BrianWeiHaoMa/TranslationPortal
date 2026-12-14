namespace TranslationPortal.Settings;

/// <summary>
/// How readily open mic hears the user's own speech (G9): Low ignores more background sound, High catches quieter
/// speech. Normal until the user changes it. It governs only the outgoing open-mic detector; the call app's sound is
/// brought to a standard level and judged at Normal.
/// </summary>
public enum OpenMicSensitivity
{
    Low,
    Normal,
    High,
}

public static class OpenMicSensitivities
{
    private static readonly OpenMicSensitivity[] Offered = [OpenMicSensitivity.Low, OpenMicSensitivity.Normal, OpenMicSensitivity.High];

    /// <summary>The stop as saved with the settings and in exports, and as the page and its intents name it.</summary>
    public static string StoredName(this OpenMicSensitivity sensitivity) => sensitivity switch
    {
        OpenMicSensitivity.Low => "low",
        OpenMicSensitivity.Normal => "normal",
        OpenMicSensitivity.High => "high",
        _ => throw new ArgumentOutOfRangeException(nameof(sensitivity), sensitivity, "Not a known open mic sensitivity."),
    };

    /// <summary>Only the three stored names: any other text, "Normal" included, is no sensitivity.</summary>
    public static bool TryParse(string? name, out OpenMicSensitivity sensitivity)
    {
        foreach (var offered in Offered)
        {
            if (string.Equals(offered.StoredName(), name, StringComparison.Ordinal))
            {
                sensitivity = offered;
                return true;
            }
        }

        sensitivity = OpenMicSensitivity.Normal;
        return false;
    }

    /// <summary>A stored name as read from a file: anything else makes the file unreadable rather than Normal.</summary>
    internal static OpenMicSensitivity Read(string? name) =>
        TryParse(name, out var sensitivity) ? sensitivity : throw new FormatException("Not an open mic sensitivity.");

    /// <summary>
    /// The speech detector's probability thresholds: a frame starts speech at or above the onset and keeps it at or
    /// above the lower sustain, so scores near the onset do not flicker. Normal is Silero's own pair.
    /// </summary>
    public static SpeechThresholds Thresholds(this OpenMicSensitivity sensitivity) => sensitivity switch
    {
        OpenMicSensitivity.Low => new(0.65f, 0.50f),
        OpenMicSensitivity.Normal => new(0.50f, 0.35f),
        OpenMicSensitivity.High => new(0.35f, 0.25f),
        _ => throw new ArgumentOutOfRangeException(nameof(sensitivity), sensitivity, "Not a known open mic sensitivity."),
    };
}

public readonly record struct SpeechThresholds(float Onset, float Sustain);
