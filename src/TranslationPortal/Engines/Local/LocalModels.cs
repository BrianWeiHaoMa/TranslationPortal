namespace TranslationPortal.Engines;

/// <summary>
/// What is said of a set of local models: <paramref name="IsReady"/> when every manifest file is present under its final name;
/// <paramref name="IsOnDisk"/> when removing the set would delete any file, final or temporary, from the models folder; the manifest's
/// <paramref name="TotalBytes"/>; while a download runs, the bytes of that total that have arrived, and otherwise null;
/// and the last failure as one sentence, or null.
/// </summary>
public sealed record LocalModelsState(bool IsReady, bool IsOnDisk, long TotalBytes, long? ArrivedBytes, string? Failure);

/// <summary>How a download attempt ended: every file verified, cancelled, or failed.</summary>
internal enum LocalModelDownloadOutcome
{
    Verified,
    Cancelled,
    Failed,
}

/// <summary>The latest download attempt: the set it targets, and how it ended, or null while it runs.</summary>
internal sealed record LocalModelDownloadAttempt(LocalModelSet Target, LocalModelDownloadOutcome? Outcome);

/// <summary>
/// Owns the <c>models</c> folder: downloads, verifies and removes the files of each model set it serves, over files the
/// sets share (State Models). <see cref="State"/> says the active set; a download or removal of another set leaves it
/// as its own files make it. The app opens one for its data folder.
/// </summary>
public sealed class LocalModels : IDisposable
{
    internal const string RemovalRefused = "Windows refused to remove some model files; a program may be using them.";
    internal const string NotStarted = "The download of the local models could not start.";
    private const long ProgressStep = 1 << 20;
    private readonly object gate = new();
    private readonly SemaphoreSlim removals = new(1);
    private readonly string folder;
    private readonly IReadOnlyList<LocalModelSet> sets;
    private readonly LocalModelFolder files;
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send;
    private readonly Func<string, long?> freeSpace;
    private readonly Dictionary<LocalModelSet, LocalModelsState> states = [];
    private LocalModelSet active;
    private LocalModelDownloadAttempt? attempt;
    private CancellationTokenSource? downloadCancel;
    private Task download = Task.CompletedTask;
    private Task telling = Task.CompletedTask;
    private bool removing;
    private bool closed;

    private LocalModels(string folder, IReadOnlyList<LocalModelSet> sets, LocalModelSet active,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send, Func<string, long?> freeSpace)
    {
        if (sets.Count == 0 || !sets.Contains(active))
        {
            throw new ArgumentException("The active set is one of the sets.", nameof(active));
        }

        this.folder = folder;
        this.sets = sets;
        files = new LocalModelFolder(folder, sets);
        this.active = active;
        this.send = send;
        this.freeSpace = freeSpace;
        // Presence alone: nothing is read or hashed at open.
        foreach (var set in sets)
        {
            states[set] = Read(set, arrived: null, failure: null);
        }
    }

    // High quality, the set an earlier build downloaded, until the start applies this PC's set (State: Startup on this PC).
    public static LocalModels Open(string dataFolder) => Open(dataFolder, LocalModelPresets.All, LocalModelPresets.HighQuality, null);

    // Offline checks supply a manifest of small files, the replies to its addresses and, when they say it, the free space.
    internal static LocalModels Open(string dataFolder, LocalModelManifest manifest,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send, Func<string, long?>? freeSpace = null)
    {
        var only = new LocalModelSet("only", "Only", "", manifest);
        return Open(dataFolder, [only], only, send, freeSpace);
    }

    internal static LocalModels Open(string dataFolder, IReadOnlyList<LocalModelSet> sets, LocalModelSet active,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? send, Func<string, long?>? freeSpace = null) =>
        new(Path.Combine(Path.GetFullPath(dataFolder), "models"), sets, active, send, freeSpace ?? DriveFreeBytes);

    /// <summary>What is said of the active set.</summary>
    public LocalModelsState State
    {
        get
        {
            lock (gate)
            {
                return states[active];
            }
        }
    }

    /// <summary>The sets this store serves, in the order the window lists them.</summary>
    internal IReadOnlyList<LocalModelSet> Sets => sets;

    /// <summary>The set this store serves under <paramref name="id"/>, or null when it serves none by that id.</summary>
    internal LocalModelSet? Named(string? id) => sets.SingleOrDefault(set => set.Id == id);

    /// <summary>The set the engine serves from, whose state <see cref="State"/> and <see cref="Changed"/> say.</summary>
    internal LocalModelSet Active
    {
        get
        {
            lock (gate)
            {
                return active;
            }
        }
    }

    /// <summary>The latest download attempt and how it ended; null before the first.</summary>
    internal LocalModelDownloadAttempt? Download
    {
        get
        {
            lock (gate)
            {
                return attempt;
            }
        }
    }

