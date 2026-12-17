using System.Globalization;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>One thing an import would replace: its group on the import's table, what it is, and how it reads on this PC and in the file.</summary>
internal sealed record SettingsDifference(string Group, string Label, string Before, string After);

/// <summary>
/// What an import would replace, in words (G31): each part of everything saved that differs between this PC's document
/// and the file's, as a row of its group. No word joins the two sides, so a name holding any character reads verbatim.
/// </summary>
internal static class SettingsComparison
{
    public const string ProfilesGroup = "Profiles";
    public const string HotkeysGroup = "Hotkeys";
    public const string DevicesGroup = "Devices and call app";
    public const string VoicesGroup = "Voices";
    public const string SettingsGroup = "Settings";
    private const string None = "None";
    private const string DefaultVoice = "The engine's default";

    /// <summary>Each difference, group by group in the order the table shows them; empty when the file holds what is saved here.</summary>
    public static IReadOnlyList<SettingsDifference> Differences(SettingsDocument saved, SettingsDocument file, Func<Hotkey, string> say)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(say);
        var rows = new List<SettingsDifference>();
        var profileLabels = new ProfileComparisonLabels(saved, file);
        AddProfiles(rows, saved, file, profileLabels);
        AddProfileSelection(rows, profileLabels, "Selected profile", saved.SelectedProfileId, saved.SelectedProfile, file.SelectedProfileId, file.SelectedProfile, None);
        AddProfileSelection(rows, profileLabels, "Incoming profile", saved.SeparateIncomingProfileId, saved.IncomingProfile, file.SeparateIncomingProfileId, file.IncomingProfile, "Same as outgoing");
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            AddHotkey(rows, $"{HotkeyMessages.Capitalized(action)} hotkey", saved.HotkeyFor(action), file.HotkeyFor(action), say);
        }

        // A device is compared whole: the same name on another identifier is another endpoint.
        AddDevice(rows, "Microphone", saved.Microphone, file.Microphone);
        AddDevice(rows, "Headphones", saved.Headphones, file.Headphones);
        AddCallApp(rows, saved.CallApp, file.CallApp);
        // Only a voice chosen on one side can differ, and a voice is chosen only for a language its engine offers.
        foreach (var (engine, language) in saved.Voices.Keys.Union(file.Voices.Keys).OrderBy(slot => slot.Engine).ThenBy(slot => slot.Language))
        {
            AddVoice(rows, engine, language, saved.VoiceFor(engine, language), file.VoiceFor(engine, language));
        }

        Add(rows, SettingsGroup, "Engine", WindowMessages.EngineLabel(saved.Engine), WindowMessages.EngineLabel(file.Engine));
        Add(rows, SettingsGroup, "Theme", Theme(saved.Theme), Theme(file.Theme));
        Add(rows, SettingsGroup, "Text size", TextSizePercent(saved.TextSize), TextSizePercent(file.TextSize));
        // Named as General's Window card labels it.
        Add(rows, SettingsGroup, "Keep running when I close the window", saved.CloseToTray ? "On" : "Off", file.CloseToTray ? "On" : "Off");
        Add(rows, SettingsGroup, "Capture", CaptureStyle(saved.OutgoingCaptureStyle), CaptureStyle(file.OutgoingCaptureStyle));
        Add(rows, SettingsGroup, "Open mic pause length", Seconds(saved.OpenMicPauseMilliseconds), Seconds(file.OpenMicPauseMilliseconds));
        Add(rows, SettingsGroup, "Open mic maximum utterance length", Seconds(saved.OpenMicMaximumMilliseconds), Seconds(file.OpenMicMaximumMilliseconds));
        Add(rows, SettingsGroup, "Open mic sensitivity", Sensitivity(saved.OpenMicSensitivity), Sensitivity(file.OpenMicSensitivity));
        // Named as the Outgoing view labels them, carrying Outgoing where Incoming shares a label.
        AddVolume(rows, "Outgoing translated voice", saved.OutgoingVoiceVolume, file.OutgoingVoiceVolume);
        AddVolume(rows, "Your mic in the call", saved.OutgoingOriginalVolume, file.OutgoingOriginalVolume);
        AddVolume(rows, "Hear the translation", saved.MonitorVolume, file.MonitorVolume);
        Add(rows, SettingsGroup, "Outgoing voice speed", Speed(saved.OutgoingVoiceSpeed), Speed(file.OutgoingVoiceSpeed));
        Add(rows, SettingsGroup, "Outgoing lag limit", LagLimit(saved.OutgoingLagLimitMilliseconds), LagLimit(file.OutgoingLagLimitMilliseconds));
        Add(rows, SettingsGroup, "Incoming pause length", Seconds(saved.IncomingPauseMilliseconds), Seconds(file.IncomingPauseMilliseconds));
        Add(rows, SettingsGroup, "Incoming maximum utterance length", Seconds(saved.IncomingMaximumMilliseconds), Seconds(file.IncomingMaximumMilliseconds));
        AddVolume(rows, "Incoming translated voice", saved.IncomingVoiceVolume, file.IncomingVoiceVolume);
        Add(rows, SettingsGroup, "Incoming voice speed", Speed(saved.IncomingVoiceSpeed), Speed(file.IncomingVoiceSpeed));
        Add(rows, SettingsGroup, "Incoming lag limit", LagLimit(saved.IncomingLagLimitMilliseconds), LagLimit(file.IncomingLagLimitMilliseconds));
        Add(rows, SettingsGroup, "Listen while Incoming is off", saved.Listening ? "On" : "Off", file.Listening ? "On" : "Off");
        // Named as the Sounds card on Hotkeys & sounds labels them.
        Add(rows, SettingsGroup, "Sound effects", Sounds(saved.SoundEffectsSilenced), Sounds(file.SoundEffectsSilenced));
        AddVolume(rows, "Cue volume", saved.CueVolume, file.CueVolume);
        Add(rows, SettingsGroup, "Mode & cancel cues", Sounds(saved.ModeSoundsSilenced), Sounds(file.ModeSoundsSilenced));
        Add(rows, SettingsGroup, "Push-to-talk outside Translating", Sounds(saved.PressSoundSilenced), Sounds(file.PressSoundSilenced));
        Add(rows, SettingsGroup, "Warnings & failures", Sounds(saved.WarningSoundsSilenced), Sounds(file.WarningSoundsSilenced));
        Add(rows, SettingsGroup, "Tap twice to cancel", saved.PushToTalkTapsCancel ? "On" : "Off", file.PushToTalkTapsCancel ? "On" : "Off");
        Add(rows, SettingsGroup, "Conversation memory length",
            saved.RecentConversationLength.ToString(CultureInfo.InvariantCulture), file.RecentConversationLength.ToString(CultureInfo.InvariantCulture));

        // Settings' own writer decides whether anything differs, so a difference no row above words is never said as nothing.
        if (rows.Count == 0 && !SettingsJson.Write(saved with { Version = file.Version }).AsSpan().SequenceEqual(SettingsJson.Write(file)))
        {
            rows.Add(new(SettingsGroup, "Other saved details", "As saved here", "As in the file"));
        }

        return rows;
    }

    private static void AddProfiles(List<SettingsDifference> rows, SettingsDocument saved, SettingsDocument file, ProfileComparisonLabels profileLabels)
    {
        foreach (var profile in saved.Profiles)
        {
            if (file.FindProfile(profile.Id) is not { } incoming)
            {
                rows.Add(new(ProfilesGroup, profileLabels.LabelOf(profile), LanguagePair(profile), "Deleted"));
                continue;
            }

            // One row per kept profile, so edits to one of two alike-named profiles never read as edits to both.
            var (before, after) = (new List<string>(), new List<string>());
            if (incoming.Name != profile.Name)
            {
                before.Add($"Named “{profile.Name}”");
                after.Add($"Named “{incoming.Name}”");
            }

            var pairChanged = incoming.UserLanguage != profile.UserLanguage || incoming.CallLanguage != profile.CallLanguage;
            if (pairChanged)
            {
                before.Add(LanguagePair(profile));
                after.Add(LanguagePair(incoming));
            }

            if (incoming.Context != profile.Context)
            {
                before.Add("This PC's context");
                after.Add("The file's context");
            }

            if (incoming.VoiceStyle != profile.VoiceStyle)
            {
                before.Add(VoiceStyle(profile));
                after.Add(VoiceStyle(incoming));
            }

            if (before.Count > 0)
            {
                var rowLabel = profileLabels.EditLabelOf(profile, pairUnchanged: !pairChanged, LanguagePair(profile));
                rows.Add(new(ProfilesGroup, rowLabel, string.Join(" · ", before), string.Join(" · ", after)));
            }
        }

        foreach (var incoming in file.Profiles.Where(profile => saved.FindProfile(profile.Id) is null))
        {
            var style = incoming.VoiceStyle.Length == 0 ? "" : $" · {VoiceStyle(incoming)}";
            rows.Add(new(ProfilesGroup, profileLabels.LabelOf(incoming), "Not on this PC", $"Added, {LanguagePair(incoming)}{style}"));
        }

        // The Profiles view lists them in their saved order.
        var kept = saved.Profiles.Where(profile => file.FindProfile(profile.Id) is not null).Select(profile => profile.Id);
        var arriving = file.Profiles.Where(profile => saved.FindProfile(profile.Id) is not null).Select(profile => profile.Id);
        if (!kept.SequenceEqual(arriving))
        {
            rows.Add(new(ProfilesGroup, "Order of the profiles", "This PC's order", "The file's order"));
        }
    }

    private static string VoiceStyle(Profile profile) => profile.VoiceStyle.Length == 0 ? "No voice style" : $"Voice style “{profile.VoiceStyle}”";

    // By id: profiles may share a name, and the selection is what governs the next utterance (G16).
    private static void AddProfileSelection(
        List<SettingsDifference> rows, ProfileComparisonLabels profileLabels, string label, string? savedId, Profile? savedProfile, string? fileId, Profile? fileProfile, string noneLabel)
    {
        if (savedId == fileId)
        {
            return;
        }

        var before = savedProfile is not null ? $"{profileLabels.LabelOf(savedProfile)} ({LanguagePair(savedProfile)})" : noneLabel;
        var after = fileProfile is not null ? $"{profileLabels.LabelOf(fileProfile)} ({LanguagePair(fileProfile)})" : noneLabel;
        rows.Add(new(ProfilesGroup, label, before, LooksSameInHtml(before, after) ? $"Another profile, {after}" : after));
    }

    private static void AddDevice(List<SettingsDifference> rows, string label, DeviceChoice? saved, DeviceChoice? file)
    {
        if (saved == file)
        {
            return;
        }

        var before = DeviceLabel(saved);
        var after = DeviceLabel(file);
        rows.Add(new(DevicesGroup, label, before, after != before ? after
            : file is { FollowsWindowsDefault: true } ? $"{after}, following Windows"
            : $"Another device named {after}"));
    }

    // Windows' default is its own choice even while Windows' default device has the other choice's name.
    private static string DeviceLabel(DeviceChoice? device) =>
        device is { FollowsWindowsDefault: true } ? AudioDeviceView.WindowsDefaultName : device?.Name ?? None;

    // Two call apps sharing a display name at different paths (or with different version info) are still distinct choices.
    private static void AddCallApp(List<SettingsDifference> rows, CallAppChoice? saved, CallAppChoice? file)
    {
        if (saved == file)
        {
            return;
        }

        var before = saved?.DisplayName ?? None;
        var after = file?.DisplayName ?? None;
        if (after == before)
        {
            if (saved is not null && file is not null && !string.Equals(saved.Path, file.Path, StringComparison.OrdinalIgnoreCase))
            {
                rows.Add(new(DevicesGroup, "Call app", $"{before} ({saved.Path})", $"{after} ({file.Path})"));
            }
            else if (saved is not null && file is not null)
            {
                var includeProduct = !string.Equals(saved.ProductName, file.ProductName, StringComparison.Ordinal);
                rows.Add(new(DevicesGroup, "Call app", $"{before} ({CallAppDetails(saved, includeProduct)})", $"{after} ({CallAppDetails(file, includeProduct)})"));
            }
            else
            {
                rows.Add(new(DevicesGroup, "Call app", before, $"Another program named {after}"));
            }

            return;
        }

        rows.Add(new(DevicesGroup, "Call app", before, after));
    }

    private static string CallAppDetails(CallAppChoice callApp, bool includeProduct)
    {
        var parts = new List<string>();
        if (includeProduct)
        {
            parts.Add(string.IsNullOrWhiteSpace(callApp.ProductName) ? "no product name" : $"product “{callApp.ProductName}”");
        }

        if (!string.IsNullOrWhiteSpace(callApp.CompanyName))
        {
            parts.Add(callApp.CompanyName.Trim());
        }

        parts.Add(callApp.Path);
        return string.Join(", ", parts);
    }

    // Two keys Windows names alike are still two keys: the hotkey acts on the file's.
    private static void AddHotkey(List<SettingsDifference> rows, string label, Hotkey? saved, Hotkey? file, Func<Hotkey, string> say)
    {
        if (saved == file)
        {
            return;
        }

        var (before, after) = (Say(saved, say), Say(file, say));
        rows.Add(new(HotkeysGroup, label, before, after == before ? $"Another key also shown as {after}" : after));
    }

    // Voices are compared by stored id so two distinct ids that look alike after HTML whitespace collapsing never vanish
    // or read identically (G31). Catalogued local voices disambiguate with Voices' readable detail before falling back.
    private static void AddVoice(List<SettingsDifference> rows, EngineName engine, Language language, string? saved, string? file)
    {
        if (string.Equals(saved, file, StringComparison.Ordinal))
        {
            return;
        }

        var label = $"{WindowMessages.EngineLabel(engine)} voice for {language.Words()}";
        var (before, beforeDetail) = VoiceDisplay(engine, saved);
        var (after, afterDetail) = VoiceDisplay(engine, file);
        if (LooksSameInHtml(before, after))
        {
            before = DisambiguateVoice(saved, before, beforeDetail);
            after = DisambiguateVoice(file, after, afterDetail);
            if (LooksSameInHtml(before, after))
            {
                before = QuoteVoice(saved, before);
                after = QuoteVoice(file, after);
            }
        }

        rows.Add(new(VoicesGroup, label, before, after));
    }

    private static (string Name, string? Detail) VoiceDisplay(EngineName engine, string? voice) =>
        voice is null ? (DefaultVoice, null) : VoiceMessages.Shown(engine, voice);

    private static string DisambiguateVoice(string? raw, string shown, string? detail) => raw switch
    {
        null => DefaultVoice,
        _ when detail is not null => $"{shown} ({detail})",
        _ when LooksSameInHtml(shown, DefaultVoice) => $"Voice “{PreserveSpaces(raw)}”",
        _ when !string.Equals(raw, NormalizeHtmlWhitespace(raw), StringComparison.Ordinal) => $"“{PreserveSpaces(raw)}”",
        _ => shown,
    };

    private static string QuoteVoice(string? raw, string shown) => raw is null
        ? DefaultVoice
        : string.Equals(raw, shown, StringComparison.Ordinal) ? $"“{PreserveSpaces(raw)}”" : $"{shown} ({PreserveSpaces(raw)})";

    private static string PreserveSpaces(string text) => text.Replace(' ', '\u00A0');

    private static bool LooksSameInHtml(string one, string other) =>
        string.Equals(NormalizeHtmlWhitespace(one), NormalizeHtmlWhitespace(other), StringComparison.Ordinal);

    private static string NormalizeHtmlWhitespace(string text) => ProfileComparisonLabels.NormalizeHtmlWhitespace(text);

    // Volumes match Settings' percentage readouts while keeping every distinct stored double distinct (G31).
    private static void AddVolume(List<SettingsDifference> rows, string label, double saved, double file)
    {
        if (saved == file)
        {
            return;
        }

        rows.Add(new(SettingsGroup, label, Percent(saved), Percent(file)));
    }

    private static void Add(List<SettingsDifference> rows, string group, string label, string saved, string file)
    {
        if (!string.Equals(saved, file, StringComparison.Ordinal))
        {
            rows.Add(new(group, label, saved, file));
        }
    }

    // In words, so a pair never reads like the arrow between this PC and the file.
    private static string LanguagePair(Profile profile) =>
        $"{profile.UserLanguage.Words()} to {profile.CallLanguage.Words()}";

    private static string Say(Hotkey? hotkey, Func<Hotkey, string> say) => hotkey is { } assigned ? say(assigned) : "Not assigned";

    private static string Theme(ThemeChoice theme) => theme switch
    {
        ThemeChoice.Light => "Light",
        ThemeChoice.Dark => "Dark",
        _ => "Match Windows",
    };

    private static string Speed(VoiceSpeed speed) => speed == VoiceSpeed.Normal ? "1× (normal)" : speed.StoredName() + "×";

    private static string TextSizePercent(TextSize size) => size.Percent().ToString(CultureInfo.InvariantCulture) + "%";

    private static string Sensitivity(OpenMicSensitivity sensitivity) => sensitivity switch
    {
        OpenMicSensitivity.Low => "Low",
        OpenMicSensitivity.High => "High",
        _ => "Normal",
    };

    private static string CaptureStyle(OutgoingCaptureStyle style) => style == OutgoingCaptureStyle.OpenMic ? "Open mic" : "Push-to-talk";

    private static string Seconds(int milliseconds) => (milliseconds / 1000m).ToString("0.### s", CultureInfo.InvariantCulture);

    // Exact base-10 shift by two decimal places of the shortest round-trip string, so Settings' percentages ("75%", "0%")
    // hold while differing doubles never collide through binary multiplication (0.7 vs 0.7000000000000001).
    private static string Percent(double volume)
    {
        if (volume == 0)
        {
            return "0%";
        }

        if (!double.IsFinite(volume))
        {
            return volume.ToString("G", CultureInfo.InvariantCulture) + "%";
        }

        var text = volume.ToString("G", CultureInfo.InvariantCulture);
        var sign = "";
        if (text[0] == '-')
        {
            sign = "-";
            text = text[1..];
        }

        var exponent = 0;
        var eIndex = text.IndexOfAny(['e', 'E']);
        if (eIndex >= 0)
        {
            exponent = int.Parse(text[(eIndex + 1)..], CultureInfo.InvariantCulture);
            text = text[..eIndex];
        }

        var dotIndex = text.IndexOf('.', StringComparison.Ordinal);
        string digits;
        if (dotIndex >= 0)
        {
            exponent -= text.Length - dotIndex - 1;
            digits = text[..dotIndex] + text[(dotIndex + 1)..];
        }
        else
        {
            digits = text;
        }

        digits = digits.TrimStart('0');
        if (digits.Length == 0)
        {
            return "0%";
        }

        exponent += 2;
        var point = digits.Length + exponent;
        if (point >= digits.Length)
        {
            return sign + digits + new string('0', point - digits.Length) + "%";
        }

        if (point > 0)
        {
            var fractional = digits[point..].TrimEnd('0');
            return fractional.Length == 0
                ? sign + digits[..point] + "%"
                : sign + digits[..point] + "." + fractional + "%";
        }

        var leadingZeros = -point;
        if (leadingZeros <= 20)
        {
            return sign + "0." + new string('0', leadingZeros) + digits.TrimEnd('0') + "%";
        }

        var mantissa = digits.Length == 1 ? digits : digits[0] + "." + digits[1..].TrimEnd('0');
        return $"{sign}{mantissa}e{(point - 1).ToString(CultureInfo.InvariantCulture)}%";
    }

    private static string LagLimit(int? milliseconds) =>
        milliseconds is { } limit ? $"{(limit / 1000m).ToString("0.###", CultureInfo.InvariantCulture)} seconds" : None;

    private static string Sounds(bool silenced) => silenced ? "Off" : "On";
}
