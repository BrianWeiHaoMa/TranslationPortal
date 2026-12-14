using System.Collections.Immutable;
using System.Text.Json;
using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

/// <summary>
/// The shape of <c>settings.json</c>. A field absent from a file reads as its default, so a document an older build
/// wrote still reads; a field of the wrong kind makes the whole file unreadable.
/// </summary>
internal static class SettingsJson
{
    private static readonly (HotkeyAction Action, string Name)[] HotkeyNames =
    [
        (HotkeyAction.PushToTalk, "pushToTalk"),
        (HotkeyAction.PassThrough, "passThrough"),
        (HotkeyAction.Off, "off"),
        (HotkeyAction.Cancel, "cancel"),
        (HotkeyAction.Incoming, "incoming"),
        (HotkeyAction.ClearConversation, "clearConversation"),
        (HotkeyAction.Replay, "replay"),
    ];

    private static readonly (HotkeyModifiers Modifier, string Name)[] ModifierNames =
    [
        (HotkeyModifiers.Ctrl, "ctrl"),
        (HotkeyModifiers.Alt, "alt"),
        (HotkeyModifiers.Shift, "shift"),
        (HotkeyModifiers.Win, "win"),
    ];

    // A hotkey's mouse button, stored in place of a key's codes.
    private static readonly (MouseButton Button, string Name)[] ButtonNames =
    [
        (MouseButton.Middle, "middle"),
        (MouseButton.X1, "x1"),
        (MouseButton.X2, "x2"),
    ];

    private const string WindowsDefaultSuffix = "WindowsDefault";

    public static byte[] Write(SettingsDocument document)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("version", document.Version.ToString());

            json.WriteStartArray("profiles");
            foreach (var profile in document.Profiles)
            {
                json.WriteStartObject();
                json.WriteString("id", profile.Id);
                json.WriteString("name", profile.Name);
                json.WriteString("userLanguage", profile.UserLanguage.Name());
                json.WriteString("callLanguage", profile.CallLanguage.Name());
                json.WriteString("context", profile.Context);
                json.WriteString("voiceStyle", profile.VoiceStyle);
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteString("selectedProfile", document.SelectedProfileId);
            json.WriteString("incomingProfile", document.IncomingProfileId);

            json.WriteStartObject("hotkeys");
            foreach (var (action, name) in HotkeyNames)
            {
                json.WritePropertyName(name);
                WriteHotkey(json, document.HotkeyFor(action));
            }

            json.WriteEndObject();

            WriteDevice(json, "microphone", document.Microphone);
            WriteDevice(json, "headphones", document.Headphones);
            json.WritePropertyName("callApp");
            WriteCallApp(json, document.CallApp);

            json.WriteString("engine", document.Engine.Name());

            json.WriteStartObject("voices");
            foreach (var engine in Enum.GetValues<EngineName>())
            {
                json.WriteStartObject(engine.Name());
                foreach (var language in Enum.GetValues<Language>())
                {
                    if (document.VoiceFor(engine, language) is { } voice)
                    {
                        json.WriteString(language.Name(), voice);
                    }
                }

                json.WriteEndObject();
            }

            json.WriteEndObject();
            json.WriteString("outgoingCaptureStyle", document.OutgoingCaptureStyle.Name());
            json.WriteNumber("openMicPauseMilliseconds", document.OpenMicPauseMilliseconds);
            json.WriteNumber("openMicMaximumMilliseconds", document.OpenMicMaximumMilliseconds);
            json.WriteString("openMicSensitivity", document.OpenMicSensitivity.StoredName());
            json.WriteNumber("outgoingVoiceVolume", document.OutgoingVoiceVolume);
            json.WriteNumber("outgoingOriginalVolume", document.OutgoingOriginalVolume);
            json.WriteString("outgoingVoiceSpeed", document.OutgoingVoiceSpeed.StoredName());
            json.WriteBoolean("modeSoundsSilenced", document.ModeSoundsSilenced);
            json.WriteBoolean("soundEffectsSilenced", document.SoundEffectsSilenced);
            json.WriteBoolean("pressSoundSilenced", document.PressSoundSilenced);
            json.WriteBoolean("warningSoundsSilenced", document.WarningSoundsSilenced);
            json.WriteNumber("cueVolume", document.CueVolume);
            json.WriteBoolean("pushToTalkTapsCancel", document.PushToTalkTapsCancel);
            json.WriteNumber("monitorVolume", document.MonitorVolume);
            json.WriteNumber("recentConversationLength", document.RecentConversationLength);
            json.WritePropertyName("outgoingLagLimitMilliseconds");
            WriteNullableInt(json, document.OutgoingLagLimitMilliseconds);
            json.WriteNumber("incomingVoiceVolume", document.IncomingVoiceVolume);
            json.WriteString("incomingVoiceSpeed", document.IncomingVoiceSpeed.StoredName());
            json.WriteNumber("incomingPauseMilliseconds", document.IncomingPauseMilliseconds);
            json.WriteNumber("incomingMaximumMilliseconds", document.IncomingMaximumMilliseconds);
            json.WritePropertyName("incomingLagLimitMilliseconds");
            WriteNullableInt(json, document.IncomingLagLimitMilliseconds);
            json.WriteBoolean("listening", document.Listening);

            json.WriteString("theme", document.Theme.Name());
            json.WriteNumber("textSize", document.TextSize.Percent());
            json.WriteBoolean("closeToTray", document.CloseToTray);
            json.WriteEndObject();
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Reads only the version of the build that wrote the document, so a later build's document can be judged before
    /// anything else of it is read; throws <see cref="SettingsUnreadableException"/> when there is none to read.
    /// </summary>
    public static Version ReadVersion(byte[] bytes)
    {
        try
        {
            using var parsed = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            return Version.Parse(RequiredString(Expect(parsed.RootElement, JsonValueKind.Object), "version"));
        }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException or OverflowException or InvalidOperationException)
        {
            throw new SettingsUnreadableException("The document carries no version this build can read.", e);
        }
    }

