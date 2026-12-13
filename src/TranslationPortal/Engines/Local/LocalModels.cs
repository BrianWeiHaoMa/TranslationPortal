namespace TranslationPortal.Engines;

/// <summary>
/// What is said of the local models: <paramref name="IsReady"/> when every manifest file is present under its final name;
/// <paramref name="IsOnDisk"/> when any file, final or temporary, is in the models folder; the manifest's
/// <paramref name="TotalBytes"/>; while a download runs, the bytes of that total that have arrived, and otherwise null;
/// and the last failure as one sentence, or null.
/// </summary>
public sealed record LocalModelsState(bool IsReady, bool IsOnDisk, long TotalBytes, long? ArrivedBytes, string? Failure);

/// <summary>Owns the <c>models</c> folder: downloads, verifies and removes the files the manifest names. The app opens one for its data folder.</summary>
public sealed class LocalModels : IDisposable
{
    internal const string RemovalRefused = "Windows refused to remove some model files; a program may be using them.";
    internal const string NotStarted = "The download of the local models could not start.";
    private const long ProgressStep = 1 << 20;
    private readonly object gate = new();
    private readonly SemaphoreSlim removals = new(1);
    private readonly string folder;
    private readonly LocalModelManifest manifest;
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send;
    private readonly Func<string, long?> freeSpace;
    private LocalModelsState state;
    private CancellationTokenSource? downloadCancel;
    private Task download = Task.CompletedTask;
    private Task telling = Task.CompletedTask;
    private bool removing;
    private bool closed;

    private LocalModels(string folder, LocalModelManifest manifest,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send, Func<string, long?> freeSpace)
    {
        this.folder = folder;
        this.manifest = manifest;
        this.send = send;
        this.freeSpace = freeSpace;
        // Presence alone: nothing is read or hashed at open.
        state = Read(arrived: null, failure: null);
    }

    public static LocalModels Open(string dataFolder) => Open(dataFolder, LocalModelManifest.BuiltIn, null);

    // Offline checks supply a manifest of small files, the replies to its addresses and, when they say it, the free space.
    internal static LocalModels Open(string dataFolder, LocalModelManifest manifest,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send, Func<string, long?>? freeSpace = null) =>
        new(Path.Combine(Path.GetFullPath(dataFolder), "models"), manifest, send, freeSpace ?? DriveFreeBytes);

    public LocalModelsState State
    {
        get
        {
            lock (gate)
            {
                return state;
            }
        }
    }

    /// <summary>
    /// What a stopped download keeps for the next one: the bytes of the manifest's files present under their final names,
    /// each verified before it was renamed (State Models), and of each other file's partial file no longer than that file.
    /// </summary>
    public long KeptBytes => manifest.Files.Sum(KeptOf);

    /// <summary>The bytes free to this user on the drive holding the models, read now; null when Windows cannot say.</summary>
    public long? FreeBytes => freeSpace(folder);

    /// <summary>Raised at every change of <see cref="State"/>, in order, on a pool thread; never once the store is closed.</summary>
    public event Action<LocalModelsState>? Changed;

    /// <summary>Ends once the listeners have been told every change made so far; a listener's failure is not rethrown.</summary>
    internal Task Told
    {
        get
        {
            lock (gate)
            {
                return telling.ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            }
        }
    }

    /// <summary>
    /// Starts downloading the files not yet present. False while one runs, during a removal, when ready, once closed, or
    /// when the drive lacks room for the bytes still needed.
    /// </summary>
    public bool StartDownload() => TryStartDownload() is null;

    /// <summary>Starts downloading as <see cref="StartDownload"/> does: null once started, otherwise why not, in one sentence.</summary>
    internal string? TryStartDownload()
    {
        lock (gate)
        {
            if (closed || removing || downloadCancel is not null || state.IsReady)
            {
                return NotStarted;
            }

            // Judged before any request or running state: a refusal never shows a download, even for an instant. What
            // the folder holds beyond the kept bytes (an earlier build's files, a partial file too long) is deleted
            // first, so it counts as room.
            var kept = KeptBytes;
            if (freeSpace(folder) is { } free && manifest.TotalBytes - kept > free + Math.Max(0, FolderBytes() - kept))
            {
                Publish(Read(arrived: null, failure: LocalModelDownloadFailure.Space));
                return LocalModelDownloadFailure.Space;
            }

            var cancel = new CancellationTokenSource();
            downloadCancel = cancel;
            Publish(Read(arrived: kept, failure: null));
            download = Task.Run(() => RunAsync(cancel.Token));
            return null;
        }
    }

    /// <summary>Ends a running download; the file it was writing keeps its partial name and bytes for the next one.</summary>
    public void CancelDownload()
    {
        lock (gate)
        {
            downloadCancel?.Cancel();
        }
    }

