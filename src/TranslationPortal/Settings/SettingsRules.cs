using System.Collections.Immutable;
using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

/// <summary>The one home of every rule a saved document must keep. Every change and every read passes through <see cref="Check"/>.</summary>
public static class SettingsRules
{
    /// <summary>P6: a context holds at most 2,000 characters, counted as UTF-16 code units.</summary>
    public const int MaxContextLength = 2000;

    /// <summary>P6: a voice style holds at most 100 characters, counted as UTF-16 code units.</summary>
    public const int MaxVoiceStyleLength = 100;

    /// <summary>
    /// G7: the outgoing voice volume is never silent. The floor keeps it audible on a 16-bit endpoint, where a gain
    /// just above 0 would round every sample to silence.
    /// </summary>
    public const double MinOutgoingVoiceVolume = 0.01;

    /// <summary>
    /// G30: the sounds' one volume is never silent. The default plays them as loud as builds before this setting did;
    /// the top plays them twice as loud, still well short of full scale.
    /// </summary>
    public const double MinCueVolume = 0.1;
    public const double DefaultCueVolume = 0.5;
    public const double MaxCueVolume = 1.0;

    public const int MinOpenMicPauseMilliseconds = 100;
    public const int DefaultOpenMicPauseMilliseconds = 800;
    public const int MaxOpenMicPauseMilliseconds = 5000;

    public const int MinOpenMicMaximumMilliseconds = 1000;
    public const int DefaultOpenMicMaximumMilliseconds = 15000;
    public const int MaxOpenMicMaximumMilliseconds = 60000;

    /// <summary>
    /// G27: the shortest limit leaves room for a short sentence's three steps and its first frame, so that some
    /// translations can still start within it; the longest is the open-mic maximum utterance length's.
    /// </summary>
    public const int MinOutgoingLagLimitMilliseconds = 2000;
    public const int MaxOutgoingLagLimitMilliseconds = 60000;

    /// <summary>The finite lag limits the Outgoing view offers, shortest first; each is within the bounds above.</summary>
    public static readonly ImmutableArray<int> OutgoingLagLimitChoicesMilliseconds =
        [MinOutgoingLagLimitMilliseconds, 3000, 4000, 5000, 6000, 8000, 10000, 15000, 20000, 30000, 45000, MaxOutgoingLagLimitMilliseconds];

    public const int MinRecentConversationLength = 0;
    public const int DefaultRecentConversationLength = 8;
    public const int MaxRecentConversationLength = 20;

    /// <summary>G13: the incoming voice volume is never silent.</summary>
    public const double MinIncomingVoiceVolume = 0.01;

    public const int MinIncomingPauseMilliseconds = 100;
    public const int DefaultIncomingPauseMilliseconds = 800;
    public const int MaxIncomingPauseMilliseconds = 5000;

    public const int MinIncomingMaximumMilliseconds = 1000;
    public const int DefaultIncomingMaximumMilliseconds = 15000;
    public const int MaxIncomingMaximumMilliseconds = 60000;

    public const int MinIncomingLagLimitMilliseconds = 2000;
    public const int MaxIncomingLagLimitMilliseconds = 60000;

    /// <summary>The finite lag limits the Incoming view offers, shortest first; each is within the bounds above.</summary>
    public static readonly ImmutableArray<int> IncomingLagLimitChoicesMilliseconds = OutgoingLagLimitChoicesMilliseconds;

    private const string HalfCharacter = "The text ends or breaks in half a character.";

    internal static bool IsRecentConversationLengthValid(int length) =>
        length is >= MinRecentConversationLength and <= MaxRecentConversationLength;

    /// <summary>Returns why the document breaks a rule, or null when it keeps them all.</summary>
    public static string? Check(SettingsDocument document)
    {
        return CheckProfiles(document)
            ?? CheckHotkeys(document)
            ?? CheckChoices(document)
            ?? CheckCapture(document)
            ?? CheckVolumes(document)
            ?? CheckOutgoingLagLimit(document)
            ?? CheckIncoming(document)
            ?? (IsRecentConversationLengthValid(document.RecentConversationLength)
                ? null
                : $"The conversation memory length must be from {MinRecentConversationLength} to {MaxRecentConversationLength} utterances.");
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
                return "A profile's languages are languages TranslationPortal offers.";
            }

            // Length counts UTF-16 code units, as P6 does; the text is never cut to fit.
            if (profile.Context.Length > MaxContextLength)
            {
                return $"A context holds at most {MaxContextLength:N0} characters.";
            }

