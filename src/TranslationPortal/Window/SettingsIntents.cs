using System.Collections.Concurrent;
using System.Globalization;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>Runs the page's saved changes in request order, away from the window and Directions threads.</summary>
internal sealed class SettingsIntents : IDisposable
{
    internal const string ChooseMicrophoneName = "choose-microphone";
    internal const string OutgoingVoiceVolumeName = "set-outgoing-voice-volume";
    internal const string ChooseHeadphonesName = "choose-headphones";
    internal const string UseDefaultsName = "use-windows-default-devices";

    private readonly Dictionary<string, Func<Intent, IntentAnswer>> handlers;
    private readonly BlockingCollection<RequestedSave> requests = new();
    private readonly Thread worker;
    private readonly SettingsStore settings;
    private readonly Dictionary<EngineName, IEngine> catalogues;

    public SettingsIntents(SettingsStore settings, AudioRouter audio, DirectionsPart directions, IEnumerable<IEngine> engines)
    {
        this.settings = settings;
        catalogues = engines.ToDictionary(engine => engine.Name);
        handlers = new(StringComparer.Ordinal)
        {
            [ChooseMicrophoneName] = intent => ChooseDevice(intent, audio, AudioDevice.Microphone, "microphone", settings.ChooseMicrophone),
            [ChooseHeadphonesName] = intent => ChooseDevice(intent, audio, AudioDevice.Headphones, "headphones", settings.ChooseHeadphones),
            [UseDefaultsName] = _ => UseWindowsDefaults(audio, settings),
            ["choose-call-app"] = intent => ChooseCallApp(intent, audio, settings, directions),
            ["refresh-call-apps"] = intent =>
            {
                if (intent.Arguments.Count != 0)
                {
                    return IntentAnswer.No("Refresh takes no options.");
                }

                audio.ProcessesChanged();
                directions.Drained().GetAwaiter().GetResult();
                return new(true, "Call app list refreshed.");
            },
            ["choose-engine"] = intent => ChooseEngine(intent, settings, catalogues, directions),
            ["create-profile"] = intent => ProfileIntents.Save(intent, settings, directions, editing: false),
            ["edit-profile"] = intent => ProfileIntents.Save(intent, settings, directions, editing: true),
            ["select-profile"] = intent => ProfileIntents.ApplyToProfile(intent, settings, settings.SelectProfile, directions, name => $"Profile selected: “{name}”"),
            ["select-outgoing-profile"] = intent => ProfileIntents.ApplyToProfile(intent, settings, settings.SelectOutgoingProfile, directions, name => $"Outgoing profile selected: “{name}”"),
            ["select-incoming-profile"] = intent => ProfileIntents.ApplyToProfile(intent, settings, settings.SelectIncomingProfile, directions, name => $"Incoming profile selected: “{name}”"),
            ["clear-incoming-profile"] = intent => ProfileIntents.ClearIncoming(intent, settings, directions),
            ["delete-profile"] = intent => ProfileIntents.ApplyToProfile(intent, settings, settings.DeleteProfile, directions, name => $"Profile deleted: “{name}”"),
            ["clear-hotkey"] = intent => ClearHotkey(intent, settings),
            ["choose-theme"] = intent => ChooseTheme(intent, settings),
            ["choose-text-size"] = intent => ChooseTextSize(intent, settings),
            ["set-close-to-tray"] = intent => SetCloseToTray(intent, settings),
            [VoiceMessages.ChooseVoiceName] = intent => ChooseVoice(intent, settings, catalogues, directions),
        };
        RegisterSettingsAppliedByDirections(settings, directions);
        // File writes and their answers must make progress even when thread-pool work is backed up.
        worker = new Thread(SaveRequests) { IsBackground = true, Name = "Settings saves" };
        worker.Start();
    }

    /// <summary>Queues a saved change, or returns null for an intent handled by Directions.</summary>
    public Task<IntentAnswer>? TryQueue(Intent intent)
    {
        if (!handlers.TryGetValue(intent.Name, out var handler))
        {
            return null;
        }

        return QueueInOrder(() => handler(intent));
    }

