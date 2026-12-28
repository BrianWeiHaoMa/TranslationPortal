using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Directions;

/// <summary>The outgoing direction's mode (G6). Each run starts in off.</summary>
public enum OutgoingMode
{
    Off,
    PassThrough,
    Translating,
}

/// <summary>What the outgoing direction lacks (G21), each told apart so the window can say what to do about it.</summary>
[Flags]
public enum OutgoingLacks
{
    None = 0,

    /// <summary>The chosen microphone is not reported present, or none is chosen.</summary>
    Microphone = 1,

    /// <summary>The virtual microphone is not reported present.</summary>
    VirtualMicrophone = 2,

    /// <summary>No profile governs the outgoing direction.</summary>
    Profile = 4,

    /// <summary>The selected engine is not ready, or not there at all.</summary>
    EngineNotReady = 8,

    /// <summary>The selected engine does not offer one of the profile's languages.</summary>
    EngineLanguage = 16,

    /// <summary>The chosen headphones are missing, or none are chosen.</summary>
    Headphones = 32,
}

/// <summary>
/// A switch the outgoing direction could not make, or a mode it was sent out of (G21): with <see cref="Refused"/>, a
/// switch into <see cref="Mode"/> was refused; otherwise <see cref="Mode"/> went to off. Either way it lacked
/// <see cref="Lacked"/>. It stays in the view until the user's next switch succeeds or another replaces it.
/// </summary>
public sealed record OutgoingSetback(OutgoingMode Mode, bool Refused, OutgoingLacks Lacked);

/// <summary>A headphone test was refused or interrupted, with the prerequisites involved.</summary>
public sealed record HeadphoneTestSetback(bool Refused, OutgoingLacks Lacked)
{
    internal HeadphoneOutput? LostOutput { get; init; }

    /// <summary>Whether it was Match my volume's one-sentence test, which only its own panel may start again (G29).</summary>
    internal bool Matching { get; init; }
}

/// <summary>The spoken test's current activity, prerequisites, and latest setback.</summary>
public sealed record HeadphoneTestView(bool Active, bool AwaitingHold, OutgoingLacks Lacks, HeadphoneTestSetback? Setback)
{
    internal bool ReleaseHoldFirst { get; init; }
    internal bool AwaitingSpeech { get; init; }
    internal bool SetbackOutputStillReported { get; init; }
    internal bool SetbackOutputChanged { get; init; }
    internal long SetbackOccurrence { get; init; }
    internal OutgoingLacks SetbackLacks => SetbackOutputStillReported ? Lacks | OutgoingLacks.Headphones : Lacks;
}

/// <summary>
/// The virtual microphone as the window shows it (G20, P1): whether it is present; whether Windows lists VB-CABLE at
/// all; the name Windows gives VB-CABLE's recording endpoint, as call apps list it, while Windows lists it; and the
/// programs recording from it now, by name, empty when none does, null while that is unknown.
/// </summary>
public sealed record VirtualMicrophoneView(bool Present, bool CableListed, string? Name, IReadOnlyList<string>? RecordingPrograms = null);

/// <summary>
/// Directions' whole view state as the window is sent it: the outgoing mode; what pass-through and translating each lack
/// now; the latest setback; which engine is selected and whether it is local or cloud (G1); whether, translating, the
/// call hears the user's own voice beside the translations, between holds too (G26); the device options and saved
/// choices, even when missing (the G23, G31 entry); the virtual microphone; and which microphone meters are in use.
/// The saved engine can differ from the effective one during preparation.
/// </summary>
public sealed record DirectionsView(
    OutgoingMode Mode,
    OutgoingLacks PassThroughLacks,
    OutgoingLacks TranslatingLacks,
    OutgoingSetback? Setback,
    EngineName Engine,
    bool EngineIsLocal,
    EngineName SavedEngine,
    bool TranslatingCarriesOwnVoice,
    HeadphoneTestView HeadphoneTest,
    AudioDeviceView Microphone,
    AudioDeviceView Headphones,
    VirtualMicrophoneView VirtualMicrophone,
    MicrophoneMeterView MicrophoneMeter)
{
    internal ProfilesView Profiles { get; init; } = new([], null, null, null, []);
    internal string? SpeechDetectionFailure { get; init; }

    /// <summary>A cancel handled now would stop, discard, end, or retry something (G12); the page enables its control by it.</summary>
    internal bool CancelCanAct { get; init; }

    /// <summary>A typed line would be spoken now: translating, or a headphone test that is ready (G7, G29).</summary>
    internal bool CanSayText { get; init; }

    internal VolumeMatchView VolumeMatch { get; init; } = new();

    /// <summary>The newest outgoing utterance had no words, and no outgoing utterance has begun since (G19).</summary>
    internal bool NoSpeechHeard { get; init; }
    internal OutgoingSettingsView? OutgoingSettings { get; init; }
    internal RecentConversationView RecentConversation { get; init; } = new(SettingsRules.DefaultRecentConversationLength, 0, ConversationCapEviction.None, false);
    internal VoicesView Voices { get; init; } = new(EngineName.Local, [], null, null);
    public IncomingView Incoming { get; init; } = IncomingView.Empty;
    internal long SetbackOccurrence { get; init; }

    /// <summary>The local models are loading: the local engine's selection, or a route on it, is being prepared (G5).</summary>
    internal bool LocalModelsPreparing { get; init; }

    /// <summary>A switch into a speech route waits for its engine's preparation, which can still refuse it (G5, G21).</summary>
    internal bool RoutePreparing { get; init; }

    /// <summary>A switch into translating is waiting on engine preparation (G5, G21).</summary>
    internal bool TranslatingPending { get; init; }

    /// <summary>What the open mic timing meter on Settings → Outgoing can show, and the visit whose Test timing runs.</summary>
    public OpenMicPreviewView OpenMicPreview { get; init; } = new(OpenMicPreviewState.NoMicrophone, null, null);

    internal OutgoingLacks LacksFor(OutgoingMode target) => target switch
    {
        OutgoingMode.PassThrough => PassThroughLacks,
        OutgoingMode.Translating => TranslatingLacks,
        _ => OutgoingLacks.None,
    };
}