    /// <summary>Reads a whole document, or throws <see cref="SettingsUnreadableException"/>. Rules are not checked here.</summary>
    public static SettingsDocument Read(byte[] bytes, SettingsDocument defaults)
    {
        try
        {
            using var parsed = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = Expect(parsed.RootElement, JsonValueKind.Object);
            return new SettingsDocument
            {
                Version = Version.Parse(RequiredString(root, "version")),
                Profiles = Optional(root, "profiles") is { } profiles ? ReadProfiles(profiles) : defaults.Profiles,
                SelectedProfileId = Optional(root, "selectedProfile") is { } selected ? NullableString(selected) : defaults.SelectedProfileId,
                IncomingProfileId = Optional(root, "incomingProfile") is { } incomingProfile ? NullableString(incomingProfile) : defaults.IncomingProfileId,
                Hotkeys = Optional(root, "hotkeys") is { } hotkeys ? ReadHotkeys(hotkeys, defaults) : defaults.Hotkeys,
                Microphone = ReadDevice(root, "microphone", defaults.Microphone),
                Headphones = ReadDevice(root, "headphones", defaults.Headphones),
                CallApp = Optional(root, "callApp") is { } callApp ? ReadCallApp(callApp) : defaults.CallApp,
                Engine = Optional(root, "engine") is { } engine ? ParseEngine(engine) : defaults.Engine,
                Voices = Optional(root, "voices") is { } voices ? ReadVoices(voices) : defaults.Voices,
                OutgoingCaptureStyle = Optional(root, "outgoingCaptureStyle") is { } captureStyle
                    ? ParseOutgoingCaptureStyle(captureStyle)
                    : defaults.OutgoingCaptureStyle,
                OpenMicPauseMilliseconds = Optional(root, "openMicPauseMilliseconds") is { } pause
                    ? Expect(pause, JsonValueKind.Number).GetInt32()
                    : defaults.OpenMicPauseMilliseconds,
                OpenMicMaximumMilliseconds = Optional(root, "openMicMaximumMilliseconds") is { } maximum
                    ? Expect(maximum, JsonValueKind.Number).GetInt32()
                    : defaults.OpenMicMaximumMilliseconds,
                OpenMicSensitivity = Optional(root, "openMicSensitivity") is { } sensitivity ? OpenMicSensitivities.Read(Expect(sensitivity, JsonValueKind.String).GetString()) : defaults.OpenMicSensitivity,
                OutgoingVoiceVolume = Optional(root, "outgoingVoiceVolume") is { } voiceVolume
                    ? Expect(voiceVolume, JsonValueKind.Number).GetDouble()
                    : defaults.OutgoingVoiceVolume,
                OutgoingOriginalVolume = Optional(root, "outgoingOriginalVolume") is { } originalVolume
                    ? Expect(originalVolume, JsonValueKind.Number).GetDouble()
                    : defaults.OutgoingOriginalVolume,
                OutgoingVoiceSpeed = Optional(root, "outgoingVoiceSpeed") is { } outgoingSpeed ? ParseVoiceSpeed(outgoingSpeed) : defaults.OutgoingVoiceSpeed,
                ModeSoundsSilenced = Optional(root, "modeSoundsSilenced")?.GetBoolean() ?? defaults.ModeSoundsSilenced,
                SoundEffectsSilenced = Optional(root, "soundEffectsSilenced")?.GetBoolean() ?? defaults.SoundEffectsSilenced,
                PressSoundSilenced = Optional(root, "pressSoundSilenced")?.GetBoolean() ?? defaults.PressSoundSilenced,
                WarningSoundsSilenced = Optional(root, "warningSoundsSilenced")?.GetBoolean() ?? defaults.WarningSoundsSilenced,
                CueVolume = Optional(root, "cueVolume") is { } cueVolume
                    ? Expect(cueVolume, JsonValueKind.Number).GetDouble()
                    : defaults.CueVolume,
                PushToTalkTapsCancel = Optional(root, "pushToTalkTapsCancel")?.GetBoolean() ?? defaults.PushToTalkTapsCancel,
                MonitorVolume = Optional(root, "monitorVolume") is { } monitorVolume
                    ? Expect(monitorVolume, JsonValueKind.Number).GetDouble()
                    : defaults.MonitorVolume,
                RecentConversationLength = Optional(root, "recentConversationLength") is { } conversationLength
                    ? Expect(conversationLength, JsonValueKind.Number).GetInt32()
                    : defaults.RecentConversationLength,
                OutgoingLagLimitMilliseconds = Optional(root, "outgoingLagLimitMilliseconds") is { } lagLimit
                    ? NullableInt(lagLimit)
                    : defaults.OutgoingLagLimitMilliseconds,
                IncomingVoiceVolume = Optional(root, "incomingVoiceVolume") is { } incomingVoiceVolume
                    ? Expect(incomingVoiceVolume, JsonValueKind.Number).GetDouble()
                    : defaults.IncomingVoiceVolume,
                IncomingVoiceSpeed = Optional(root, "incomingVoiceSpeed") is { } incomingSpeed ? ParseVoiceSpeed(incomingSpeed) : defaults.IncomingVoiceSpeed,
                IncomingPauseMilliseconds = Optional(root, "incomingPauseMilliseconds") is { } incomingPause
                    ? Expect(incomingPause, JsonValueKind.Number).GetInt32()
                    : defaults.IncomingPauseMilliseconds,
                IncomingMaximumMilliseconds = Optional(root, "incomingMaximumMilliseconds") is { } incomingMaximum
                    ? Expect(incomingMaximum, JsonValueKind.Number).GetInt32()
                    : defaults.IncomingMaximumMilliseconds,
                IncomingLagLimitMilliseconds = Optional(root, "incomingLagLimitMilliseconds") is { } incomingLagLimit
                    ? NullableInt(incomingLagLimit)
                    : defaults.IncomingLagLimitMilliseconds,
                Listening = Optional(root, "listening")?.GetBoolean() ?? defaults.Listening,
                Theme = Optional(root, "theme") is { } theme ? ParseTheme(theme) : defaults.Theme,
                TextSize = Optional(root, "textSize") is { } textSize ? ParseTextSize(textSize) : defaults.TextSize,
                CloseToTray = Optional(root, "closeToTray")?.GetBoolean() ?? defaults.CloseToTray,
            };
        }
        catch (Exception e) when (e is JsonException or FormatException or ArgumentException or OverflowException or InvalidOperationException)
        {
            throw new SettingsUnreadableException("settings.json is not a document this build can read.", e);
        }
    }