    /// <summary>Ends a running download, then deletes every file in the models folder. False when Windows refused a deletion.</summary>
    public async Task<bool> RemoveAsync()
    {
        await removals.WaitAsync().ConfigureAwait(false);
        try
        {
            Task running;
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(closed, this);
                removing = true;
                downloadCancel?.Cancel();
                running = download;
            }

            await running.ConfigureAwait(false);
            var removed = DeleteEveryFile();
            lock (gate)
            {
                removing = false;
                Publish(Read(arrived: null, failure: removed ? null : RemovalRefused));
            }

            return removed;
        }
        finally
        {
            removals.Release();
        }
    }

    /// <summary>Ends a running download and waits for it to stop; nothing starts afterwards.</summary>
    public void Dispose()
    {
        Task running;
        lock (gate)
        {
            if (closed)
            {
                return;
            }

            closed = true;
            downloadCancel?.Cancel();
            running = download;
        }

        running.Wait();
    }

    private async Task RunAsync(CancellationToken cancel)
    {
        string? failure = null;
        try
        {
            if (!TryDeleteLeftovers())
            {
                throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Disk);
            }

            var arrived = KeptBytes;
            Progress(arrived, reread: true);
            foreach (var file in manifest.Files)
            {
                if (File.Exists(PathOf(file)))
                {
                    continue;
                }

                // The arrival counts this file's own bytes as the download reports them, in place of what it had kept.
                var others = arrived - KeptOf(file);
                var reported = -1L;
                await LocalModelDownload.FetchAsync(file, folder, manifest, send, written =>
                {
                    if (reported < 0 || written < reported)
                    {
                        // The partial file was opened, or started over: what is on the disk changed.
                        reported = written;
                        Progress(others + written, reread: true);
                    }
                    else if (written - reported >= ProgressStep)
                    {
                        reported = written;
                        Progress(others + written, reread: false);
                    }
                }, cancel).ConfigureAwait(false);
                arrived = others + file.Size;
                Progress(arrived, reread: true);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
        }
        catch (LocalModelDownloadFailure error)
        {
            failure = error.Message;
        }
        finally
        {
            lock (gate)
            {
                downloadCancel!.Dispose();
                downloadCancel = null;
                Publish(Read(arrived: null, failure));
            }
        }
    }

    private void Progress(long arrived, bool reread)
    {
        lock (gate)
        {
            Publish(reread ? Read(arrived, failure: null) : state with { ArrivedBytes = arrived });
        }
    }

    // Called under the gate. Listeners are told in order, off the gate and off the caller's thread, so one may call back
    // into the store, or wait on a thread that does, without a deadlock or a nested change overtaking this one.
    private void Publish(LocalModelsState next)
    {
        if (next == state)
        {
            return;
        }

        state = next;
        // The listeners of this change are those subscribed when it was made.
        var listeners = Changed?.GetInvocationList() ?? [];
        telling = telling.ContinueWith(_ => Tell(listeners, next), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private void Tell(Delegate[] listeners, LocalModelsState next)
    {
        foreach (var listener in listeners)
        {
            // A listener before this one may have closed the store.
            lock (gate)
            {
                if (closed)
                {
                    return;
                }
            }

            ((Action<LocalModelsState>)listener)(next);
        }
    }

    private LocalModelsState Read(long? arrived, string? failure) =>
        new(manifest.Files.All(file => File.Exists(PathOf(file))), IsAnythingOnDisk(), manifest.TotalBytes, arrived, failure);

    // A file's partial bytes count only while they can be the start of that file.
    private long KeptOf(LocalModelFile file)
    {
        if (File.Exists(PathOf(file)))
        {
            return file.Size;
        }

        try
        {
            var partial = new FileInfo(Path.Combine(folder, file.PartialName));
            return partial.Exists && partial.Length <= file.Size ? partial.Length : 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static long? DriveFreeBytes(string folder)
    {
        try
        {
            return new DriveInfo(Path.GetPathRoot(folder)!).AvailableFreeSpace;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Where <paramref name="file"/> stands once verified: the one path readiness, the download and the engine use.</summary>
    internal string PathOf(LocalModelFile file) => Path.Combine(folder, file.StoredName);

    /// <summary>Where the recognition model is stored, or null when the manifest names none.</summary>
    internal string? RecognitionModelPath => manifest.RecognitionModel is { } file ? PathOf(file) : null;

    internal string? TranslationModelPath => manifest.TranslationModel is { } file ? PathOf(file) : null;

    internal string? VoiceModelPath => manifest.VoiceModel is { } file ? PathOf(file) : null;

    /// <summary>Where each voice is stored, by the voice's name.</summary>
    internal IReadOnlyDictionary<string, string> VoicePaths => manifest.Voices.ToDictionary(voice => voice.Key, voice => PathOf(voice.Value));

    private bool IsAnythingOnDisk()
    {
        try
        {
            return Directory.Exists(folder) && Directory.EnumerateFiles(folder).Any();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A folder that cannot be listed may still hold files; the window then still offers removal.
            return true;
        }
    }

    // Files of an earlier build's manifest, other temporary files, and the partial file of a file already verified give
    // their disk space back before a download; the partial file of each file still needed is kept to resume from.
    private bool TryDeleteLeftovers()
    {
        try
        {
            Directory.CreateDirectory(folder);
            var kept = manifest.Files
                .Select(file => File.Exists(PathOf(file)) ? PathOf(file) : Path.Combine(folder, file.PartialName))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var leftover in Directory.EnumerateFiles(folder).Where(path => !kept.Contains(path)).ToList())
            {
                // One a killed run still holds open is left for a removal.
                LocalModelDownload.TryDelete(leftover);
            }

            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private long FolderBytes()
    {
        try
        {
            return Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles().Sum(file => file.Length) : 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private bool DeleteEveryFile()
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return true;
            }

            return Directory.EnumerateFiles(folder).ToList().Aggregate(true, (removed, file) => LocalModelDownload.TryDelete(file) && removed);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
