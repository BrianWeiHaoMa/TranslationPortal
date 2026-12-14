using System.Collections.Immutable;
using TranslationPortal.Engines;

namespace TranslationPortal.Settings;

/// <summary>One engine's voice slot: the voice chosen for one language.</summary>
public readonly record struct VoiceSlot(EngineName Engine, Language Language);

/// <summary>
/// Everything saved in <c>settings.json</c>, as typed values. Immutable: Settings hands each saved document whole.
/// </summary>
public sealed record SettingsDocument
{
    /// <summary>The version of the build that wrote this document.</summary>
    public required Version Version { get; init; }

    public required ImmutableList<Profile> Profiles { get; init; }

    /// <summary>The profile governing both directions, or the outgoing one alone; null when none is selected.</summary>
    public required string? SelectedProfileId { get; init; }

    /// <summary>An optional second profile governing only the incoming direction; null when the selected profile governs both (G16).</summary>
    public string? IncomingProfileId { get; init; }

    /// <summary>The assigned hotkeys; an action absent here is unassigned.</summary>
    public required ImmutableDictionary<HotkeyAction, Hotkey> Hotkeys { get; init; }

    public required DeviceChoice? Microphone { get; init; }

    /// <summary>The playback endpoint chosen as the headphones; null when none is.</summary>
    public required DeviceChoice? Headphones { get; init; }

    /// <summary>The chosen call app for the incoming direction and listening; null when none is chosen (G13, P2).</summary>
    public CallAppChoice? CallApp { get; init; }

    public required EngineName Engine { get; init; }

    /// <summary>The voice chosen per engine and language, by the name its engine gives it; absent means the engine's default.</summary>
    public required ImmutableDictionary<VoiceSlot, string> Voices { get; init; }

    public OutgoingCaptureStyle OutgoingCaptureStyle { get; init; } = OutgoingCaptureStyle.PushToTalk;

    public int OpenMicPauseMilliseconds { get; init; } = SettingsRules.DefaultOpenMicPauseMilliseconds;

    public int OpenMicMaximumMilliseconds { get; init; } = SettingsRules.DefaultOpenMicMaximumMilliseconds;

    /// <summary>How readily open mic hears the user's speech (G9); normal until the user changes it.</summary>
    public OpenMicSensitivity OpenMicSensitivity { get; init; } = OpenMicSensitivity.Normal;

    /// <summary>From <see cref="SettingsRules.MinOutgoingVoiceVolume"/> to 1 (full); never silent (G7).</summary>
    public required double OutgoingVoiceVolume { get; init; }

    /// <summary>From 0 (silent) to 1 (full); silent until the user changes it (G26).</summary>
    public required double OutgoingOriginalVolume { get; init; }

    /// <summary>How fast outgoing utterances and tests are voiced; normal until the user changes it (G7, G29).</summary>
    public VoiceSpeed OutgoingVoiceSpeed { get; init; } = VoiceSpeed.Normal;

    /// <summary>Silences the five mode sounds and the cancel's (G30); off until the user chooses it.</summary>
    public bool ModeSoundsSilenced { get; init; }

    /// <summary>Silences every sound G30 and G19 name, whatever the three group choices say (G30); off until the user chooses it.</summary>
    public bool SoundEffectsSilenced { get; init; }

    /// <summary>Silences the push-to-talk press's sound outside translating (G30); off until the user chooses it.</summary>
    public bool PressSoundSilenced { get; init; }

    /// <summary>Silences the warning and the failure sound (G30, G19); off until the user chooses it.</summary>
    public bool WarningSoundsSilenced { get; init; }

    /// <summary>
    /// How loud every sound G30 and G19 name plays, from <see cref="SettingsRules.MinCueVolume"/> to
    /// <see cref="SettingsRules.MaxCueVolume"/>; never silent (G30).
    /// </summary>
    public double CueVolume { get; init; } = SettingsRules.DefaultCueVolume;

    /// <summary>Whether two short taps of the push-to-talk hotkey cancel (G12); on until the user turns it off.</summary>
    public bool PushToTalkTapsCancel { get; init; } = true;

    /// <summary>From 0 (silent) to 1 (full), independent of the outgoing voice volume (G28).</summary>
    public double MonitorVolume { get; init; }

    public int RecentConversationLength { get; init; } = SettingsRules.DefaultRecentConversationLength;

    /// <summary>
    /// How long after its end an outgoing utterance may start being voiced, from
    /// <see cref="SettingsRules.MinOutgoingLagLimitMilliseconds"/> to <see cref="SettingsRules.MaxOutgoingLagLimitMilliseconds"/>;
    /// null is none, where it starts until the user sets one (G27).
    /// </summary>
    public int? OutgoingLagLimitMilliseconds { get; init; }

