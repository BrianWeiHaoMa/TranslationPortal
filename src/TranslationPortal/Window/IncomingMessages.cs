using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// The incoming direction's view state and missing-prerequisite words, beside <see cref="WindowMessages"/> (Composition
/// Window, G13, G14, G15, G21, G31, P2).
/// </summary>
public static class IncomingMessages
{
    private static readonly (IncomingLacks Value, string Name, string? Restored)[] LackEntries =
    [
        (IncomingLacks.CallAppNotChosen, "call-app-not-chosen", "No call app was chosen; one is chosen now."),
        (IncomingLacks.CallAppNotRunning, "call-app-not-running", "The chosen call app was not running; it is running now."),
        (IncomingLacks.CallAppUnverified, "call-app-unverified", "The call app could not be verified earlier."),
        (IncomingLacks.CallAppStartedTranslationPortal, "call-app-started-translation-portal", "The chosen call app had started TranslationPortal; another call app is ready now."),
        (IncomingLacks.CallAppCaptureFailed, "call-app-capture-failed", null),
        (IncomingLacks.Headphones, "headphones", LackWords.HeadphonesRestored),
        (IncomingLacks.Profile, "profile", "A profile was missing; it is there now."),
        (IncomingLacks.EngineNotReady, "engine-not-ready", "A ready engine was missing; it is there now."),
        // Said from the view: the engine now selected and the languages it offers (LackWords.LanguageRestored).
        (IncomingLacks.EngineLanguage, "engine-language", null),
    ];

    /// <summary>The incoming direction's whole view state as the page is sent it.</summary>
    internal static JsonObject Incoming(DirectionsView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var incoming = view.Incoming;
        return new JsonObject
        {
            ["on"] = incoming.On,
            ["pending"] = incoming.Pending,
            ["lacks"] = Lacks(incoming.Lacks),
            ["setback"] = incoming.Setback is { } setback
                ? new JsonObject
                {
                    ["refused"] = setback.Refused,
                    ["lacked"] = Lacks(setback.Lacked),
                    ["occurrence"] = incoming.SetbackOccurrence,
                    ["title"] = SetbackTitle(setback),
                    ["items"] = LackItems(For(setback, view)),
                }
                : null,
            ["sameLanguage"] = GoverningIncoming(view.Profiles)?.IsSameLanguage == true,
            ["callApp"] = CallApp(incoming.CallApp),
            ["settings"] = Settings(incoming.Settings),
            ["speechDetectionFailure"] = incoming.SpeechDetectionFailure,
            ["listeningActive"] = incoming.ListeningActive,
            ["listeningPending"] = incoming.ListeningPending,
            ["listeningLacks"] = Lacks(incoming.ListeningLacks),
            ["listeningBlocked"] = incoming.Settings.Listening && !incoming.On && incoming.ListeningLacks != IncomingLacks.None
                ? new JsonObject
                {
                    ["title"] = "Listening needs",
                    ["items"] = LackItems(ForListening(incoming.ListeningLacks, view)),
                }
                : null,
        };
    }

    /// <summary>
    /// The profile governing the incoming direction now: its own, else the one governing outgoing (G16). The view's
    /// incoming id is already none when it equals the selected one. The status follows it; an utterance keeps its stamp.
    /// </summary>
    private static Profile? GoverningIncoming(ProfilesView profiles) =>
        (profiles.IncomingId ?? profiles.SelectedId) is { } id ? profiles.Items.Find(profile => profile.Id == id) : null;

    /// <summary>The words for what listening lacks while enabled and incoming is off (G25).</summary>
    public static IEnumerable<(IncomingLacks Lack, Words Words, bool Missing)> ForListening(IncomingLacks lacks, DirectionsView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        foreach (var (lack, _, _) in LackEntries)
        {
            if (lacks.HasFlag(lack))
            {
                yield return (lack, MissingForListening(lack, view), true);
            }
        }
    }