    private static void WriteHotkey(Utf8JsonWriter json, Hotkey? assigned)
    {
        if (assigned is not { } hotkey)
        {
            json.WriteNullValue();
            return;
        }

        json.WriteStartObject();
        if (hotkey.IsButton)
        {
            json.WriteString("button", ButtonNames.First(entry => entry.Button == hotkey.Button).Name);
        }
        else if (hotkey.HasScanCode)
        {
            json.WriteNumber("scanCode", hotkey.ScanCode);
            json.WriteBoolean("extended", hotkey.Extended);
        }
        else
        {
            json.WriteNumber("virtualKey", hotkey.VirtualKey);
        }

        json.WriteStartArray("modifiers");
        foreach (var (modifier, name) in ModifierNames)
        {
            if (hotkey.Modifiers.HasFlag(modifier))
            {
                json.WriteStringValue(name);
            }
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static ImmutableList<Profile> ReadProfiles(JsonElement element) =>
        Expect(element, JsonValueKind.Array).EnumerateArray().Select(item =>
        {
            Expect(item, JsonValueKind.Object);
            // Absent from files written before profiles held a voice style (G23, G31).
            var style = Optional(item, "voiceStyle") is { } value ? SettingsRules.TrimVoiceStyle(Expect(value, JsonValueKind.String).GetString()!) : "";
            return new Profile(
                RequiredString(item, "id"),
                RequiredString(item, "name"),
                ParseLanguage(Required(item, "userLanguage")),
                ParseLanguage(Required(item, "callLanguage")),
                RequiredString(item, "context"),
                style);
        }).ToImmutableList();

    private static ImmutableDictionary<HotkeyAction, Hotkey> ReadHotkeys(JsonElement element, SettingsDocument defaults)
    {
        Expect(element, JsonValueKind.Object);
        var hotkeys = ImmutableDictionary.CreateBuilder<HotkeyAction, Hotkey>();
        foreach (var (action, name) in HotkeyNames)
        {
            if (Optional(element, name) is not { } value)
            {
                if (defaults.HotkeyFor(action) is { } fallback)
                {
                    hotkeys.Add(action, fallback);
                }
            }
            else if (value.ValueKind != JsonValueKind.Null)
            {
                hotkeys.Add(action, ReadHotkey(value));
            }
        }

        return hotkeys.ToImmutable();
    }

    private static Hotkey ReadHotkey(JsonElement element)
    {
        Expect(element, JsonValueKind.Object);
        var modifiers = HotkeyModifiers.None;
        foreach (var item in Expect(Required(element, "modifiers"), JsonValueKind.Array).EnumerateArray())
        {
            var name = Expect(item, JsonValueKind.String).GetString();
            var match = ModifierNames.FirstOrDefault(entry => entry.Name == name);
            if (match.Name is null)
            {
                throw new FormatException("Not a modifier.");
            }

            modifiers |= match.Modifier;
        }

        if (Optional(element, "button") is { } button)
        {
            // A button is no key: a hotkey naming both is one this build cannot read, not one to guess at (G31).
            if (Optional(element, "scanCode") is not null || Optional(element, "virtualKey") is not null)
            {
                throw new FormatException("A hotkey names a key and a button.");
            }

            var name = Expect(button, JsonValueKind.String).GetString();
            var known = ButtonNames.FirstOrDefault(entry => entry.Name == name);
            return known.Name is null ? throw new FormatException("Not a button.") : Hotkey.FromButton(known.Button, modifiers);
        }

        if (Optional(element, "scanCode") is { } scanCode)
        {
            var extended = Required(element, "extended").GetBoolean();
            return Hotkey.FromScanCode(Expect(scanCode, JsonValueKind.Number).GetInt32(), extended, modifiers);
        }

        return Hotkey.FromVirtualKey(Expect(Required(element, "virtualKey"), JsonValueKind.Number).GetInt32(), modifiers);
    }

    // Windows' default is stored as a flag beside a null device, with no identifier or name (the G23, G31 entry); an
    // earlier build's file has no flag and reads as it always did.
    private static void WriteDevice(Utf8JsonWriter json, string name, DeviceChoice? device)
    {
        json.WritePropertyName(name);
        if (device is null || device.FollowsWindowsDefault)
        {
            json.WriteNullValue();
        }
        else
        {
            json.WriteStartObject();
            json.WriteString("id", device.Id);
            json.WriteString("name", device.Name);
            json.WriteEndObject();
        }

        if (device is { FollowsWindowsDefault: true })
        {
            json.WriteBoolean(name + WindowsDefaultSuffix, true);
        }
    }

    private static DeviceChoice? ReadDevice(JsonElement root, string name, DeviceChoice? absent)
    {
        var device = Optional(root, name);
        var followsDefault = Optional(root, name + WindowsDefaultSuffix)?.GetBoolean() ?? false;
        if (followsDefault)
        {
            // One slot cannot hold a device and Windows' default at once.
            return device is null || device.Value.ValueKind == JsonValueKind.Null
                ? DeviceChoice.WindowsDefault
                : throw new FormatException($"{name} names a device and Windows' default.");
        }

        if (device is not { } element)
        {
            return absent;
        }

        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        Expect(element, JsonValueKind.Object);
        return new DeviceChoice(RequiredString(element, "id"), RequiredString(element, "name"));
    }

    private static void WriteCallApp(Utf8JsonWriter json, CallAppChoice? callApp)
    {
        if (callApp is null)
        {
            json.WriteNullValue();
            return;
        }

        json.WriteStartObject();
        json.WriteString("path", callApp.Path);
        json.WriteString("productName", callApp.ProductName);
        json.WriteString("companyName", callApp.CompanyName);
        json.WriteEndObject();
    }

    private static CallAppChoice? ReadCallApp(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        Expect(element, JsonValueKind.Object);
        return new CallAppChoice(
            RequiredString(element, "path"),
            RequiredString(element, "productName"),
            RequiredString(element, "companyName"));
    }

    private static void WriteNullableInt(Utf8JsonWriter json, int? value)
    {
        if (value is { } number)
        {
            json.WriteNumberValue(number);
        }
        else
        {
            json.WriteNullValue();
        }
    }

    private static ImmutableDictionary<VoiceSlot, string> ReadVoices(JsonElement element)
    {
        Expect(element, JsonValueKind.Object);
        var voices = ImmutableDictionary.CreateBuilder<VoiceSlot, string>();
        foreach (var engineEntry in element.EnumerateObject())
        {
            if (!EngineNames.TryParse(engineEntry.Name, out var engine))
            {
                throw new FormatException("Not an engine.");
            }

            foreach (var languageEntry in Expect(engineEntry.Value, JsonValueKind.Object).EnumerateObject())
            {
                if (!LanguageNames.TryParse(languageEntry.Name, out var language))
                {
                    throw new FormatException("Not a language.");
                }

                voices.Add(new VoiceSlot(engine, language), Expect(languageEntry.Value, JsonValueKind.String).GetString()!);
            }
        }

        return voices.ToImmutable();
    }

    private static Language ParseLanguage(JsonElement element) =>
        LanguageNames.TryParse(Expect(element, JsonValueKind.String).GetString(), out var language)
            ? language
            : throw new FormatException("Not a language.");

    private static EngineName ParseEngine(JsonElement element) =>
        EngineNames.TryParse(Expect(element, JsonValueKind.String).GetString(), out var engine)
            ? engine
            : throw new FormatException("Not an engine.");

    private static OutgoingCaptureStyle ParseOutgoingCaptureStyle(JsonElement element) =>
        OutgoingCaptureStyleNames.TryParse(Expect(element, JsonValueKind.String).GetString(), out var style)
            ? style
            : throw new FormatException("Not an outgoing capture style.");

    private static ThemeChoice ParseTheme(JsonElement element) =>
        ThemeChoiceNames.TryParse(Expect(element, JsonValueKind.String).GetString(), out var theme)
            ? theme
            : throw new FormatException("Not a theme.");

    private static VoiceSpeed ParseVoiceSpeed(JsonElement element) =>
        VoiceSpeeds.TryParse(Expect(element, JsonValueKind.String).GetString(), out var speed) ? speed : throw new FormatException("Not a voice speed.");

    private static TextSize ParseTextSize(JsonElement element) =>
        Expect(element, JsonValueKind.Number).TryGetInt32(out var percent) && TextSizes.TryParse(percent, out var size)
            ? size
            : throw new FormatException("Not a text size.");

    private static string? NullableString(JsonElement element) =>
        element.ValueKind == JsonValueKind.Null ? null : Expect(element, JsonValueKind.String).GetString();

    private static int? NullableInt(JsonElement element) =>
        element.ValueKind == JsonValueKind.Null ? null : Expect(element, JsonValueKind.Number).GetInt32();

    private static string RequiredString(JsonElement element, string name) =>
        Expect(Required(element, name), JsonValueKind.String).GetString()!;

    private static JsonElement Required(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value : throw new FormatException($"Missing \"{name}\".");

    private static JsonElement? Optional(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value : null;

    private static JsonElement Expect(JsonElement element, JsonValueKind kind) =>
        element.ValueKind == kind ? element : throw new FormatException($"Expected {kind}, found {element.ValueKind}.");
}
