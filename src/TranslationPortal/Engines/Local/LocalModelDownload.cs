using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace TranslationPortal.Engines;

/// <summary>Why a download ended without every file: one sentence for the window, naming the network, a mismatch, or the disk.</summary>
internal sealed class LocalModelDownloadFailure(string sentence) : Exception(sentence)
{
    internal const string Network = "The models could not be downloaded because the network or the download server failed.";
    internal const string Mismatch = "A downloaded model file did not match the expected file, so it was not kept.";
    internal const string Disk = "The models could not be saved to the disk.";
    internal const string Space = "The drive holding the models does not have enough free space for the rest of the download.";
}

/// <summary>
/// Fetches one manifest file into its partial file, resuming from the bytes a stopped download kept there, and gives it
/// its final name once the SHA-256 of the whole file matches (State Models).
/// </summary>
internal static class LocalModelDownload
{
    private const int BufferBytes = 1 << 16;
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;

    // A body that stops arriving ends the download as a network failure rather than holding it open for ever.
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Reports the file's bytes on the disk once its partial file is open, then as they grow, or fall back to 0 when the
    /// file starts over; returns once the file stands under its final name. A cancel, a network failure, or a full disk
    /// keeps the partial file for the next download; bytes that cannot be the file's are deleted.
    /// </summary>
    internal static async Task FetchAsync(LocalModelFile file, string folder, LocalModelManifest manifest,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send, Action<long> written, CancellationToken cancel)
    {
        var partial = new PartialFile(Path.Combine(folder, file.PartialName), Path.Combine(folder, file.StoredName));
        var discard = false;
        try
        {
            await FillAsync(file, manifest, send, partial, written, cancel).ConfigureAwait(false);
        }
        catch (LocalModelDownloadFailure error) when (error.Message == LocalModelDownloadFailure.Mismatch)
        {
            discard = true;
            throw;
        }
        finally
        {
            Disk(partial.Close);
            if (discard)
            {
                // Not the file's bytes: the next download starts it over. A refused deletion is retried before then.
                TryDelete(partial.Path);
            }
        }

        // A cancel that arrived with the last bytes still leaves the engine not ready; the next download verifies them.
        cancel.ThrowIfCancellationRequested();
        Disk(() => File.Move(partial.Path, Path.Combine(folder, file.StoredName)));
    }

    private static async Task FillAsync(LocalModelFile file, LocalModelManifest manifest,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send, PartialFile partial, Action<long> written,
        CancellationToken cancel)
    {
        // A partial file is made only once an answer brings bytes for it, so a refused request leaves nothing on the disk.
        var output = partial.OpenKept();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var kept = output is null ? 0 : await VerifyKeptAsync(output, file, hash, cancel).ConfigureAwait(false);
        if (kept < 0)
        {
            return;
        }

        if (output is not null)
        {
            written(kept);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, file.Address);
        if (kept > 0)
        {
            request.Headers.Range = new RangeHeaderValue(kept, null);
        }

        using var response = await Network(() => LocalModelTransport.SendAsync(request, manifest, cancel, send), cancel).ConfigureAwait(false);
        if (!ContinuesKept(response, kept, file) && output is not null && kept > 0)
        {
            // The server sent the whole file instead of the rest.
            kept = StartOver(output, hash);
            written(0);
        }

        using var body = await Network(() => response.Content.ReadAsStreamAsync(cancel), cancel).ConfigureAwait(false);
        if (output is null)
        {
            output = partial.Create();
            written(0);
        }

        Disk(() => output.Seek(kept, SeekOrigin.Begin));
        var buffer = new byte[BufferBytes];
        var total = kept;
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

        if (total != file.Size || !Matches(hash, file))
        {
            throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Mismatch);
        }
    }

    /// <summary>
    /// The kept bytes a request continues from, their hash taken into <paramref name="hash"/>: the whole file is verified
    /// from its first byte, never only what arrives in this attempt. 0 when they cannot be the file's start, and -1 when
    /// they are the whole file and match.
    /// </summary>
    private static async Task<long> VerifyKeptAsync(FileStream output, LocalModelFile file, IncrementalHash hash, CancellationToken cancel)
    {
        var kept = Disk(() => output.Length);
        if (kept > file.Size)
        {
            return StartOver(output, hash);
        }

        if (kept == 0)
        {
            return 0;
        }

        await HashKeptAsync(output, kept, hash, cancel).ConfigureAwait(false);
        if (kept < file.Size)
        {
            return kept;
        }

        return Matches(hash, file) ? -1 : StartOver(output, hash);
    }

    /// <summary>
    /// True when <paramref name="response"/> continues exactly the kept bytes to the file's end, false when it brings the
    /// whole file; throws for a failure, or for bytes that cannot follow the kept ones.
    /// </summary>
    private static bool ContinuesKept(HttpResponseMessage response, long kept, LocalModelFile file)
    {
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
        {
            throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Mismatch);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Network);
        }

        if (response.StatusCode != HttpStatusCode.PartialContent)
        {
            return false;
        }

        if (kept == 0 || response.Content.Headers.ContentRange is not { Unit: "bytes", From: var from, To: var to, Length: var length } ||
            from != kept || to != file.Size - 1 || length != file.Size)
        {
            throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Mismatch);
        }

        return true;
    }

    /// <summary>
    /// The one partial file of a manifest file, or, while an earlier unclosed store still holds it, a file of this
    /// download's own that starts at byte 0 and that the next download deletes.
    /// </summary>
    private sealed class PartialFile(string path, string stored)
    {
        private FileStream? output;

        public string Path { get; private set; } = path;

        /// <summary>The partial file a stopped download kept, open; null when there is none.</summary>
        public FileStream? OpenKept() => File.Exists(Path) ? Open(FileMode.Open) : null;

        public FileStream Create() => Open(FileMode.CreateNew);

        public void Close() => output?.Dispose();

        private FileStream Open(FileMode mode)
        {
            try
            {
                return output = new FileStream(Path, mode, FileAccess.ReadWrite, FileShare.None, BufferBytes);
            }
            catch (IOException error) when ((error.HResult & 0xFFFF) is ErrorSharingViolation or ErrorLockViolation)
            {
                Path = $"{stored}.{Guid.NewGuid():N}{LocalModelManifest.TemporaryEnding}";
                return Disk(() => output = new FileStream(Path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferBytes));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Disk);
            }
        }
    }

    private static async Task HashKeptAsync(FileStream output, long kept, IncrementalHash hash, CancellationToken cancel)
    {
        Disk(() => output.Seek(0, SeekOrigin.Begin));
        var buffer = new byte[BufferBytes];
        var left = kept;
        while (left > 0)
        {
            var count = await DiskAsync(() => output.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), cancel).AsTask()).ConfigureAwait(false);
            if (count == 0)
            {
                throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Disk);
            }

            hash.AppendData(buffer, 0, count);
            left -= count;
        }
    }

    // The file starts over from byte 0; the hash, emptied, starts over with it.
    private static long StartOver(FileStream output, IncrementalHash hash)
    {
        Disk(() => output.SetLength(0));
        hash.GetHashAndReset();
        return 0;
    }

    private static bool Matches(IncrementalHash hash, LocalModelFile file) => Convert.ToHexStringLower(hash.GetHashAndReset()) == file.Sha256;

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

    /// <summary>Deletes <paramref name="path"/>; false when Windows refused, as for a file a program holds open.</summary>
    internal static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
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

    private static async Task<T> DiskAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return await operation().ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Disk);
        }
    }
}
