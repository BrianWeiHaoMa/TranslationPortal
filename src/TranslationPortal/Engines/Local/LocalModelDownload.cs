using System.Security.Cryptography;

namespace TranslationPortal.Engines;

/// <summary>Why a download ended without every file: one sentence for the window, naming the network, a mismatch, or the disk.</summary>
internal sealed class LocalModelDownloadFailure(string sentence) : Exception(sentence)
{
    internal const string Network = "The models could not be downloaded because the network or the download server failed.";
    internal const string Mismatch = "A downloaded model file did not match the expected file, so it was not kept.";
    internal const string Disk = "The models could not be saved to the disk.";
}

/// <summary>Fetches one manifest file under a temporary name and gives it its final name once its SHA-256 matches (State Models).</summary>
internal static class LocalModelDownload
{
    private const int BufferBytes = 1 << 16;

    // A body that stops arriving ends the download as a network failure rather than holding it open for ever.
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(30);

    /// <summary>Reports 0 once the temporary file exists, then each count of bytes written; returns once the file stands under its final name.</summary>
    internal static async Task FetchAsync(LocalModelFile file, string folder, LocalModelManifest manifest,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send, Action<long> written, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, file.Address);
        using var response = await Network(() => LocalModelTransport.SendAsync(request, manifest, cancel, send), cancel).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Network);
        }

        using var body = await Network(() => response.Content.ReadAsStreamAsync(cancel), cancel).ConfigureAwait(false);
        // A unique name: a temporary file a killed run still holds open never blocks the next download.
        var temporary = Path.Combine(folder, $"{file.StoredName}.{Guid.NewGuid():N}{LocalModelManifest.TemporaryEnding}");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var output = Disk(() => new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferBytes));
        try
        {
            written(0);
            var buffer = new byte[BufferBytes];
            long total = 0;
            while (await ReadAsync(body, buffer, cancel).ConfigureAwait(false) is var count and > 0)
            {
                total += count;
                if (total > file.Size)
                {
                    throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Mismatch);
                }

                hash.AppendData(buffer, 0, count);
                Disk(() => output.Write(buffer, 0, count));
                written(total);
            }

            if (total != file.Size || Convert.ToHexStringLower(hash.GetHashAndReset()) != file.Sha256)
            {
                throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Mismatch);
            }
        }
        finally
        {
            // An interrupted file keeps its temporary name; the next download or a removal deletes it.
            Disk(output.Dispose);
        }

        // A cancel that arrived with the last bytes still leaves the engine not ready.
        cancel.ThrowIfCancellationRequested();
        Disk(() => File.Move(temporary, Path.Combine(folder, file.StoredName)));
    }

    private static async Task<int> ReadAsync(Stream body, byte[] buffer, CancellationToken cancel)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stall.CancelAfter(StallLimit);
        return await Network(() => body.ReadAsync(buffer, stall.Token).AsTask(), cancel).ConfigureAwait(false);
    }

    private static async Task<T> Network<T>(Func<Task<T>> operation, CancellationToken cancel)
    {
        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (Exception error) when (error is HttpRequestException or IOException ||
            (error is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Network);
        }
    }

    private static void Disk(Action operation) => Disk<object?>(() =>
    {
        operation();
        return null;
    });

    private static T Disk<T>(Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Disk);
        }
    }
}
