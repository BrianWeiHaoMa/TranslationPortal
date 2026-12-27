using System.Collections.Immutable;
using TranslationPortal.Audio;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>What the incoming direction lacks (G21), each told apart so the window can say what to do about it.</summary>
[Flags]
public enum IncomingLacks
{
    None = 0,

    /// <summary>No call app is chosen.</summary>
    CallAppNotChosen = 1,

    /// <summary>The chosen call app is not currently running.</summary>
    CallAppNotRunning = 2,

    /// <summary>The chosen call app started TranslationPortal and cannot be captured (G21).</summary>
    CallAppStartedTranslationPortal = 4,

    /// <summary>Process-loopback capture of the chosen call app could not open or was lost.</summary>
    CallAppCaptureFailed = 8,

    /// <summary>The chosen headphones are missing, or none are chosen.</summary>
    Headphones = 16,

    /// <summary>No profile governs the incoming direction.</summary>
    Profile = 32,

    /// <summary>The selected engine is not ready, or not there at all.</summary>
    EngineNotReady = 64,

    /// <summary>The selected engine does not offer both of the incoming profile's languages.</summary>
    EngineLanguage = 128,

    /// <summary>Windows cannot verify the chosen program's process tree.</summary>
    CallAppUnverified = 256,
}

/// <summary>
/// A switch the incoming direction could not make, or a loss that turned it off (G21): with <see cref="Refused"/>,
/// turning incoming on was refused; otherwise incoming went to off. It stays until the next incoming switch succeeds
/// or another replaces it.
/// </summary>
public sealed record IncomingSetback(bool Refused, IncomingLacks Lacked);

/// <summary>The chosen call app, its presence, the selectable running programs, and any failed relocation save.</summary>
public sealed record CallAppView(
    CallAppChoice? Choice,
    CallAppState? State,
    ImmutableArray<CallAppChoice> Options,
    string? RelocationSaveFailure,
    long RelocationFailureOccurrence = 0)
{
    public static readonly CallAppView Empty = new(null, null, [], null);
    internal ImmutableArray<CallAppChoice> Unverified { get; init; } = [];
    internal bool VerificationFailed { get; init; }
}

/// <summary>The saved incoming settings as the window shows them.</summary>
public sealed record IncomingSettingsView(
    double VoiceVolume,
    int PauseMilliseconds,
    int MaximumMilliseconds,
    int? LagLimitMilliseconds,
    bool Listening,
    VoiceSpeed VoiceSpeed)
{
    public static readonly IncomingSettingsView Default = new(
        1.0,
        SettingsRules.DefaultIncomingPauseMilliseconds,
        SettingsRules.DefaultIncomingMaximumMilliseconds,
        null,
        false,
        VoiceSpeed.Normal);
}

/// <summary>The incoming direction's view state: on/off, pending preparation, lacks, setback, call app, settings, detector failure, and listening state.</summary>
public sealed record IncomingView(
    bool On,
    bool Pending,
    IncomingLacks Lacks,
    IncomingSetback? Setback,
    CallAppView CallApp,
    IncomingSettingsView Settings,
    string? SpeechDetectionFailure,
    bool ListeningActive = false,
    bool ListeningPending = false,
    IncomingLacks ListeningLacks = IncomingLacks.None)
{
    internal long SetbackOccurrence { get; init; }
    internal bool CaptureFailureRecovered { get; init; }

    public static readonly IncomingView Empty = new(
        false,
        false,
        IncomingLacks.None,
        null,
        CallAppView.Empty,
        IncomingSettingsView.Default,
        null);
}