    /// <summary>Queues writing everything saved to <paramref name="path"/>, behind every saved change queued before it (G31).</summary>
    public Task<IntentAnswer> QueueExport(string path) => QueueInOrder(() => Export(path));

    public long EngineChoiceVersion => settings.EngineChoiceVersion;

    /// <summary>
    /// Selects <paramref name="provider"/> for its key just saved when the selected engine is not ready and nothing chose
    /// otherwise meanwhile; the answer's reason says so only when it did.
    /// </summary>
    public Task<IntentAnswer> SelectProviderForSavedKey(EngineName provider, long versionAtSubmission) => QueueInOrder(() =>
    {
        var result = settings.SelectProviderForSavedKey(
            provider, versionAtSubmission, engine => catalogues.GetValueOrDefault(engine)?.IsReady == true);
        var label = EngineRegistry.Describe(provider).Label;
        return result switch
        {
            null => IntentAnswer.Yes,
            { IsSaved: false } => IntentAnswer.No($"{label} could not be selected because the engine choice could not be saved."),
            _ => new(true, $"{label} is now the selected engine."),
        };
    });

    /// <summary>Queues <paramref name="work"/> on the saves thread, behind every saved change queued before it.</summary>
    public Task<IntentAnswer> QueueInOrder(Func<IntentAnswer> work)
    {
        var answer = new TaskCompletionSource<IntentAnswer>();
        lock (requests)
        {
            if (requests.IsAddingCompleted)
            {
                answer.SetResult(IntentAnswer.No("TranslationPortal is closing."));
            }
            else
            {
                requests.Add(new RequestedSave(work, answer));
            }
        }

        return answer.Task;
    }

    public void Dispose()
    {
        // Finish requests already handed over. Audio can refuse a device lookup once it closes.
        lock (requests)
        {
            requests.CompleteAdding();
        }
        worker.Join();
    }

    private void SaveRequests()
    {
        foreach (var request in requests.GetConsumingEnumerable())
        {
            try
            {
                request.Answer.SetResult(request.Save());
            }
            catch (Exception failure)
            {
                request.Answer.SetException(failure);
            }
        }
    }

    private static IntentAnswer ChooseDevice(
        Intent intent, AudioRouter audio, AudioDevice device, string label, Func<DeviceChoice, SettingsResult> save)
    {
        if (intent.Arguments.TryGetValue("windowsDefault", out var followsDefault) && followsDefault == "true")
        {
            // Stored with no name or identifier, and missing while Windows names no eligible default (G31's case too).
            var chosen = save(DeviceChoice.WindowsDefault);
            return chosen.IsSaved ? IntentAnswer.Yes : IntentAnswer.No(chosen.Reason!);
        }

        if (!intent.Arguments.TryGetValue("endpointId", out var id) || string.IsNullOrWhiteSpace(id))
        {
            return IntentAnswer.No($"Choose a {label} from the device list. The change was not saved.") with { VisitOnly = true };
        }

        // Only the endpoint ID comes from the page. Validate it when this request reaches the front of the queue.
        if (audio.FindListedDevice(device, id) is not { } choice)
        {
            return IntentAnswer.No($"Windows no longer lists that choice as an available {label}. The change was not saved.") with { VisitOnly = true };
        }

        var result = save(choice);
        return result.IsSaved ? IntentAnswer.Yes : IntentAnswer.No(result.Reason!);
    }

    private static IntentAnswer UseWindowsDefaults(AudioRouter audio, SettingsStore settings)
    {
        var result = settings.UseWindowsDefaults(audio.WindowsDefaultsListed);
        return result.IsSaved ? IntentAnswer.Yes : IntentAnswer.No(result.Reason!) with { VisitOnly = result.Outcome == SettingsOutcome.Refused };
    }

