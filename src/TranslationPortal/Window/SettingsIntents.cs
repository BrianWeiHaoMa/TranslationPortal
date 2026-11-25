using System.Collections.Concurrent;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;

namespace TranslationPortal.Window;

/// <summary>Runs the page's saved changes in request order, away from the window and Directions threads.</summary>
internal sealed class SettingsIntents : IDisposable
{
    private readonly Dictionary<string, Func<Intent, IntentAnswer>> handlers;
    private readonly BlockingCollection<RequestedSave> requests = new();
    private readonly Thread worker;

    public SettingsIntents(SettingsStore settings, AudioRouter audio, DirectionsPart directions)
    {
        handlers = new(StringComparer.Ordinal)
        {
            ["choose-microphone"] = intent => ChooseDevice(intent, audio, AudioDevice.Microphone, "microphone", settings.ChooseMicrophone),
            ["choose-headphones"] = intent => ChooseDevice(intent, audio, AudioDevice.Headphones, "headphones", settings.ChooseHeadphones),
            ["choose-engine"] = intent => ChooseEngine(intent, settings),
            ["create-profile"] = intent => ProfileIntents.Save(intent, settings, directions, editing: false),
            ["edit-profile"] = intent => ProfileIntents.Save(intent, settings, directions, editing: true),
            ["select-profile"] = intent => ProfileIntents.ApplyToProfile(intent, settings.SelectProfile, directions, "Profile selection saved."),
            ["delete-profile"] = intent => ProfileIntents.ApplyToProfile(intent, settings.DeleteProfile, directions, "Profile deleted."),
        };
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

        var answer = new TaskCompletionSource<IntentAnswer>();
        lock (requests)
        {
            if (requests.IsAddingCompleted)
            {
                answer.SetResult(IntentAnswer.No("TranslationPortal is closing."));
            }
            else
            {
                requests.Add(new RequestedSave(intent, handler, answer));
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
                request.Answer.SetResult(request.Save(request.Intent));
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
        if (!intent.Arguments.TryGetValue("endpointId", out var id) || string.IsNullOrWhiteSpace(id))
        {
            return IntentAnswer.No($"Choose a {label} from the device list. The change was not saved.");
        }

        // Only the endpoint ID comes from the page. Validate it when this request reaches the front of the queue.
        if (audio.FindListedDevice(device, id) is not { } choice)
        {
            return IntentAnswer.No($"Windows no longer lists that choice as an available {label}. The change was not saved.");
        }

        var result = save(choice);
        return result.IsSaved ? IntentAnswer.Yes : IntentAnswer.No(result.Reason!);
    }

    private static IntentAnswer ChooseEngine(Intent intent, SettingsStore settings)
    {
        if (intent.Arguments.Count != 1 || !EngineNames.TryParse(intent.Arguments.GetValueOrDefault("engine"), out var engine))
        {
            return IntentAnswer.No("Choose an engine from the Engines view. The change was not saved.");
        }

        var result = settings.ChooseEngine(engine);
        return result.IsSaved ? new(true, "Engine choice saved.") : IntentAnswer.No(result.Reason!);
    }

    private sealed record RequestedSave(Intent Intent, Func<Intent, IntentAnswer> Save, TaskCompletionSource<IntentAnswer> Answer);
}
