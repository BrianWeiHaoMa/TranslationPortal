using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>
/// The definition of the messages between the host and the page (Composition Window: "The host defines every
/// message's shape"), beside its sibling families (<see cref="HotkeyMessages"/>). Each is a JSON object with a <c>type</c>. To the page: <c>view</c>, the whole view state;
/// <c>answer</c>, an intent accepted or refused with its reason; <c>entry</c>, one transcript entry at one revision;
/// <c>gemini-key</c>, <c>local-models</c> and <c>save-feedback</c>, safe operation state; and <c>microphone-level</c>, a peak for the view's
/// meter revision. From the page: <c>loaded</c>, once it listens;
/// <c>intent</c>, a name with string arguments and a number the answer repeats; <c>acknowledged</c>, an entry's number
/// and revision once shown; and <c>microphone-chooser</c>, a visit number on opening the chooser or null on leaving.
/// </summary>
public static class WindowMessages
{
    public const string ViewType = "view";
    public const string AnswerType = "answer";
    public const string LoadedType = "loaded";
    public const string IntentType = "intent";
    public const string EntryType = "entry";
    public const string AcknowledgedType = "acknowledged";
    public const string MicrophoneLevelType = "microphone-level";
    public const string MicrophoneChooserType = "microphone-chooser";
    public const string SaveFeedbackType = "save-feedback";
    public const string GeminiKeyType = "gemini-key";
    public const string LocalModelsType = "local-models";

    // The one table of the names the page is sent for an entry's outcome (G18).
    private static readonly (UtteranceOutcome Value, string Name)[] OutcomeNames =
    [
        (UtteranceOutcome.Voiced, "voiced"),
        (UtteranceOutcome.CutShort, "cut-short"),
        (UtteranceOutcome.NotVoiced, "not-voiced"),
        (UtteranceOutcome.Heard, "heard"),
        (UtteranceOutcome.Failed, "failed"),
    ];

    // Why an entry was not voiced, as the page is sent it beside its outcome (G18).
    private static readonly (NotVoicedReason Value, string Name)[] NotVoicedReasonNames =
    [
        (NotVoicedReason.Cancelled, "cancelled"),
        (NotVoicedReason.PastLagLimit, "lag-limit"),
        (NotVoicedReason.Ended, "ended"),
    ];

    // A failed step's causes, as the Engines boundary names them.
    private static readonly (FailureCause Value, string Name)[] CauseNames =
    [
        (FailureCause.NoSpeech, "no speech"),
        (FailureCause.ProviderUnreachable, "provider unreachable"),
        (FailureCause.KeyRejected, "key rejected"),
        (FailureCause.EngineError, "engine error"),
    ];

    // The one table of the names the page is sent for what a mode lacks.
    private static readonly (OutgoingLacks Value, string Name)[] LackNames =
    [
        (OutgoingLacks.Microphone, "microphone"),
        (OutgoingLacks.VirtualMicrophone, "virtual-microphone"),
        (OutgoingLacks.Headphones, "headphones"),
        (OutgoingLacks.Profile, "profile"),
        (OutgoingLacks.EngineNotReady, "engine-not-ready"),
        (OutgoingLacks.EngineLanguage, "engine-language"),
    ];

    // What the window calls each engine (P3, P4).
    private static readonly (EngineName Value, string Label)[] EngineLabels =
    [
        (EngineName.Local, "Local engine"),
        (EngineName.Gemini, "Gemini"),
    ];