    private static IntentAnswer ChooseCallApp(
        Intent intent, AudioRouter audio, SettingsStore settings, DirectionsPart directions)
    {
        if (!intent.Arguments.TryGetValue("path", out var path) || string.IsNullOrWhiteSpace(path)
            || (intent.Arguments.Count != 1 && (intent.Arguments.Count != 3
                || !intent.Arguments.ContainsKey("productName") || !intent.Arguments.ContainsKey("companyName"))))
        {
            return IntentAnswer.No("Choose a running call app from the list. The change was not saved.");
        }

        // Save only Windows' answer. The names on a rendered row guard against a new program at that path (P2).
        var (choice, unverified, previous) = audio.FindListedCallApp(path);
        if (unverified)
        {
            return IntentAnswer.No("Can't verify this app. Refresh the call app list and try again. The change was not saved.");
        }

        if (choice is null)
        {
            return IntentAnswer.No("That program is no longer running. The change was not saved.");
        }

        var product = intent.Arguments.GetValueOrDefault("productName") ?? previous?.ProductName;
        var company = intent.Arguments.GetValueOrDefault("companyName") ?? previous?.CompanyName;
        if (product != choice.ProductName || company != choice.CompanyName)
        {
            return IntentAnswer.No("That program changed. Choose it again from the list. The change was not saved.");
        }

        var result = settings.ChooseCallApp(choice);
        if (!result.IsSaved)
        {
            return IntentAnswer.No(result.Reason!);
        }

        directions.Drained().GetAwaiter().GetResult();
        return IntentAnswer.Yes;
    }

    private IntentAnswer Export(string path)
    {
        var result = settings.Export(path);
        // Only the file's name: the page is sent no path (Composition Window).
        return result.IsSaved
            ? new(true, $"Everything saved was exported, with no cloud key, to {Path.GetFileName(path)}")
            : IntentAnswer.No(result.Reason!);
    }

    // A choice never moves to an engine that is not ready (G21): keeping the saved engine, or the one in effect while
    // another prepares, is always allowed. An import names an engine through its own path and is not judged here (G31).
    private static IntentAnswer ChooseEngine(
        Intent intent, SettingsStore settings, IReadOnlyDictionary<EngineName, IEngine> catalogues, DirectionsPart directions)
    {
        if (intent.Arguments.Count != 1 || !EngineNames.TryParse(intent.Arguments.GetValueOrDefault("engine"), out var engine))
        {
            return IntentAnswer.No("Choose an engine from the Engines view. The change was not saved.");
        }

        if (engine != settings.Current.Engine && engine != directions.EffectiveEngine && catalogues.GetValueOrDefault(engine) is not { IsReady: true })
        {
            var description = EngineRegistry.Describe(engine);
            if (catalogues.GetValueOrDefault(engine) is ICloudKeyControls { KeyStatus.IsUnreadable: true })
            {
                var words = LackWords.UnreadableKey(description.Label);
                return IntentAnswer.No($"{words.Says} {words.Remedy} The change was not saved.");
            }

            return IntentAnswer.No(description.SelectRefused);
        }

        var result = settings.ChooseEngine(engine);
        return result.IsSaved ? SelectionConfirmations.Engine(engine) : IntentAnswer.No(result.Reason!);
    }

    private static IntentAnswer ChooseVoice(
        Intent intent, SettingsStore settings, IReadOnlyDictionary<EngineName, IEngine> catalogues, DirectionsPart directions)
    {
        if (intent.Arguments.Count != 3
            || !EngineNames.TryParse(intent.Arguments.GetValueOrDefault("engine"), out var engineName)
            || !LanguageNames.TryParse(intent.Arguments.GetValueOrDefault("language"), out var language)
            || intent.Arguments.GetValueOrDefault("voice") is not { } voice)
        {
            return IntentAnswer.No("Choose a voice from the Voices view. The change was not saved.");
        }

        // The slot is the engine whose list the page showed; only a voice that engine offers for the language is saved (G7).
        if (!catalogues.TryGetValue(engineName, out var engine) || !engine.Languages.Contains(language) || !engine.Voices(language).Contains(voice))
        {
            return IntentAnswer.No($"That engine offers no voice named \"{voice}\" for {language.Words()}. The change was not saved.");
        }

        var result = settings.ChooseVoice(engineName, language, voice);
        if (!result.IsSaved)
        {
            return IntentAnswer.No(result.Reason!);
        }

        directions.Drained().GetAwaiter().GetResult();
        // The view marks the voice in use; a success banner could move another control while the user clicks it.
        return IntentAnswer.Yes;
    }

