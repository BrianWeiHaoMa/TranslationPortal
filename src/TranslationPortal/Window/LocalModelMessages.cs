using System.Text.Json.Nodes;
using TranslationPortal.Engines;

namespace TranslationPortal.Window;

/// <summary>The <c>local-models</c> message to the page (State Models, G2, P5), beside <see cref="WindowMessages"/>.</summary>
internal static class LocalModelMessages
{
    /// <summary>
    /// The local models as their store says: ready, anything on the disk, the manifest's total, the bytes arrived while a
    /// download runs (otherwise null), the bytes kept on the disk while none runs (otherwise null), the bytes free on
    /// their drive while none runs (otherwise, or when Windows cannot say, null), whether a removal is running, the last
    /// failure with what to do, and where the last load that served placed the models (<c>graphics-card</c>,
    /// <c>processor-card-failed</c>, <c>processor-no-card</c>), null before any did.
    /// </summary>
    internal static string State(LocalModelIntents models)
    {
        var state = models.State;
        // Read only between downloads: a running one says its own arrival, and is not made to wait on the disk.
        var between = state.ArrivedBytes is null;
        return State(state, models.IsRemoving, between ? models.KeptBytes : null, models.RunningOn, between ? models.FreeBytes : null);
    }

    internal static string State(LocalModelsState state, bool removing, long? keptBytes, LocalModelsHardware? runningOn, long? freeBytes) =>
        new JsonObject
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
            ["failure"] = state.Failure is null ? null : new JsonObject
            {
                ["text"] = state.Failure,
                ["action"] = Action(state.Failure),
            },
        }.ToJsonString();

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