    /// <summary>What is said of <paramref name="set"/>.</summary>
    internal LocalModelsState StateOf(LocalModelSet set)
    {
        lock (gate)
        {
            return states[set];
        }
    }

    /// <summary>
    /// What a stopped download of the active set keeps for the next one: the bytes of its files present under their final
    /// names, each verified before it was renamed (State Models), and of each other file's partial file no longer than that file.
    /// </summary>
    public long KeptBytes => KeptBytesOf(Active);

    /// <summary>What a stopped download of <paramref name="set"/> keeps for the next one, as <see cref="KeptBytes"/> says of the active set.</summary>
    internal long KeptBytesOf(LocalModelSet set) => files.KeptBytes(set);

    /// <summary>The exact bytes <see cref="RemoveAsync(LocalModelSet)"/> would delete for <paramref name="set"/>, read now.</summary>
    internal long RemovableBytes(LocalModelSet set) => Listed(() => files.RemovableBytes(set), 0);

    /// <summary>The bytes free to this user on the drive holding the models, read now; null when Windows cannot say.</summary>
    public long? FreeBytes => freeSpace(folder);

    /// <summary>Raised at every change of <see cref="State"/>, in order, on a pool thread; never once the store is closed.</summary>
    public event Action<LocalModelsState>? Changed;

    /// <summary>
    /// Raised, in the same order as <see cref="Changed"/>, at every change of any set's state, the active set or the
    /// download attempt, with the set changed.
    /// </summary>
    internal event Action<LocalModelSet>? SetChanged;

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
    /// Starts downloading the active set's files not yet present. False while one runs, during a removal, when ready,
    /// once closed, or when the drive lacks room for the bytes still needed.
    /// </summary>
    public bool StartDownload() => TryStartDownload() is null;

    /// <summary>Starts downloading as <see cref="StartDownload"/> does: null once started, otherwise why not, in one sentence.</summary>
    internal string? TryStartDownload() => TryStartDownload(Active);

    /// <summary>
    /// Starts downloading <paramref name="target"/>'s files not yet present, whichever set is active: null once started,
    /// otherwise why not, in one sentence. Another set's files, ready or partly downloaded, are kept and never counted as room.
    /// </summary>
    internal string? TryStartDownload(LocalModelSet target)
    {
        lock (gate)
        {
            if (closed || removing || downloadCancel is not null || states[target].IsReady)
            {
                return NotStarted;
            }

            // Judged before any request or running state: a refusal never shows a download, even for an instant. Only
            // what the download deletes or starts over first counts as room.
            var kept = files.KeptBytes(target);
            if (freeSpace(folder) is { } free && target.Manifest.TotalBytes - kept > free + Listed(() => files.ReclaimableBytes(target), 0))
            {
                Publish(target, Read(target, arrived: null, failure: LocalModelDownloadFailure.Space));
                return LocalModelDownloadFailure.Space;
            }

            var cancel = new CancellationTokenSource();
            downloadCancel = cancel;
            attempt = new(target, null);
            Publish(target, Read(target, arrived: kept, failure: null), force: true);
            download = Task.Run(() => RunAsync(target, cancel.Token));
            return null;
        }
    }