    /// <summary>The whole view state, as the page is sent it.</summary>
    public static string View(DirectionsView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var engineReady = !view.TranslatingLacks.HasFlag(OutgoingLacks.EngineNotReady);
        var message = new JsonObject
        {
            ["type"] = ViewType,
            ["outgoing"] = new JsonObject
            {
                ["mode"] = OutgoingModeNames.Name(view.Mode),
                ["passThroughLacks"] = Lacks(view.PassThroughLacks),
                ["translatingLacks"] = Lacks(view.TranslatingLacks),
                ["setback"] = view.Setback is { } setback
                    ? new JsonObject
                    {
                        ["mode"] = OutgoingModeNames.Name(setback.Mode),
                        ["refused"] = setback.Refused,
                        ["lacked"] = Lacks(setback.Lacked),
                        ["occurrence"] = view.SetbackOccurrence,
                        ["title"] = SetbackTitle(setback),
                        ["items"] = LackItems(LackWords.For(setback, view)),
                    }
                    : null,
                ["carriesOwnVoice"] = view.TranslatingCarriesOwnVoice,
                ["speechDetectionFailure"] = view.SpeechDetectionFailure,
                ["cancelCanAct"] = view.CancelCanAct,
                ["noSpeechHeard"] = view.NoSpeechHeard,
            },
            ["outgoingSettings"] = view.OutgoingSettings is { } outgoingSettings ? OutgoingSettings(outgoingSettings) : null,
            ["recentConversation"] = new JsonObject
            {
                ["length"] = view.RecentConversationLength,
                ["count"] = view.RecentConversationCount,
                ["minLength"] = SettingsRules.MinRecentConversationLength,
                ["maxLength"] = SettingsRules.MaxRecentConversationLength,
            },
            ["headphoneTest"] = new JsonObject
            {
                ["active"] = view.HeadphoneTest.Active,
                ["awaitingHold"] = view.HeadphoneTest.AwaitingHold,
                ["awaitingSpeech"] = view.HeadphoneTest.AwaitingSpeech,
                ["lacks"] = Lacks(view.HeadphoneTest.Lacks),
                ["setback"] = view.HeadphoneTest.Setback is { } testSetback
                    ? new JsonObject
                    {
                        ["title"] = testSetback.Refused ? "Headphone test refused" : "Headphone test ended",
                        ["occurrence"] = view.HeadphoneTest.SetbackOccurrence,
                        ["items"] = LackItems(LackWords.For(testSetback, view)),
                    }
                    : null,
            },
            ["microphone"] = DeviceMessages.Device(AudioDevice.Microphone, view.Microphone),
            ["microphoneMeter"] = new JsonObject
            {
                ["revision"] = view.MicrophoneMeter.Revision,
                ["sessionRevision"] = view.MicrophoneMeter.SessionRevision,
                ["capturing"] = view.MicrophoneMeter.Capturing,
                ["chooserVisit"] = view.MicrophoneMeter.ChooserVisit,
            },
            ["headphones"] = DeviceMessages.Device(AudioDevice.Headphones, view.Headphones),
            ["virtualMicrophone"] = Said(
                LackWords.VirtualMicrophone(view.VirtualMicrophone),
                null,
                new JsonObject
                {
                    ["present"] = view.VirtualMicrophone.Present,
                    ["cableListed"] = view.VirtualMicrophone.CableListed,
                    ["name"] = view.VirtualMicrophone.Name,
                    ["recordingPrograms"] = view.VirtualMicrophone.RecordingPrograms is { } programs ? new JsonArray([.. programs.Select(name => JsonValue.Create(name))]) : null,
                }),
            ["engine"] = new JsonObject
            {
                ["name"] = view.Engine.Name(),
                ["label"] = EngineLabel(view.Engine),
                ["isLocal"] = view.EngineIsLocal,
                ["ready"] = engineReady,
                ["unreadyReason"] = engineReady ? null : LackWords.Missing(OutgoingLacks.EngineNotReady, view).Says,
                ["savedName"] = view.SavedEngine.Name(),
                // While the saved engine is still being prepared, its selection's confirmation waits for the clearing it causes.
                ["preparingSubject"] = view.SavedEngine != view.Engine ? SelectionConfirmations.Subject(view.SavedEngine) : null,
            },
            ["profiles"] = Profiles(view.Profiles),
            ["voices"] = VoiceMessages.Voices(view),
            ["incoming"] = IncomingMessages.Incoming(view),
        };
        return message.ToJsonString();
    }

    public static string MicrophoneLevel(MicrophoneMeterLevel level) => new JsonObject
    {
        ["type"] = MicrophoneLevelType,
        ["revision"] = level.Revision,
        ["peak"] = level.Peak,
    }.ToJsonString();