    private static IntentAnswer ChooseTheme(Intent intent, SettingsStore settings)
    {
        if (intent.Arguments.Count != 1 || !ThemeChoiceNames.TryParse(intent.Arguments.GetValueOrDefault("theme"), out var theme))
        {
            return IntentAnswer.No("Choose light, dark or matching Windows in the General view. The change was not saved.");
        }

        // The theme message confirms the choice; nothing in Directions depends on it.
        var result = settings.ChooseTheme(theme);
        return result.IsSaved ? IntentAnswer.Yes : IntentAnswer.No(result.Reason!);
    }

    private static IntentAnswer ChooseTextSize(Intent intent, SettingsStore settings)
    {
        if (intent.Arguments.Count != 1
            || !TryNonNegativeInteger(intent.Arguments.GetValueOrDefault("textSize") ?? "", out var percent)
            || !TextSizes.TryParse(percent, out var size))
        {
            return IntentAnswer.No("Choose 100%, 125% or 150% in the General view. The change was not saved.");
        }

        // The view's text size confirms the choice, and the window zooms only once it is saved; nothing in Directions depends on it.
        var result = settings.ChooseTextSize(size);
        return result.IsSaved ? IntentAnswer.Yes : IntentAnswer.No(result.Reason!);
    }

    private static IntentAnswer SetCloseToTray(Intent intent, SettingsStore settings)
    {
        if (intent.Arguments.Count != 1 || !TryBoolean(intent.Arguments.GetValueOrDefault("value") ?? "", out var on))
        {
            return IntentAnswer.No("Keep running when I close the window needs on or off. The change was not saved.");
        }

        // The view confirms the choice, and the window closes by it only once it is saved; nothing in Directions depends on it.
        var result = settings.SetCloseToTray(on);
        return result.IsSaved ? IntentAnswer.Yes : IntentAnswer.No(result.Reason!);
    }

    private static IntentAnswer ClearHotkey(Intent intent, SettingsStore settings)
    {
        if (intent.Arguments.Count != 1 || !HotkeyMessages.TryParseAction(intent.Arguments.GetValueOrDefault("hotkey"), out var action))
        {
            return IntentAnswer.No("Choose a hotkey from the Hotkeys & sounds view. The change was not saved.");
        }

        // Settings refuses clearing push-to-talk or pass-through and leaves the document as it was.
        var result = settings.ClearHotkey(action);
        return result.IsSaved ? new(true, $"The {HotkeyMessages.Label(action)} hotkey is no longer assigned.") : IntentAnswer.No(result.Reason!);
    }