    /// <summary>
    /// Makes <paramref name="set"/> the one the engine serves from: <see cref="State"/> says it from now on, and the
    /// listeners are told it, unless it already is.
    /// </summary>
    internal void Activate(LocalModelSet set)
    {
        lock (gate)
        {
            if (!states.ContainsKey(set))
            {
                throw new ArgumentException("The set is not one this store serves.", nameof(set));
            }

            if (active == set)
            {
                return;
            }

            active = set;
            Publish(set, states[set], force: true);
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

    /// <summary>Ends a running download, then deletes the active set's files as <see cref="RemoveAsync(LocalModelSet)"/> does.</summary>
    public Task<bool> RemoveAsync() => RemoveAsync(Active);

    /// <summary>
    /// Ends a running download, then deletes <paramref name="set"/>'s files except those another set shares and still
    /// claims, and every file no set keeps: exactly <see cref="RemovableBytes"/>. False when Windows refused a deletion.
    /// </summary>
    internal async Task<bool> RemoveAsync(LocalModelSet set)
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
            var removed = Listed(() => files.Removable(set).Aggregate(true, (removed, file) => LocalModelDownload.TryDelete(file) && removed), false);
            lock (gate)
            {
                removing = false;
                foreach (var each in sets)
                {
                    Publish(each, Read(each, arrived: null, failure: each == set && !removed ? RemovalRefused : null));
                }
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

    private async Task RunAsync(LocalModelSet target, CancellationToken cancel)
    {
        string? failure = null;
        var outcome = LocalModelDownloadOutcome.Verified;
        try
        {
            if (!TryDeleteLeftovers())
            {
                throw new LocalModelDownloadFailure(LocalModelDownloadFailure.Disk);
            }

            var arrived = files.KeptBytes(target);
            Progress(target, arrived, reread: true);
            foreach (var file in target.Manifest.Files)
            {
                if (File.Exists(PathOf(file)))
                {
                    continue;
                }

                // The arrival counts this file's own bytes as the download reports them, in place of what it had kept.
                var others = arrived - files.KeptOf(file);
                var reported = -1L;
                await LocalModelDownload.FetchAsync(file, folder, target.Manifest, send, written =>
                {
                    if (reported < 0 || written < reported)
                    {
                        // The partial file was opened, or started over: what is on the disk changed.
                        reported = written;
                        Progress(target, others + written, reread: true);
                    }
                    else if (written - reported >= ProgressStep)
                    {
                        reported = written;
                        Progress(target, others + written, reread: false);
                    }
                }, cancel).ConfigureAwait(false);
                arrived = others + file.Size;
                Progress(target, arrived, reread: true);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            outcome = LocalModelDownloadOutcome.Cancelled;
        }
        catch (LocalModelDownloadFailure error)
        {
            failure = error.Message;
            outcome = LocalModelDownloadOutcome.Failed;
        }
        finally
        {
            lock (gate)
            {
                downloadCancel!.Dispose();
                downloadCancel = null;
                attempt = new(target, outcome);
                // Every set is read again: the download's files may be another set's shared files too. The target is
                // told even unchanged, with the attempt's end.
                foreach (var set in sets)
                {
                    Publish(set, Read(set, arrived: null, set == target ? failure : states[set].Failure), force: set == target);
                }
            }
        }
    }

    private void Progress(LocalModelSet target, long arrived, bool reread)
    {
        lock (gate)
        {
            Publish(target, reread ? Read(target, arrived, failure: null) : states[target] with { ArrivedBytes = arrived });
        }
    }

    // Called under the gate. Listeners are told in order, off the gate and off the caller's thread, so one may call back
    // into the store, or wait on a thread that does, without a deadlock or a nested change overtaking this one. An
    // unchanged state tells nothing unless forced: the active set or the download attempt changed with it.
    private void Publish(LocalModelSet set, LocalModelsState next, bool force = false)
    {
        if (next == states[set] && !force)
        {
            return;
        }

        states[set] = next;
        // The listeners of this change are those subscribed when it was made.
        var listeners = set == active ? Changed?.GetInvocationList() ?? [] : [];
        var setListeners = SetChanged?.GetInvocationList() ?? [];
        telling = telling.ContinueWith(_ => Tell(listeners, setListeners, set, next), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private void Tell(Delegate[] listeners, Delegate[] setListeners, LocalModelSet set, LocalModelsState next)
    {
        // A change of a set made before another set became active no longer says the active set.
        lock (gate)
        {
            if (set != active)
            {
                listeners = [];
            }
        }

        foreach (var listener in listeners.Select(listener => (Action)(() => ((Action<LocalModelsState>)listener)(next)))
            .Concat(setListeners.Select(listener => (Action)(() => ((Action<LocalModelSet>)listener)(set)))))
        {
            // A listener before this one may have closed the store.
            lock (gate)
            {
                if (closed)
                {
                    return;
                }
            }

            listener();
        }
    }

    private LocalModelsState Read(LocalModelSet set, long? arrived, string? failure) =>
        new(files.IsReady(set), Listed(() => files.Removable(set).Count > 0, true), set.Manifest.TotalBytes, arrived, failure);

    // A folder that cannot be listed may still hold files; the window then still offers removal.
    private static T Listed<T>(Func<T> read, T unlisted)
    {
        try
        {
            return read();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return unlisted;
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
    internal string PathOf(LocalModelFile file) => files.PathOf(file);

    /// <summary>Where the active set's recognition model is stored, or null when its manifest names none.</summary>
    internal string? RecognitionModelPath => Active.Manifest.RecognitionModel is { } file ? PathOf(file) : null;

    internal string? TranslationModelPath => Active.Manifest.TranslationModel is { } file ? PathOf(file) : null;

    internal string? VoiceModelPath => Active.Manifest.VoiceModel is { } file ? PathOf(file) : null;

    /// <summary>Where each of the active set's voices is stored, by the voice's name.</summary>
    internal IReadOnlyDictionary<string, string> VoicePaths => Active.Manifest.Voices.ToDictionary(voice => voice.Key, voice => PathOf(voice.Value));

    // The files no set keeps give their disk space back before a download; the partial file of each file still needed,
    // by any set, is kept to resume from.
    private bool TryDeleteLeftovers()
    {
        try
        {
            Directory.CreateDirectory(folder);
            foreach (var leftover in files.Leftovers())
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
}
