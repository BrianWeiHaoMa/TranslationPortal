namespace TranslationPortal.Engines;

/// <summary>
/// The <c>models</c> folder read against every model set it serves (State Models): which files each set keeps, which
/// files no set names, and what removing a set deletes. A file two sets name is stored once; a set <em>claims</em> such
/// shared files while it is ready or holds bytes of its own files, and removing a set keeps the files another set claims.
/// </summary>
internal sealed class LocalModelFolder(string folder, IReadOnlyList<LocalModelSet> sets)
{
    internal string Path => folder;

    /// <summary>Where <paramref name="file"/> stands once verified: the one path readiness, the download and the engine use.</summary>
    internal string PathOf(LocalModelFile file) => System.IO.Path.Combine(folder, file.StoredName);

    internal bool IsReady(LocalModelSet set) => set.Manifest.Files.All(file => File.Exists(PathOf(file)));

    /// <summary>
    /// What a stopped download of <paramref name="set"/> keeps for the next one: the bytes of its files present under their
    /// final names, and of each other file's partial file no longer than that file.
    /// </summary>
    internal long KeptBytes(LocalModelSet set) => set.Manifest.Files.Sum(KeptOf);

    /// <summary>
    /// The bytes a download of <paramref name="set"/> may count as room beside the drive's free space: the files no set
    /// keeps, which it deletes first, and its own partial files too long to resume, which it starts over. Never another
    /// set's files.
    /// </summary>
    internal long ReclaimableBytes(LocalModelSet set) =>
        Leftovers().Sum(LengthOf) + set.Manifest.Files.Where(file => !File.Exists(PathOf(file))).Sum(file =>
            LengthOf(PartialOf(file)) is var length && length > file.Size ? length : 0);

    /// <summary>The files no set keeps: an earlier build's, other temporary files, and the partial file of a verified file.</summary>
    internal IReadOnlyList<string> Leftovers()
    {
        var kept = sets.SelectMany(set => set.Manifest.Files)
            .Select(file => File.Exists(PathOf(file)) ? PathOf(file) : PartialOf(file))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. Files().Where(path => !kept.Contains(path))];
    }

    /// <summary>
    /// What removing <paramref name="set"/> deletes: its files and partial files, except those another set shares and
    /// claims, and every file no set keeps.
    /// </summary>
    internal IReadOnlyList<string> Removable(LocalModelSet set)
    {
        var keptForOthers = sets.Where(other => other != set && Claims(other)).SelectMany(other => other.Manifest.Files).ToHashSet();
        var removable = set.Manifest.Files.Where(file => !keptForOthers.Contains(file))
            .SelectMany(file => new[] { PathOf(file), PartialOf(file) })
            .Concat(Leftovers())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. Files().Where(removable.Contains)];
    }

    /// <summary>The bytes <see cref="Removable"/> would delete, read now.</summary>
    internal long RemovableBytes(LocalModelSet set) => Removable(set).Sum(LengthOf);

    /// <summary>Every file in the folder; none when it does not exist. Throws when Windows cannot list it.</summary>
    internal IReadOnlyList<string> Files() => Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder)] : [];

    // A set claims its shared files while it is ready, or while a file only it names is verified or partly downloaded.
    private bool Claims(LocalModelSet set) =>
        IsReady(set) || set.Manifest.Files.Where(file => !sets.Any(other => other != set && other.Manifest.Files.Contains(file)))
            .Any(file => File.Exists(PathOf(file)) || IsResumable(file));

    private bool IsResumable(LocalModelFile file) => File.Exists(PartialOf(file)) && LengthOf(PartialOf(file)) <= file.Size;

    /// <summary>The bytes kept of <paramref name="file"/>: all once verified, else its partial file's while it can be the start of the file.</summary>
    internal long KeptOf(LocalModelFile file)
    {
        if (File.Exists(PathOf(file)))
        {
            return file.Size;
        }

        var length = LengthOf(PartialOf(file));
        return length <= file.Size ? length : 0;
    }

    private string PartialOf(LocalModelFile file) => System.IO.Path.Combine(folder, file.PartialName);

    private static long LengthOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