    private static JsonObject OutgoingSettings(OutgoingSettingsView settings) => new()
    {
        ["captureStyle"] = settings.CaptureStyle.Name(),
        ["effectiveCaptureStyle"] = settings.EffectiveCaptureStyle.Name(),
        ["pauseMilliseconds"] = settings.PauseMilliseconds,
        ["maximumMilliseconds"] = settings.MaximumMilliseconds,
        ["voiceVolume"] = settings.VoiceVolume,
        ["originalVolume"] = settings.OriginalVolume,
        ["monitorVolume"] = settings.MonitorVolume,
        ["lagLimitMilliseconds"] = settings.LagLimitMilliseconds,
        ["lagLimitChoicesMilliseconds"] = new JsonArray([.. SettingsRules.OutgoingLagLimitChoicesMilliseconds.Select(choice => (JsonNode)choice)]),
        ["minPauseMilliseconds"] = SettingsRules.MinOpenMicPauseMilliseconds,
        ["maxPauseMilliseconds"] = SettingsRules.MaxOpenMicPauseMilliseconds,
        ["minMaximumMilliseconds"] = SettingsRules.MinOpenMicMaximumMilliseconds,
        ["maxMaximumMilliseconds"] = SettingsRules.MaxOpenMicMaximumMilliseconds,
        ["minVoiceVolume"] = SettingsRules.MinOutgoingVoiceVolume,
    };

    private static JsonObject Profiles(ProfilesView profiles) => new()
    {
        ["selectedId"] = profiles.SelectedId,
        ["incomingId"] = profiles.IncomingId,
        ["contextLimit"] = SettingsRules.MaxContextLength,
        ["languages"] = new JsonArray([.. (profiles.Languages?.AsEnumerable() ?? []).Order().Select(language => (JsonNode)new JsonObject
        {
            ["id"] = language.Name(),
            ["label"] = LanguageLabel(language),
        })]),
        ["items"] = new JsonArray([.. profiles.Items.Select(profile => (JsonNode)new JsonObject
        {
            ["id"] = profile.Id,
            ["name"] = profile.Name,
            ["userLanguage"] = profile.UserLanguage.Name(),
            ["callLanguage"] = profile.CallLanguage.Name(),
            ["languagePair"] = $"{LanguageLabel(profile.UserLanguage)} → {LanguageLabel(profile.CallLanguage)}",
            ["context"] = profile.Context,
        })]),
    };

    internal static string LanguageLabel(Language language) => language == Language.MandarinChinese
        ? "Mandarin Chinese"
        : language.ToString();