internal sealed record OutgoingSettingsView(
    OutgoingCaptureStyle CaptureStyle,
    OutgoingCaptureStyle EffectiveCaptureStyle,
    int PauseMilliseconds,
    int MaximumMilliseconds,
    double VoiceVolume,
    double OriginalVolume,
    double MonitorVolume,
    int? LagLimitMilliseconds,
    VoiceSpeed VoiceSpeed,
    OpenMicSensitivity Sensitivity);

/// <summary>What Directions hands the window. Called on Directions' thread; it queues and never blocks.</summary>
public interface IDirectionsListener
{
    /// <summary>The view state changed; this is all of it.</summary>
    void ViewChanged(DirectionsView view);

    /// <summary>
    /// A transcript entry was made or revised, or, <paramref name="replayed"/>, sent again unchanged for a window that
    /// lost what it showed; this is all of it, its latest revision.
    /// </summary>
    void EntryChanged(TranscriptEntry entry, bool replayed);

    /// <summary>
    /// Transcript entry <paramref name="number"/> left the transcript (G18): no revision of it follows, and a window that
    /// recovers is not sent it again.
    /// </summary>
    void EntryWithdrawn(int number);

    /// <summary>
    /// The user cleared the transcript's finished entries (G18): these numbers left it, no revision of them follows, and
    /// a window that recovers is not sent them again. Numbers only, nothing of what they said (N3, R4).
    /// </summary>
    void TranscriptCleared(IReadOnlyList<int> removedNumbers);

    /// <summary>
    /// The recent conversation changed, or a page that loaded needs it: all of it, at its revision (G24). Held only in the
    /// page's memory (N3).
    /// </summary>
    void ConversationContextChanged(ConversationContext context);

    /// <summary>
    /// The entries held for replay, or the one replaying, changed, or a page that loaded needs them (G18). Numbers only,
    /// nothing of what they said (N3).
    /// </summary>
    void ReplayChanged(ReplayState state);

    /// <summary>The latest measured peak while a meter is in use, separate from the view state.</summary>
    void MicrophoneLevelChanged(MicrophoneMeterLevel level);

    /// <summary>A reading of the open mic timing meter while the page shows it, separate from the view state.</summary>
    void OpenMicMeterChanged(OpenMicMeterReading reading);

    /// <summary>
    /// A selection emptied a recent conversation that held something (G24): once, when it happened, and never as part of
    /// the view state, so neither a later view nor a reloaded page repeats it.
    /// </summary>
    void ConversationEmptied(ConversationSelection selection);
}

/// <summary>
/// The selection that emptied the recent conversation (G24): the engine that took effect, or the profiles then governing
/// each direction (G16), so the window can tell it apart from another selection's.
/// </summary>
public readonly record struct ConversationSelection(
    ConversationEmptying Cause, EngineName? Engine, string? OutgoingProfileId, string? IncomingProfileId);

/// <summary>Which selection emptied the recent conversation (G24).</summary>
public enum ConversationEmptying
{
    /// <summary>Another profile governs a direction.</summary>
    Profile,

    /// <summary>Another engine took effect.</summary>
    Engine,
}

/// <summary>The recent conversation as the window shows it: the length setting, the turns held, why the text budget last let
/// turns go, and whether the main window's Clear would change anything (G24, P7).</summary>
internal sealed record RecentConversationView(int Length, int Count, ConversationCapEviction CapEviction, bool CanEmpty);