    /// <summary>From <see cref="SettingsRules.MinIncomingVoiceVolume"/> to 1 (full); never silent (G13).</summary>
    public double IncomingVoiceVolume { get; init; } = 1.0;

    /// <summary>How fast incoming utterances are voiced; normal until the user changes it (G13).</summary>
    public VoiceSpeed IncomingVoiceSpeed { get; init; } = VoiceSpeed.Normal;

    public int IncomingPauseMilliseconds { get; init; } = SettingsRules.DefaultIncomingPauseMilliseconds;

    public int IncomingMaximumMilliseconds { get; init; } = SettingsRules.DefaultIncomingMaximumMilliseconds;

    /// <summary>
    /// How long after its end an incoming utterance may start being voiced, from
    /// <see cref="SettingsRules.MinIncomingLagLimitMilliseconds"/> to <see cref="SettingsRules.MaxIncomingLagLimitMilliseconds"/>;
    /// null is none, where it starts until the user sets one (G15).
    /// </summary>
    public int? IncomingLagLimitMilliseconds { get; init; }

    /// <summary>Whether listening recognizes call-app speech while the incoming direction is off (G25).</summary>
    public bool Listening { get; init; }

    /// <summary>The theme the user chose; matching Windows until they choose light or dark (G32).</summary>
    public ThemeChoice Theme { get; init; } = ThemeChoice.MatchWindows;

    /// <summary>How large the interface is drawn; the standard size until the user chooses another.</summary>
    public TextSize TextSize { get; init; } = TextSize.Standard;

    /// <summary>Whether the user's own close of the window hides it to the notification area instead of quitting; off until they turn it on.</summary>
    public bool CloseToTray { get; init; }

    public Profile? SelectedProfile => SelectedProfileId is null ? null : FindProfile(SelectedProfileId);

    /// <summary>The profile <see cref="SeparateIncomingProfileId"/> names, or null.</summary>
    public Profile? IncomingProfile => SeparateIncomingProfileId is { } id ? FindProfile(id) : null;

    /// <summary>
    /// The incoming direction's own profile, or null when one profile governs both (G16). An incoming profile equal to the
    /// selected one, as an earlier build or an imported file may hold, is no separate profile; the document is read, never rewritten.
    /// </summary>
    public string? SeparateIncomingProfileId => IncomingProfileId == SelectedProfileId ? null : IncomingProfileId;

    /// <summary>The profile ID effectively governing <paramref name="direction"/>: <see cref="SeparateIncomingProfileId"/> falls back to <see cref="SelectedProfileId"/> (G16).</summary>
    public string? GoverningProfileId(Direction direction) =>
        direction == Direction.Incoming ? SeparateIncomingProfileId ?? SelectedProfileId : SelectedProfileId;

    /// <summary>The profile effectively governing <paramref name="direction"/>, or null when none does (G16).</summary>
    public Profile? GoverningProfile(Direction direction) =>
        GoverningProfileId(direction) is { } id ? FindProfile(id) : null;

    public Profile? FindProfile(string id) => Profiles.FirstOrDefault(profile => profile.Id == id);

    public Hotkey? HotkeyFor(HotkeyAction action) => Hotkeys.TryGetValue(action, out var hotkey) ? hotkey : null;

    public string? VoiceFor(EngineName engine, Language language) =>
        Voices.TryGetValue(new VoiceSlot(engine, language), out var voice) ? voice : null;

    /// <summary>F8 for push-to-talk and F9 for pass-through, until the user assigns others.</summary>
    public static readonly Hotkey DefaultPushToTalk = Hotkey.FromScanCode(0x42, false, HotkeyModifiers.None);

    public static readonly Hotkey DefaultPassThrough = Hotkey.FromScanCode(0x43, false, HotkeyModifiers.None);

    public static SettingsDocument Defaults(Version buildVersion) => new()
    {
        Version = buildVersion,
        Profiles = [],
        SelectedProfileId = null,
        Hotkeys = ImmutableDictionary<HotkeyAction, Hotkey>.Empty
            .Add(HotkeyAction.PushToTalk, DefaultPushToTalk)
            .Add(HotkeyAction.PassThrough, DefaultPassThrough),
        Microphone = null,
        Headphones = null,
        Engine = EngineName.Local,
        Voices = ImmutableDictionary<VoiceSlot, string>.Empty,
        OutgoingVoiceVolume = 1.0,
        OutgoingOriginalVolume = 0.0,
    };
}
