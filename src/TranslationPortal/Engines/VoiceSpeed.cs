namespace TranslationPortal.Engines;

/// <summary>
/// How fast a direction's translated voice speaks (G7, G13), as a percent of the voice's own pace: one of five stops,
/// normal until the user changes it. An utterance is voiced at the speed stamped on it when it began; a voice sample
/// always at normal (Composition Engines).
/// </summary>
public enum VoiceSpeed
{
    Slowest = 80,
    Slower = 90,
    Normal = 100,
    Faster = 115,
    Fastest = 130,
}

public static class VoiceSpeeds
{
    private static readonly VoiceSpeed[] Offered = [VoiceSpeed.Slowest, VoiceSpeed.Slower, VoiceSpeed.Normal, VoiceSpeed.Faster, VoiceSpeed.Fastest];

    /// <summary>The factor a voice model that takes a numeric speed is given: 1 is the voice's own pace.</summary>
    public static float Factor(this VoiceSpeed speed) =>
        Enum.IsDefined(speed) ? (int)speed / 100f : throw new ArgumentOutOfRangeException(nameof(speed), speed, "Not a known voice speed.");

    /// <summary>The stop as saved with the settings and in exports, and as the page and its intents name it: "0.8" to "1.3".</summary>
    public static string StoredName(this VoiceSpeed speed) => speed switch
    {
        VoiceSpeed.Slowest => "0.8",
        VoiceSpeed.Slower => "0.9",
        VoiceSpeed.Normal => "1",
        VoiceSpeed.Faster => "1.15",
        VoiceSpeed.Fastest => "1.3",
        _ => throw new ArgumentOutOfRangeException(nameof(speed), speed, "Not a known voice speed."),
    };

    /// <summary>Only the five stored names: any other text, "1.0" included, is no voice speed.</summary>
    public static bool TryParse(string? name, out VoiceSpeed speed)
    {
        foreach (var offered in Offered)
        {
            if (string.Equals(offered.StoredName(), name, StringComparison.Ordinal))
            {
                speed = offered;
                return true;
            }
        }

        speed = VoiceSpeed.Normal;
        return false;
    }
}