    private void RegisterSettingsAppliedByDirections(SettingsStore settings, DirectionsPart directions)
    {
        Register<OutgoingCaptureStyle>("set-outgoing-capture-style", "Capture style", OutgoingCaptureStyleNames.TryParse,
            settings.SetOutgoingCaptureStyle);
        Register<int>("set-open-mic-pause", "Open mic pause length", TryNonNegativeInteger, settings.SetOpenMicPauseMilliseconds);
        Register<int>("set-open-mic-maximum", "Open mic maximum utterance length", TryNonNegativeInteger, settings.SetOpenMicMaximumMilliseconds);
        Register<OpenMicSensitivity>("set-open-mic-sensitivity", "Open mic sensitivity", OpenMicSensitivities.TryParse, settings.SetOpenMicSensitivity);
        Register<double>(OutgoingVoiceVolumeName, "Translated voice volume", TryVolume, settings.SetOutgoingVoiceVolume);
        Register<double>("set-outgoing-original-volume", "Your mic in the call", TryVolume, settings.SetOutgoingOriginalVolume);
        Register<double>("set-monitor-volume", "Hear the translation", TryVolume, settings.SetMonitorVolume);
        Register<int?>("set-outgoing-lag-limit", "Lag limit", TryLagLimit, settings.SetOutgoingLagLimitMilliseconds);
        Register<int>("set-recent-conversation-length", "Conversation memory length", TryNonNegativeInteger, settings.SetRecentConversationLength);
        // Labelled as the Sounds card on Hotkeys & sounds names them.
        Register<bool>("set-mode-sounds-silenced", "Mode & cancel cues", TryBoolean, settings.SetModeSoundsSilenced);
        Register<bool>("set-sound-effects-silenced", "Sound effects", TryBoolean, settings.SetSoundEffectsSilenced);
        Register<bool>("set-press-sound-silenced", "Push-to-talk outside Translating", TryBoolean, settings.SetPressSoundSilenced);
        Register<bool>("set-warning-sounds-silenced", "Warnings & failures", TryBoolean, settings.SetWarningSoundsSilenced);
        handlers.Add("set-cue-volume", intent =>
        {
            // Only a save that changed the volume previews it: not an equal value, a refusal, startup, or an import (G23, G30).
            var before = settings.Current.CueVolume;
            var answer = SaveAndApplySetting<double>(intent, "Cue volume", TryVolume, settings.SetCueVolume, directions);
            if (answer.Accepted && settings.Current.CueVolume != before)
            {
                directions.PreviewCueVolume();
            }

            return answer;
        });
        Register<bool>("set-push-to-talk-taps-cancel", "Tap twice to cancel", TryBoolean, settings.SetPushToTalkTapsCancel);
        Register<double>("set-incoming-voice-volume", "Incoming translated voice volume", TryVolume, settings.SetIncomingVoiceVolume);
        Register<VoiceSpeed>("set-outgoing-voice-speed", "Outgoing voice speed", VoiceSpeeds.TryParse, settings.SetOutgoingVoiceSpeed);
        Register<VoiceSpeed>("set-incoming-voice-speed", "Incoming voice speed", VoiceSpeeds.TryParse, settings.SetIncomingVoiceSpeed);
        Register<int>("set-incoming-pause", "Incoming pause length", TryNonNegativeInteger, settings.SetIncomingPauseMilliseconds);
        Register<int>("set-incoming-maximum", "Incoming maximum utterance length", TryNonNegativeInteger, settings.SetIncomingMaximumMilliseconds);
        Register<int?>("set-incoming-lag-limit", "Incoming lag limit", TryLagLimit, settings.SetIncomingLagLimitMilliseconds);
        Register<bool>("set-listening", "Listening", TryBoolean, settings.SetListening);

        void Register<T>(string name, string label, TrySettingValue<T> parse, Func<T, SettingsResult> save) =>
            handlers.Add(name, intent => SaveAndApplySetting(intent, label, parse, save, directions));
    }

    private static IntentAnswer SaveAndApplySetting<T>(
        Intent intent, string label, TrySettingValue<T> parse, Func<T, SettingsResult> save, DirectionsPart directions)
    {
        if (intent.Arguments.Count != 1 || !intent.Arguments.TryGetValue("value", out var value) || !parse(value, out var parsed))
        {
            return IntentAnswer.No($"{label} needs a valid value. The change was not saved.");
        }

        var result = save(parsed);
        if (!result.IsSaved)
        {
            return IntentAnswer.No(result.Reason!);
        }

        directions.Drained().GetAwaiter().GetResult();
        // The view confirms the value. A success banner could move another control while the user clicks it.
        return IntentAnswer.Yes;
    }

    // NumberStyles.None still allows trailing nulls. The intent takes a string of digits.
    private static bool TryNonNegativeInteger(string value, out int parsed) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out parsed) && !value.Contains('\0');

    // "none" is G27's setting without a limit; any other value is milliseconds, which Settings' rule bounds.
    private static bool TryLagLimit(string value, out int? parsed)
    {
        parsed = null;
        if (value == "none")
        {
            return true;
        }

        if (!TryNonNegativeInteger(value, out var milliseconds))
        {
            return false;
        }

        parsed = milliseconds;
        return true;
    }

    private static bool TryBoolean(string value, out bool parsed)
    {
        parsed = value == "true";
        return parsed || value == "false";
    }

    private static bool TryVolume(string value, out double parsed) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed);

    private delegate bool TrySettingValue<T>(string value, out T parsed);

    private sealed record RequestedSave(Func<IntentAnswer> Save, TaskCompletionSource<IntentAnswer> Answer);
}