            if (CheckVoiceStyle(profile.VoiceStyle) is { } styleRefusal)
            {
                return styleRefusal;
            }
        }

        if (document.SelectedProfileId is not null && !ids.Contains(document.SelectedProfileId))
        {
            return "The selected profile does not exist.";
        }

        if (document.IncomingProfileId is not null && !ids.Contains(document.IncomingProfileId))
        {
            return "The incoming profile does not exist.";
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

    /// <summary>A chosen device needs Windows' identifier and name, each whole text, unless it is Windows' default, which stores neither.</summary>
    private static string? CheckDevice(DeviceChoice? device, string unnamed)
    {
        if (device is null || device == DeviceChoice.WindowsDefault)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(device.Id) || string.IsNullOrWhiteSpace(device.Name))
        {
            return unnamed;
        }

        return !IsWholeText(device.Id) || !IsWholeText(device.Name) ? HalfCharacter : null;
    }

    private static string? CheckChoices(SettingsDocument document)
    {
        if ((CheckDevice(document.Microphone, "A microphone needs Windows' identifier and name.") ?? CheckDevice(document.Headphones, "The headphones need Windows' identifier and name.")) is { } refusal)
        {
            return refusal;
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

    /// <summary>Returns why a voice style breaks a rule (P6), or null when it keeps them: whole one-line text, never cut.</summary>
    public static string? CheckVoiceStyle(string? style)
    {
        if (style is null || !IsWholeText(style))
        {
            return HalfCharacter;
        }

        if (style.Any(character => char.IsControl(character) || character is '\u2028' or '\u2029'))
        {
            return "A voice style is one line of text.";
        }

        return style.Length > MaxVoiceStyleLength ? $"A voice style holds at most {MaxVoiceStyleLength} characters." : null;
    }

    /// <summary>
    /// The voice style as saved: its surrounding spaces gone, but never a line break or other control character, which
    /// stays for <see cref="CheckVoiceStyle"/> to refuse rather than vanish.
    /// </summary>
    public static string TrimVoiceStyle(string style)
    {
        static bool IsSpace(char character) => char.IsWhiteSpace(character) && !char.IsControl(character) && character is not ('\u2028' or '\u2029');
        var (start, end) = (0, style.Length);
        while (start < end && IsSpace(style[start]))
        {
            start++;
        }

        while (end > start && IsSpace(style[end - 1]))
        {
            end--;
        }

        return style[start..end];
    }

    /// <summary>
    /// Whether every surrogate is paired. A lone one (a pasted emoji cut in half) would be written as U+FFFD and read
    /// back as other text than was saved.
    /// </summary>
    internal static bool IsWholeText(string? text)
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

    private static string? CheckCapture(SettingsDocument document)
    {
        if (!Enum.IsDefined(document.OutgoingCaptureStyle))
        {
            return "Choose push-to-talk or open mic.";
        }

        if (document.OpenMicPauseMilliseconds is < MinOpenMicPauseMilliseconds or > MaxOpenMicPauseMilliseconds)
        {
            return $"The open-mic pause length must be from {MinOpenMicPauseMilliseconds} to {MaxOpenMicPauseMilliseconds} milliseconds.";
        }

        if (document.OpenMicMaximumMilliseconds is < MinOpenMicMaximumMilliseconds or > MaxOpenMicMaximumMilliseconds)
        {
            return $"The open-mic maximum utterance length must be from {MinOpenMicMaximumMilliseconds} to {MaxOpenMicMaximumMilliseconds} milliseconds.";
        }

        if (!Enum.IsDefined(document.OpenMicSensitivity))
        {
            return "The open mic sensitivity is low, normal or high.";
        }

        return null;
    }

    private static string? CheckOutgoingLagLimit(SettingsDocument document) =>
        document.OutgoingLagLimitMilliseconds is null or (>= MinOutgoingLagLimitMilliseconds and <= MaxOutgoingLagLimitMilliseconds)
            ? null
            : $"The outgoing lag limit must be none or from {MinOutgoingLagLimitMilliseconds} to {MaxOutgoingLagLimitMilliseconds} milliseconds.";

    private static string? CheckIncoming(SettingsDocument document)
    {
        if (document.CallApp is { } callApp)
        {
            if (string.IsNullOrWhiteSpace(callApp.Path) || string.IsNullOrWhiteSpace(Path.GetFileName(callApp.Path)))
            {
                return "A call app needs an executable path.";
            }

            if (!IsWholeText(callApp.Path) || !IsWholeText(callApp.ProductName) || !IsWholeText(callApp.CompanyName))
            {
                return HalfCharacter;
            }
        }

        if (!(document.IncomingVoiceVolume >= MinIncomingVoiceVolume && document.IncomingVoiceVolume <= 1.0))
        {
            return "The incoming voice volume is from 1% to full; it is never silent.";
        }

        if (document.IncomingPauseMilliseconds is < MinIncomingPauseMilliseconds or > MaxIncomingPauseMilliseconds)
        {
            return $"The incoming pause length must be from {MinIncomingPauseMilliseconds} to {MaxIncomingPauseMilliseconds} milliseconds.";
        }

        if (document.IncomingMaximumMilliseconds is < MinIncomingMaximumMilliseconds or > MaxIncomingMaximumMilliseconds)
        {
            return $"The incoming maximum utterance length must be from {MinIncomingMaximumMilliseconds} to {MaxIncomingMaximumMilliseconds} milliseconds.";
        }

        if (document.IncomingLagLimitMilliseconds is not (null or (>= MinIncomingLagLimitMilliseconds and <= MaxIncomingLagLimitMilliseconds)))
        {
            return $"The incoming lag limit must be none or from {MinIncomingLagLimitMilliseconds} to {MaxIncomingLagLimitMilliseconds} milliseconds.";
        }

        return null;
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
            return "Your mic in the call must be from silent to full.";
        }

        if (!(document.MonitorVolume >= 0.0 && document.MonitorVolume <= 1.0))
        {
            return "Hear the translation must be from silent to full.";
        }

        if (!(document.CueVolume >= MinCueVolume && document.CueVolume <= MaxCueVolume))
        {
            return "The cue volume is from 10% to 100%; it is never silent.";
        }

        if (!Enum.IsDefined(document.OutgoingVoiceSpeed) || !Enum.IsDefined(document.IncomingVoiceSpeed))
        {
            return "A voice speed is 0.8×, 0.9×, normal, 1.15× or 1.3×.";
        }

        return null;
    }
}
