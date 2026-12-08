using System.Globalization;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// What an import would replace, in words (G31): each part of everything saved that differs between this PC's document
/// and the file's, said as "this PC → the file".
/// </summary>
internal static class SettingsComparison
{
    private const string None = "None";

    /// <summary>Each difference, in the order the views show them; empty when the file holds what is saved here.</summary>
    public static IReadOnlyList<string> Differences(SettingsDocument saved, SettingsDocument file, Func<Hotkey, string> say)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(say);
        var lines = new List<string>();
        AddProfiles(lines, saved, file);
        AddProfileSelection(lines, "Selected profile", saved.SelectedProfileId, saved.SelectedProfile, file.SelectedProfileId, file.SelectedProfile, None);
        AddProfileSelection(lines, "Incoming profile", saved.SeparateIncomingProfileId, saved.IncomingProfile, file.SeparateIncomingProfileId, file.IncomingProfile, "Same as outgoing");
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            AddHotkey(lines, $"{HotkeyMessages.Capitalized(action)} hotkey", saved.HotkeyFor(action), file.HotkeyFor(action), say);
        }

        // A device is compared whole: the same name on another identifier is another endpoint.
        AddDevice(lines, "Microphone", saved.Microphone, file.Microphone);
        AddDevice(lines, "Headphones", saved.Headphones, file.Headphones);
        AddCallApp(lines, saved.CallApp, file.CallApp);
        Add(lines, "Engine", WindowMessages.EngineLabel(saved.Engine), WindowMessages.EngineLabel(file.Engine));
        foreach (var engine in Enum.GetValues<EngineName>())
        {
            foreach (var language in Enum.GetValues<Language>())
            {
                Add(lines, $"{WindowMessages.EngineLabel(engine)} voice for {WindowMessages.LanguageLabel(language)}",
                    saved.VoiceFor(engine, language) ?? "The engine's default", file.VoiceFor(engine, language) ?? "The engine's default");
            }
        }

        Add(lines, "Theme", Theme(saved.Theme), Theme(file.Theme));
        Add(lines, "Capture style", CaptureStyle(saved.OutgoingCaptureStyle), CaptureStyle(file.OutgoingCaptureStyle));
        Add(lines, "Open mic pause length", Seconds(saved.OpenMicPauseMilliseconds), Seconds(file.OpenMicPauseMilliseconds));
        Add(lines, "Open mic maximum utterance length", Seconds(saved.OpenMicMaximumMilliseconds), Seconds(file.OpenMicMaximumMilliseconds));
        // Named as the Outgoing view labels them.
        AddVolume(lines, "Translated voice", saved.OutgoingVoiceVolume, file.OutgoingVoiceVolume);
        AddVolume(lines, "Your mic in the call", saved.OutgoingOriginalVolume, file.OutgoingOriginalVolume);
        AddVolume(lines, "Hear the translation", saved.MonitorVolume, file.MonitorVolume);
        Add(lines, "Lag limit", LagLimit(saved.OutgoingLagLimitMilliseconds), LagLimit(file.OutgoingLagLimitMilliseconds));
        Add(lines, "Incoming pause length", Seconds(saved.IncomingPauseMilliseconds), Seconds(file.IncomingPauseMilliseconds));
        Add(lines, "Incoming maximum utterance length", Seconds(saved.IncomingMaximumMilliseconds), Seconds(file.IncomingMaximumMilliseconds));
        AddVolume(lines, "Incoming translated voice", saved.IncomingVoiceVolume, file.IncomingVoiceVolume);
        Add(lines, "Incoming lag limit", LagLimit(saved.IncomingLagLimitMilliseconds), LagLimit(file.IncomingLagLimitMilliseconds));
        Add(lines, "Listening", saved.Listening ? "On" : "Off", file.Listening ? "On" : "Off");
        Add(lines, "Mode sounds", ModeSounds(saved.ModeSoundsSilenced), ModeSounds(file.ModeSoundsSilenced));
        Add(lines, "Conversation memory length",
            saved.RecentConversationLength.ToString(CultureInfo.InvariantCulture), file.RecentConversationLength.ToString(CultureInfo.InvariantCulture));

        // Settings' own writer decides whether anything differs, so a difference no line above words is never said as nothing.
        if (lines.Count == 0 && !SettingsJson.Write(saved with { Version = file.Version }).AsSpan().SequenceEqual(SettingsJson.Write(file)))
        {
            lines.Add("Other saved details differ.");
        }

        return lines;
    }

    private static void AddProfiles(List<string> lines, SettingsDocument saved, SettingsDocument file)
    {
        foreach (var profile in saved.Profiles)
        {
            if (file.FindProfile(profile.Id) is not { } incoming)
            {
                lines.Add($"Profile “{profile.Name}” is deleted ({LanguagePair(profile)}).");
                continue;
            }

            var parts = new List<string>();
            if (incoming.Name != profile.Name)
            {
                parts.Add($"renamed “{incoming.Name}”");
            }

            if (incoming.UserLanguage != profile.UserLanguage || incoming.CallLanguage != profile.CallLanguage)
            {
                parts.Add($"languages {LanguagePair(profile)} → {LanguagePair(incoming)}");
            }

            if (incoming.Context != profile.Context)
            {
                parts.Add("its context replaced");
            }

            if (parts.Count > 0)
            {
                lines.Add($"Profile “{profile.Name}”: {string.Join("; ", parts)}.");
            }
        }

        foreach (var incoming in file.Profiles.Where(profile => saved.FindProfile(profile.Id) is null))
        {
            lines.Add($"Profile “{incoming.Name}” is added ({LanguagePair(incoming)}).");
        }

        // The Profiles view lists them in their saved order.
        var kept = saved.Profiles.Where(profile => file.FindProfile(profile.Id) is not null).Select(profile => profile.Id);
        var arriving = file.Profiles.Where(profile => saved.FindProfile(profile.Id) is not null).Select(profile => profile.Id);
        if (!kept.SequenceEqual(arriving))
        {
            lines.Add("The order of the profiles changes.");
        }
    }

    // By id: profiles may share a name, and the selection is what governs the next utterance (G16).
    private static void AddProfileSelection(
        List<string> lines, string label, string? savedId, Profile? savedProfile, string? fileId, Profile? fileProfile, string noneLabel)
    {
        if (savedId == fileId)
        {
            return;
        }

        var before = savedProfile is not null ? $"{savedProfile.Name} ({LanguagePair(savedProfile)})" : noneLabel;
        var after = fileProfile is not null ? $"{fileProfile.Name} ({LanguagePair(fileProfile)})" : noneLabel;
        lines.Add($"{label}: {before} → {(after == before ? $"another profile, {after}" : after)}");
    }

    private static void AddDevice(List<string> lines, string label, DeviceChoice? saved, DeviceChoice? file)
    {
        if (saved == file)
        {
            return;
        }

        var before = saved?.Name ?? None;
        var after = file?.Name ?? None;
        lines.Add($"{label}: {before} → {(after == before ? $"another device named {after}" : after)}");
    }

    // Two call apps sharing a display name at different paths (or with different version info) are still distinct choices.
    private static void AddCallApp(List<string> lines, CallAppChoice? saved, CallAppChoice? file)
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
                lines.Add($"Call app: {before} ({saved.Path}) → {after} ({file.Path})");
            }
            else if (saved is not null && file is not null)
            {
                lines.Add($"Call app: {before} ({CallAppDetails(saved)}) → {after} ({CallAppDetails(file)})");
            }
            else
            {
                lines.Add($"Call app: {before} → another program named {after}");
            }

            return;
        }

        lines.Add($"Call app: {before} → {after}");
    }

    private static string CallAppDetails(CallAppChoice callApp)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(callApp.CompanyName))
        {
            parts.Add(callApp.CompanyName.Trim());
        }

        parts.Add(callApp.Path);
        return string.Join(", ", parts);
    }

    // Two keys Windows names alike are still two keys: the hotkey acts on the file's.
    private static void AddHotkey(List<string> lines, string label, Hotkey? saved, Hotkey? file, Func<Hotkey, string> say)
    {
        if (saved == file)
        {
            return;
        }

        var (before, after) = (Say(saved, say), Say(file, say));
        lines.Add($"{label}: {before} → {(after == before ? $"another key also shown as {after}" : after)}");
    }

    // A difference finer than the views round to, or a volume above nothing that rounds to nothing, is said with the stored values in full.
    private static void AddVolume(List<string> lines, string label, double saved, double file)
    {
        if (saved == file)
        {
            return;
        }

        var (before, after) = (Percent(saved), Percent(file));
        lines.Add(before == after || (saved != 0 && before == Percent(0)) || (file != 0 && after == Percent(0))
            ? $"{label}: {(saved * 100).ToString("R", CultureInfo.InvariantCulture)} % → {(file * 100).ToString("R", CultureInfo.InvariantCulture)} %"
            : $"{label}: {before} → {after}");
    }

    private static void Add(List<string> lines, string label, string saved, string file)
    {
        if (!string.Equals(saved, file, StringComparison.Ordinal))
        {
            lines.Add($"{label}: {saved} → {file}");
        }
    }

    private static string LanguagePair(Profile profile) =>
        $"{WindowMessages.LanguageLabel(profile.UserLanguage)} → {WindowMessages.LanguageLabel(profile.CallLanguage)}";

    private static string Say(Hotkey? hotkey, Func<Hotkey, string> say) => hotkey is { } assigned ? say(assigned) : "Not assigned";

    private static string Theme(ThemeChoice theme) => theme switch
    {
        ThemeChoice.Light => "Light",
        ThemeChoice.Dark => "Dark",
        _ => "Match Windows",
    };

    private static string CaptureStyle(OutgoingCaptureStyle style) => style == OutgoingCaptureStyle.OpenMic ? "Open mic" : "Push-to-talk";

    private static string Seconds(int milliseconds) => (milliseconds / 1000.0).ToString("0.0## s", CultureInfo.InvariantCulture);

    // Two decimals of a percent, so two volumes the views would round alike still show as different.
    private static string Percent(double volume) => (volume * 100).ToString("0.## '%'", CultureInfo.InvariantCulture);

    private static string LagLimit(int? milliseconds) => milliseconds is { } limit ? Seconds(limit) : None;

    private static string ModeSounds(bool silenced) => silenced ? "Silenced" : "On";
}