    /// <summary>
    /// One transcript entry, whole, at one revision (Composition Window): its texts exactly as Directions holds them, its
    /// outcome once it has one, why a not voiced one was not (<c>cancelled</c>, <c>lag-limit</c>, <c>ended</c>, or null),
    /// a failure's cause and sentence, the delay in milliseconds once voicing starts with where
    /// it went, the language each text is in (<c>en</c>, <c>ja</c>, <c>zh</c>), and whether it is <paramref name="replayed"/>
    /// to a recovered page rather than newly made or revised, so the page announces only what happens now.
    /// </summary>
    public static string Entry(TranscriptEntry entry, bool replayed = false)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var message = new JsonObject
        {
            ["type"] = EntryType,
            ["number"] = entry.Number,
            ["revision"] = entry.Revision,
            ["direction"] = entry.Direction == Direction.Outgoing ? "outgoing" : "incoming",
            ["isTest"] = entry.IsTest,
            ["recognized"] = entry.RecognizedText,
            ["translated"] = entry.TranslatedText,
            ["outcome"] = entry.Outcome is { } outcome ? OutcomeNames.First(name => name.Value == outcome).Name : null,
            ["notVoicedReason"] = entry.WhyNotVoiced is { } why ? NotVoicedReasonNames.First(name => name.Value == why).Name : null,
            ["failure"] = entry.Failure is { } failure
                ? new JsonObject { ["cause"] = CauseNames.First(name => name.Value == failure.Cause).Name, ["sentence"] = failure.Sentence }
                : null,
            ["delayMilliseconds"] = entry.Delay is { } delay ? TranscriptStepMessages.Milliseconds(delay) : null,
            ["recognizedLanguage"] = entry.RecognizedLanguage?.Name(),
            ["translatedLanguage"] = entry.TranslatedLanguage?.Name(),
            ["engine"] = entry.Engine?.Name(),
            ["steps"] = TranscriptStepMessages.Steps(entry.Steps),
            ["capturing"] = entry.Capturing,
            ["replayed"] = replayed,
        };
        return message.ToJsonString();
    }

    /// <summary>What the window calls <paramref name="engine"/>.</summary>
    public static string EngineLabel(EngineName engine) => EngineLabels.First(entry => entry.Value == engine).Label;

    /// <summary>The answer to the page's intent numbered <paramref name="id"/>.</summary>
    public static string Answer(long id, IntentAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var message = new JsonObject
        {
            ["type"] = AnswerType,
            ["id"] = id,
            ["accepted"] = answer.Accepted,
            ["reason"] = answer.Reason,
            ["coveredBySetback"] = answer.CoveredBySetback,
        };
        if (answer.Subject is { } subject)
        {
            // The selection the answer confirms, so the page joins the clearing of conversation memory it caused.
            message["subject"] = subject;
        }

        return message.ToJsonString();
    }

    internal static string SaveFeedback(IEnumerable<(string Reason, string Occurrence)> refusals, string? confirmation, string? confirmationSubject = null)
    {
        var active = refusals.ToList();
        var words = active.Select(item => item.Reason).Distinct(StringComparer.Ordinal).ToList();
        return new JsonObject
        {
            ["type"] = SaveFeedbackType,
            ["accepted"] = words.Count == 0,
            ["refusalOccurrences"] = new JsonArray([.. active.Select(item => (JsonNode)JsonValue.Create(item.Occurrence))]),
            ["text"] = string.Join("\n", words),
            // Apart from the refusals, so the page confirms a save while another setting's refusal stands.
            ["confirmation"] = confirmation,
            // The selection a confirmation is about, when it can be joined to that selection's clearing of conversation memory.
            ["confirmationSubject"] = confirmationSubject,
        }.ToJsonString();
    }

    internal static string GeminiKey(GeminiKeyStatus status, bool busy, IntentAnswer? feedback) => new JsonObject
    {
        ["type"] = GeminiKeyType,
        ["stored"] = status.IsStored,
        ["checked"] = status.IsChecked,
        ["lastFour"] = status.LastFour,
        ["busy"] = busy,
        ["feedback"] = feedback is null ? null : new JsonObject
        {
            ["accepted"] = feedback.Accepted,
            ["text"] = feedback.Reason,
        },
    }.ToJsonString();

    /// <summary>
    /// The local models as their store says (State Models): ready, anything on the disk, the manifest's total, the bytes
    /// arrived while a download runs (otherwise null), the verified bytes kept on the disk while none runs (otherwise
    /// null), whether a removal is running, the last failure with what to do, and where the last load that served placed
    /// the models (<c>graphics-card</c>, <c>processor-card-failed</c>, <c>processor-no-card</c>), null before any did.
    /// </summary>
    internal static string LocalModels(LocalModelIntents models)
    {
        var state = models.State;
        // Read only between downloads: a running one says its own arrival, and is not made to wait on the disk.
        return LocalModels(state, models.IsRemoving, state.ArrivedBytes is null ? models.KeptBytes : null, models.RunningOn);
    }

    internal static string LocalModels(LocalModelsState state, bool removing, long? keptBytes = null, LocalModelsHardware? runningOn = null) =>
        new JsonObject
        {
            ["type"] = LocalModelsType,
            ["ready"] = state.IsReady,
            ["onDisk"] = state.IsOnDisk,
            ["totalBytes"] = state.TotalBytes,
            ["arrivedBytes"] = state.ArrivedBytes,
            ["keptBytes"] = keptBytes,
            ["removing"] = removing,
            ["runningOn"] = TranscriptStepMessages.HardwareName(runningOn),
            ["failure"] = state.Failure is null ? null : new JsonObject
            {
                ["text"] = state.Failure,
                ["action"] = LocalModelsAction(state.Failure),
            },
        }.ToJsonString();

    /// <summary>What the user does after <paramref name="failure"/>, one of the store's failure sentences.</summary>
    private static string LocalModelsAction(string failure) => failure switch
    {
        LocalModelDownloadFailure.Network => "Check the network connection, then download the models again.",
        LocalModelDownloadFailure.Mismatch => "Download the models again.",
        LocalModelDownloadFailure.Disk => "Free some disk space, or check that the TranslationPortal folder can be written, then download the models again.",
        Engines.LocalModels.RemovalRefused => "Close any program using the model files, then remove the models again.",
        _ => "Try again.",
    };

    /// <summary>
    /// Reads one message from the page: a <see cref="PageLoaded"/>, a <see cref="PageIntent"/>, or null for text that
    /// is not a message this host knows. An intent whose name or arguments are malformed is a <see cref="PageIntent"/>
    /// with no intent, so it can still be answered.
    /// </summary>
    public static PageMessage? Read(string json)
    {
        try
        {
            return ReadMessage(JsonNode.Parse(json));
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException)
        {
            // JSON nodes can discover duplicate or malformed property names only when first read.
            return null;
        }
    }

    private static PageMessage? ReadMessage(JsonNode? node)
    {
        if (node is not JsonObject message || !TryString(message["type"], out var type))
        {
            return null;
        }

        if (type == LoadedType)
        {
            return new PageLoaded();
        }

        if (type == MicrophoneChooserType && message.TryGetPropertyValue("visit", out var visit))
        {
            return visit switch
            {
                null => new PageMicrophoneChooser(null),
                JsonValue scalar when scalar.TryGetValue<int>(out var number) && number > 0 => new PageMicrophoneChooser(number),
                _ => null,
            };
        }

        if (type == AcknowledgedType)
        {
            return message["number"] is JsonValue number && number.TryGetValue<int>(out var entryNumber) && entryNumber > 0
                && message["revision"] is JsonValue revision && revision.TryGetValue<int>(out var entryRevision) && entryRevision > 0
                ? new PageAcknowledged(entryNumber, entryRevision)
                : null;
        }

        if (type != IntentType || message["id"] is not JsonValue idValue || !idValue.TryGetValue<long>(out var id))
        {
            return null;
        }

        if (!TryString(message["name"], out var name) || !TryArguments(message["arguments"], out var arguments))
        {
            return new PageIntent(id, null);
        }

        return new PageIntent(id, new Intent(name, arguments));
    }

    private static JsonArray Lacks(OutgoingLacks lacks) =>
        new([.. LackNames.Where(entry => lacks.HasFlag(entry.Value)).Select(entry => (JsonNode)JsonValue.Create(entry.Name))]);

    internal static string LackName(OutgoingLacks lack) => LackNames.First(entry => entry.Value == lack).Name;

    private static JsonArray LackItems(IEnumerable<(OutgoingLacks Lack, Words Words, bool Missing)> items) =>
        new([.. items.Select(item => (JsonNode)Said(item.Words, LackName(item.Lack), new JsonObject { ["missing"] = item.Missing }))]);

    private static string SetbackTitle(OutgoingSetback setback)
    {
        var mode = OutgoingModeNames.Name(setback.Mode);
        var shown = char.ToUpperInvariant(mode[0]) + mode[1..];
        return setback.Refused ? $"{shown} refused · nothing changed" : $"{shown} turned off · the call hears nothing";
    }

    // Words as the page is sent them, added to into when it is given.
    private static JsonObject Said(Words words, string? lack, JsonObject? into = null)
    {
        var said = into ?? [];
        if (lack is not null)
        {
            said["lack"] = lack;
        }

        said["says"] = words.Says;
        said["remedy"] = words.Remedy;
        said["address"] = words.Address;
        return said;
    }

    private static bool TryString(JsonNode? node, out string value)
    {
        try
        {
            if (node is JsonValue scalar && scalar.TryGetValue<string>(out var text))
            {
                value = text;
                return true;
            }
        }
        catch (InvalidOperationException)
        {
            // An escaped half of a supplementary character is rejected when the JSON string is first read.
        }

        value = "";
        return false;
    }

    private static bool TryArguments(JsonNode? node, out IReadOnlyDictionary<string, string> arguments)
    {
        var read = new Dictionary<string, string>();
        arguments = read;
        if (node is null)
        {
            return true;
        }

        if (node is not JsonObject given)
        {
            return false;
        }

        try
        {
            foreach (var (key, value) in given)
            {
                if (!TryString(value, out var text))
                {
                    return false;
                }

                read[key] = text;
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            // A duplicate or malformed argument name. The intent ID is still available for refusal.
            return false;
        }

        return true;
    }
}

/// <summary>A message the page sent.</summary>
public abstract record PageMessage;

/// <summary>The page has loaded and listens.</summary>
public sealed record PageLoaded : PageMessage;

/// <summary>The page has opened or closed the microphone chooser.</summary>
public sealed record PageMicrophoneChooser(int? Visit) : PageMessage;

/// <summary>The page shows revision <paramref name="Revision"/> of transcript entry <paramref name="Number"/>.</summary>
public sealed record PageAcknowledged(int Number, int Revision) : PageMessage;

/// <summary>An intent numbered <paramref name="Id"/>; <paramref name="Intent"/> is null when the page sent it malformed.</summary>
public sealed record PageIntent(long Id, Intent? Intent) : PageMessage;
