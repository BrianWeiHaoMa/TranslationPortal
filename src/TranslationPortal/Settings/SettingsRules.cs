using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

/// <summary>The one home of every rule a saved document must keep. Every change and every read passes through <see cref="Check"/>.</summary>
public static class SettingsRules
{
    /// <summary>P6: a context holds at most 2,000 characters, counted as UTF-16 code units.</summary>
    public const int MaxContextLength = 2000;

    /// <summary>
    /// G7: the outgoing voice volume is never silent. The floor keeps it audible on a 16-bit endpoint, where a gain
    /// just above 0 would round every sample to silence.
    /// </summary>
    public const double MinOutgoingVoiceVolume = 0.01;

    private const string HalfCharacter = "The text ends or breaks in half a character.";

    /// <summary>Returns why the document breaks a rule, or null when it keeps them all.</summary>
    public static string? Check(SettingsDocument document)
    {
        return CheckProfiles(document)
            ?? CheckHotkeys(document)
            ?? CheckChoices(document)
            ?? CheckVolumes(document);
    }

    private static string? CheckProfiles(SettingsDocument document)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var profile in document.Profiles)
        {
            if (string.IsNullOrEmpty(profile.Id) || !ids.Add(profile.Id))
            {
                return "Each profile needs its own id.";
            }

            if (string.IsNullOrWhiteSpace(profile.Name))
            {
                return "A profile needs a name.";
            }

            if (!IsWholeText(profile.Name) || !IsWholeText(profile.Context))
            {
                return HalfCharacter;
            }

            if (!Enum.IsDefined(profile.UserLanguage) || !Enum.IsDefined(profile.CallLanguage))
            {
                return "A profile's languages are English, Japanese, or Mandarin Chinese.";
            }

            // Length counts UTF-16 code units, as P6 does; the text is never cut to fit.
            if (profile.Context.Length > MaxContextLength)
            {
                return $"A context holds at most {MaxContextLength:N0} characters.";
            }
        }

        if (document.SelectedProfileId is not null && !ids.Contains(document.SelectedProfileId))
        {
            return "The selected profile does not exist.";
        }

        return null;
    }

    private static string? CheckHotkeys(SettingsDocument document)
    {
        var seen = new HashSet<Hotkey>();
        foreach (var (action, hotkey) in document.Hotkeys)
        {
            if (!Enum.IsDefined(action))
            {
                return "Not a hotkey this build knows.";
            }

            if (!hotkey.NamesAKey)
            {
                return "A hotkey needs a key.";
            }

            if (!seen.Add(hotkey))
            {
                return "That key is already assigned to another hotkey.";
            }
        }

        return null;
    }

    private static string? CheckChoices(SettingsDocument document)
    {
        if (document.Microphone is { } microphone
            && (string.IsNullOrWhiteSpace(microphone.Id) || string.IsNullOrWhiteSpace(microphone.Name)))
        {
            return "A microphone needs Windows' identifier and name.";
        }

        if (document.Microphone is { } named && (!IsWholeText(named.Id) || !IsWholeText(named.Name)))
        {
            return HalfCharacter;
        }

        if (!Enum.IsDefined(document.Engine))
        {
            return "Not an engine this build knows.";
        }

        foreach (var (slot, voice) in document.Voices)
        {
            if (!Enum.IsDefined(slot.Engine) || !Enum.IsDefined(slot.Language))
            {
                return "A voice belongs to a known engine and language.";
            }

            if (string.IsNullOrWhiteSpace(voice))
            {
                return "A voice needs a name.";
            }

            if (!IsWholeText(voice))
            {
                return HalfCharacter;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether every surrogate is paired. A lone one (a pasted emoji cut in half) would be written as U+FFFD and read
    /// back as other text than was saved.
    /// </summary>
    private static bool IsWholeText(string? text)
    {
        if (text is null)
        {
            return false;
        }

        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static string? CheckVolumes(SettingsDocument document)
    {
        // Written as negated ranges so that NaN is refused too.
        if (!(document.OutgoingVoiceVolume >= MinOutgoingVoiceVolume && document.OutgoingVoiceVolume <= 1.0))
        {
            return "The outgoing voice volume is from 1% to full; it is never silent.";
        }

        if (!(document.OutgoingOriginalVolume >= 0.0 && document.OutgoingOriginalVolume <= 1.0))
        {
            return "The outgoing original volume is from silent to full.";
        }

        return null;
    }
}