    /// <summary>
    /// The words for an incoming setback, in one fixed order, as things stand in <paramref name="view"/>: each thing
    /// that lacked then and each thing incoming lacks now (G21).
    /// </summary>
    public static IEnumerable<(IncomingLacks Lack, Words Words, bool Missing)> For(IncomingSetback setback, DirectionsView view)
    {
        ArgumentNullException.ThrowIfNull(setback);
        ArgumentNullException.ThrowIfNull(view);
        var now = view.Incoming.Lacks;
        var combined = setback.Lacked | now;
        var captureUnconfirmed = CaptureUnconfirmed(setback, view);
        var ready = !StillBlocks(setback, view);
        foreach (var (lack, _, restored) in LackEntries)
        {
            if (!combined.HasFlag(lack))
            {
                continue;
            }

            if (now.HasFlag(lack))
            {
                yield return (lack, Missing(lack, view), true);
            }
            else if (lack == IncomingLacks.CallAppCaptureFailed && captureUnconfirmed)
            {
                // Incoming can reuse a capture that Listening has successfully opened.
                var failed = Missing(lack, view);
                yield return (lack, now == IncomingLacks.None
                    ? failed
                    : failed with { Remedy = "Once nothing else is missing, check that the call app is playing sound in shared mode and turn Incoming on again." }, true);
            }
            else
            {
                yield return (lack, new Words(
                    restored ?? (lack == IncomingLacks.EngineLanguage
                        ? LackWords.LanguageRestored(LanguageRoute.Incoming, view)
                        : "Capture of the call app has succeeded since the failed attempt."),
                    ready ? "Turn Incoming on again." : "Once nothing else is missing, turn Incoming on again."), false);
            }
        }
    }

    /// <summary>Whether Incoming still cannot turn on again after <paramref name="setback"/>, as things stand in <paramref name="view"/>.</summary>
    internal static bool StillBlocks(IncomingSetback setback, DirectionsView view) =>
        view.Incoming.Lacks != IncomingLacks.None || CaptureUnconfirmed(setback, view);

    private static bool CaptureUnconfirmed(IncomingSetback setback, DirectionsView view) =>
        setback.Lacked.HasFlag(IncomingLacks.CallAppCaptureFailed) && !view.Incoming.CaptureFailureRecovered;

    internal static Words Missing(IncomingLacks lack, DirectionsView view)
    {
        var callAppName = view.Incoming.CallApp.Choice?.DisplayName ?? "The chosen call app";
        return lack switch
        {
            IncomingLacks.CallAppNotChosen => new Words(
                "No call app is chosen.",
                "Choose a running call app on Audio."),
            IncomingLacks.CallAppNotRunning => new Words(
                $"{callAppName} is not running.",
                "Start the call app, or choose another running program on Audio."),
            IncomingLacks.CallAppStartedTranslationPortal => new Words(
                $"{callAppName} started TranslationPortal and cannot be captured.",
                "Start TranslationPortal outside that program, or choose another running call app on Audio."),
            IncomingLacks.CallAppUnverified => new Words(
                $"Can't verify this app — {callAppName}.",
                "Refresh the call app list on Audio, or choose another running program."),
            IncomingLacks.CallAppCaptureFailed => new Words(
                $"TranslationPortal could not capture sound from {callAppName}.",
                "Check that the call app is running and playing sound in shared mode, then turn Incoming on again."),
            IncomingLacks.Headphones => LackWords.Missing(OutgoingLacks.Headphones, view),
            IncomingLacks.Profile => new Words(
                "No profile is selected for the incoming direction.",
                "Create a profile, or select one in Profiles."),
            IncomingLacks.EngineNotReady => LackWords.Missing(OutgoingLacks.EngineNotReady, view),
            IncomingLacks.EngineLanguage => LackWords.LanguageMissing(LanguageRoute.Incoming, view),
            _ => throw new ArgumentOutOfRangeException(nameof(lack), lack, "Not one lack."),
        };
    }

