using System.Text.Json.Nodes;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>The <c>local-models</c> message to the page (State Models, G1, G2, P3, P5), beside <see cref="WindowMessages"/>.</summary>
internal static class LocalModelMessages
{
    /// <summary>
    /// The local engine's model sets and processing. The top-level fields say the set in use, as before there were sets:
    /// ready, anything on the disk, its manifest's total, the bytes arrived while its own download runs (otherwise null), the
    /// bytes kept and the bytes free on the drive while no download runs (otherwise, or when Windows cannot say, null),
    /// whether a removal is running, its last failure with what to do, and where the last load that served placed the
    /// models. Beside them: every set (<c>sets</c>, each as <see cref="Set"/> says), the set in use (<c>activeSet</c>), the
    /// set recommended for this PC (<c>recommendedSet</c>), the graphics that recommendation was read from
    /// (<c>graphics</c>), the set a running download targets (<c>downloadingSet</c>), the latest download attempt and how
    /// it ended (<c>download</c>), why a verified download did not become this PC's set (<c>saveRefusal</c>), and the
    /// processing policy (<c>compute</c>).
    /// </summary>
    internal static string State(LocalModelIntents intents)
    {
        var models = intents.Models;
        var active = models.Active;
        var state = models.StateOf(active);
        var attempt = models.Download;
        var downloading = attempt is { Outcome: null } ? attempt.Target : null;
        // Read only between downloads: a running one says its own arrival, and is not made to wait on the disk. The set in
        // use says its kept bytes and the free space while its own download is not running, as before there were sets.
        var between = downloading is null;
        var activeBetween = state.ArrivedBytes is null;
        var compute = intents.Compute;
        var message = Legacy(
            state, intents.IsRemoving, activeBetween ? models.KeptBytesOf(active) : null, compute.LastLoad, activeBetween ? models.FreeBytes : null);
        message["activeSet"] = active.Id;
        message["recommendedSet"] = intents.RecommendedSet?.Id;
        message["graphics"] = Graphics(intents.Graphics);
        message["downloadingSet"] = downloading?.Id;
        message["download"] = attempt is null ? null : new JsonObject { ["set"] = attempt.Target.Id, ["outcome"] = OutcomeName(attempt.Outcome) };
        message["saveRefusal"] = intents.SaveRefusal;
        message["sets"] = new JsonArray([.. models.Sets.Select(set => Set(models, set, between))]);
        message["compute"] = new JsonObject
        {
            ["preference"] = compute.Preference == LocalProcessing.ProcessorOnly ? LocalModelIntents.ProcessorOnlyValue : LocalModelIntents.AutomaticValue,
            ["lastLoad"] = TranscriptStepMessages.HardwareName(compute.LastLoad),
            ["canRetryCard"] = compute.CanRetryCard,
            ["retryArmed"] = compute.RetryArmed,
            ["reloadPending"] = compute.ReloadPending,
        };
        return message.ToJsonString();
    }

    /// <summary>The message of one set's state alone, as before there were sets, for the page's checks.</summary>
    internal static string State(LocalModelsState state, bool removing, long? keptBytes, LocalModelsHardware? runningOn, long? freeBytes) =>
        Legacy(state, removing, keptBytes, runningOn, freeBytes).ToJsonString();

    private static JsonObject Legacy(LocalModelsState state, bool removing, long? keptBytes, LocalModelsHardware? runningOn, long? freeBytes) => new()
    {
        ["type"] = WindowMessages.LocalModelsType,
        ["ready"] = state.IsReady,
        ["onDisk"] = state.IsOnDisk,
        ["totalBytes"] = state.TotalBytes,
        ["arrivedBytes"] = state.ArrivedBytes,
        ["keptBytes"] = keptBytes,
        ["freeBytes"] = freeBytes,
        ["removing"] = removing,
        ["runningOn"] = TranscriptStepMessages.HardwareName(runningOn),
        ["failure"] = Failure(state.Failure),
    };

    /// <summary>
    /// One set: its id, name and reference hardware (P5), ready, anything on the disk, its total, the bytes arrived while
    /// its download runs, and, while no download runs, the bytes a download would keep and a removal would delete (otherwise
    /// null), and its last failure with what to do.
    /// </summary>
    private static JsonObject Set(LocalModels models, LocalModelSet set, bool between)
    {
        var state = models.StateOf(set);
        return new JsonObject
        {
            ["id"] = set.Id,
            ["name"] = set.Name,
            ["referenceHardware"] = set.ReferenceHardware,
            ["ready"] = state.IsReady,
            ["onDisk"] = state.IsOnDisk,
            ["totalBytes"] = state.TotalBytes,
            ["arrivedBytes"] = state.ArrivedBytes,
            ["keptBytes"] = between ? models.KeptBytesOf(set) : null,
            ["removableBytes"] = between ? models.RemovableBytes(set) : null,
            ["failure"] = Failure(state.Failure),
        };
    }

    // The NVIDIA card the card builds would use, else the adapter with the most memory, with whether the card builds can serve on it.
    private static JsonObject? Graphics(PcGraphics? graphics)
    {
        if (graphics is null)
        {
            return null;
        }

        var shown = graphics.NvidiaCard ?? graphics.Adapters.MaxBy(adapter => adapter.DedicatedBytes);
        return new JsonObject
        {
            ["name"] = shown?.Name,
            ["dedicatedBytes"] = shown?.DedicatedBytes,
            ["nvidia"] = graphics.NvidiaCard is not null,
            ["usable"] = graphics.HasUsableNvidiaCard,
        };
    }

    private static string? OutcomeName(LocalModelDownloadOutcome? outcome) => outcome switch
    {
        LocalModelDownloadOutcome.Verified => "verified",
        LocalModelDownloadOutcome.Cancelled => "cancelled",
        LocalModelDownloadOutcome.Failed => "failed",
        _ => null,
    };

    private static JsonObject? Failure(string? failure) => failure is null ? null : new JsonObject
    {
        ["text"] = failure,
        ["action"] = Action(failure),
    };

    /// <summary>What the user does after <paramref name="failure"/>, one of the store's failure sentences.</summary>
    private static string Action(string failure) => failure switch
    {
        LocalModelDownloadFailure.Network => "Check the network connection, then download the models again.",
        LocalModelDownloadFailure.Mismatch => "Download the models again.",
        LocalModelDownloadFailure.Disk => "Free some disk space, or check that the TranslationPortal folder can be written, then download the models again.",
        LocalModelDownloadFailure.Space => "Free some space on that drive, then download the models again.",
        LocalModels.RemovalRefused => "Close any program using the model files, then remove the models again.",
        _ => "Try again.",
    };
}
