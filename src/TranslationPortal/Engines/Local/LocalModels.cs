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
    private const long ProgressStep = 1 << 20;
    private readonly object gate = new();
    private readonly SemaphoreSlim removals = new(1);
    private readonly string folder;
    private readonly LocalModelManifest manifest;
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send;
    private LocalModelsState state;
    private CancellationTokenSource? downloadCancel;
    private Task download = Task.CompletedTask;
    private Task telling = Task.CompletedTask;
    private bool removing;
    private bool closed;

    private LocalModels(string folder, LocalModelManifest manifest,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send)
    {
        this.folder = folder;
        this.manifest = manifest;
        this.send = send;
        // Presence alone: nothing is read or hashed at open.
        state = Read(arrived: null, failure: null);
    }

    public static LocalModels Open(string dataFolder) => Open(dataFolder, LocalModelManifest.BuiltIn, null);

    // Offline checks supply a manifest of small files and the replies to its addresses.
    internal static LocalModels Open(string dataFolder, LocalModelManifest manifest,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send) =>
        new(Path.Combine(Path.GetFullPath(dataFolder), "models"), manifest, send);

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
    /// The bytes of the manifest's files present under their final names, each verified before it was renamed (State
    /// Models): what a stopped download keeps, never a temporary file the next download deletes.
    /// </summary>
    public long KeptBytes => PresentBytes();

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

    /// <summary>Starts downloading the files not yet present. False while one runs, during a removal, when ready, or once closed.</summary>
    public bool StartDownload()
    {
        lock (gate)
        {
            if (closed || removing || downloadCancel is not null || state.IsReady)
            {
                return false;
            }

            var cancel = new CancellationTokenSource();
            downloadCancel = cancel;
            Publish(Read(arrived: PresentBytes(), failure: null));
            download = Task.Run(() => RunAsync(cancel.Token));
            return true;
        }
    }

    /// <summary>Ends a running download; the file it was writing keeps its temporary name.</summary>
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

            var arrived = PresentBytes();
            Progress(arrived, reread: true);
            foreach (var file in manifest.Files)
            {
                if (File.Exists(PathOf(file)))
                {
                    continue;
                }

                var reported = 0L;
                await LocalModelDownload.FetchAsync(file, folder, manifest, send, written =>
                {
                    if (written == 0)
                    {
                        // The temporary file now exists: what is on the disk changed.
                        Progress(arrived, reread: true);
                    }
                    else if (written - reported >= ProgressStep)
                    {
                        reported = written;
                        Progress(arrived + written, reread: false);
                    }
                }, cancel).ConfigureAwait(false);
                arrived += file.Size;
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

    private long PresentBytes() => manifest.Files.Where(file => File.Exists(PathOf(file))).Sum(file => file.Size);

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

    // Temporary files, and files of an earlier build's manifest, give their disk space back before a download.
    private bool TryDeleteLeftovers()
    {
        try
        {
            Directory.CreateDirectory(folder);
            var kept = manifest.Files.Select(PathOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var leftover in Directory.EnumerateFiles(folder).Where(path => !kept.Contains(path)).ToList())
            {
                // One a killed run still holds open is left for a removal; temporary names are unique.
                TryDelete(leftover);
            }

            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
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

            return Directory.EnumerateFiles(folder).ToList().Aggregate(true, (removed, file) => TryDelete(file) && removed);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool TryDelete(string path)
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
}