    private static Words MissingForListening(IncomingLacks lack, DirectionsView view)
    {
        var callAppName = view.Incoming.CallApp.Choice?.DisplayName ?? "The chosen call app";
        return lack switch
        {
            IncomingLacks.CallAppCaptureFailed => new Words(
                $"TranslationPortal could not capture sound from {callAppName}.",
                "Check that the call app is running and playing sound in shared mode, then turn Listening off and on again."),
            IncomingLacks.EngineLanguage => LackWords.LanguageMissing(LanguageRoute.Listening, view),
            _ => Missing(lack, view),
        };
    }

    private static JsonObject CallApp(CallAppView callApp) => new()
    {
        ["path"] = callApp.Choice?.Path,
        ["name"] = callApp.Choice?.DisplayName,
        ["state"] = callApp.State switch
        {
            CallAppState.Present => "present",
            CallAppState.NotRunning => "not-running",
            CallAppState.Unverified => "unverified",
            CallAppState.StartedTranslationPortal => "started-translation-portal",
            _ => null,
        },
        ["options"] = Programs(callApp.Options),
        ["unverified"] = Programs(callApp.Unverified),
        ["verificationFailed"] = callApp.VerificationFailed,
        ["relocationSaveFailure"] = callApp.RelocationSaveFailure,
    };

    private static JsonArray Programs(IEnumerable<CallAppChoice> choices) =>
        new([.. choices.Select(option => (JsonNode)new JsonObject
        {
            ["path"] = option.Path,
            ["name"] = option.DisplayName,
            ["productName"] = option.ProductName,
            ["companyName"] = option.CompanyName,
        })]);

    private static JsonObject Settings(IncomingSettingsView settings) => new()
    {
        ["voiceVolume"] = settings.VoiceVolume,
        ["voiceSpeed"] = settings.VoiceSpeed.StoredName(),
        ["pauseMilliseconds"] = settings.PauseMilliseconds,
        ["maximumMilliseconds"] = settings.MaximumMilliseconds,
        ["lagLimitMilliseconds"] = settings.LagLimitMilliseconds,
        ["lagLimitChoicesMilliseconds"] = new JsonArray([.. SettingsRules.IncomingLagLimitChoicesMilliseconds.Select(choice => (JsonNode)choice)]),
        ["minPauseMilliseconds"] = SettingsRules.MinIncomingPauseMilliseconds,
        ["maxPauseMilliseconds"] = SettingsRules.MaxIncomingPauseMilliseconds,
        ["minMaximumMilliseconds"] = SettingsRules.MinIncomingMaximumMilliseconds,
        ["maxMaximumMilliseconds"] = SettingsRules.MaxIncomingMaximumMilliseconds,
        ["defaultPauseMilliseconds"] = SettingsRules.DefaultIncomingPauseMilliseconds,
        ["defaultMaximumMilliseconds"] = SettingsRules.DefaultIncomingMaximumMilliseconds,
        ["minVoiceVolume"] = SettingsRules.MinIncomingVoiceVolume,
        ["listening"] = settings.Listening,
    };

    private static JsonArray Lacks(IncomingLacks lacks) =>
        new([.. LackEntries.Where(entry => lacks.HasFlag(entry.Value)).Select(entry => (JsonNode)JsonValue.Create(entry.Name))]);

    private static string LackName(IncomingLacks lack) => LackEntries.First(entry => entry.Value == lack).Name;

    private static JsonArray LackItems(IEnumerable<(IncomingLacks Lack, Words Words, bool Missing)> items) =>
        new([.. items.Select(item => (JsonNode)new JsonObject
        {
            ["lack"] = LackName(item.Lack),
            ["missing"] = item.Missing,
            ["says"] = item.Words.Says,
            ["remedy"] = item.Words.Remedy,
            ["address"] = item.Words.Address,
            ["offeredBy"] = item.Words.OfferedBy?.Name(),
        })]);

    private static string SetbackTitle(IncomingSetback setback) => setback.Refused
        ? "Incoming refused · nothing changed"
        : "Incoming turned off · call app sound plays unchanged";
}
