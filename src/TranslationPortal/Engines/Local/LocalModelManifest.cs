namespace TranslationPortal.Engines;

/// <summary>One file the local engine needs: its name, its address at a fixed revision, its size and SHA-256.</summary>
internal sealed record LocalModelFile(string Name, Uri Address, long Size, string Sha256)
{
    /// <summary>
    /// Its name in the models folder. It carries the start of the SHA-256, so a later build that pins another revision
    /// under the same name never takes the earlier bytes as present.
    /// </summary>
    internal string StoredName => $"{Sha256[..16]}-{Name}";

    /// <summary>Its name while it downloads and between downloads: one name, so a stopped download resumes from its bytes.</summary>
    internal string PartialName => StoredName + LocalModelManifest.TemporaryEnding;
}

/// <summary>The files the local engine needs (Composition Engines). The engine is ready exactly when each is present under its name.</summary>
internal sealed class LocalModelManifest
{
    /// <summary>A file being downloaded carries this ending until its SHA-256 matches.</summary>
    internal const string TemporaryEnding = ".download";

    /// <summary>The High quality set's manifest, which a single-set caller opens (<see cref="LocalModelPresets"/>).</summary>
    internal static LocalModelManifest BuiltIn => LocalModelPresets.HighQuality.Manifest;

    /// <param name="recognitionModel">Which of <paramref name="files"/> the engine host loads for recognition, if any.</param>
    /// <param name="translationModel">Which of <paramref name="files"/> the engine host loads for translation, if any.</param>
    /// <param name="voiceModel">Which of <paramref name="files"/> the engine host loads to voice, if any.</param>
    /// <param name="voices">Each voice's name and which of <paramref name="files"/> holds it, if the manifest names a voice model.</param>
    internal LocalModelManifest(
        IReadOnlyList<LocalModelFile> files, string? recognitionModel = null, string? translationModel = null, string? voiceModel = null,
        IReadOnlyDictionary<string, string>? voices = null)
    {
        if (files.Count == 0 || files.Select(file => file.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Count)
        {
            throw new ArgumentException("A manifest names at least one file, each once.", nameof(files));
        }

        foreach (var file in files)
        {
            if (!IsPlainName(file.Name) || !file.Address.IsAbsoluteUri || file.Address.Scheme != Uri.UriSchemeHttps ||
                file.Size <= 0 || file.Sha256.Length != 64 || !file.Sha256.All(char.IsAsciiHexDigitLower))
            {
                throw new ArgumentException($"The manifest entry {file.Name} is not valid.", nameof(files));
            }
        }

        Files = files;
        TotalBytes = files.Sum(file => file.Size);
        RecognitionModel = Named(files, recognitionModel, nameof(recognitionModel));
        TranslationModel = Named(files, translationModel, nameof(translationModel));
        VoiceModel = Named(files, voiceModel, nameof(voiceModel));
        Voices = (voices ?? new Dictionary<string, string>())
            .ToDictionary(voice => voice.Key, voice => Named(files, voice.Value, nameof(voices))!);
    }

    internal IReadOnlyList<LocalModelFile> Files { get; }

    /// <summary>The file the engine host loads for recognition, or null when the manifest names none.</summary>
    internal LocalModelFile? RecognitionModel { get; }

    /// <summary>The file the engine host loads for translation, or null when the manifest names none.</summary>
    internal LocalModelFile? TranslationModel { get; }

    /// <summary>The file the engine host loads to voice, or null when the manifest names none.</summary>
    internal LocalModelFile? VoiceModel { get; }

    /// <summary>Each voice's file, by the voice's name.</summary>
    internal IReadOnlyDictionary<string, LocalModelFile> Voices { get; }

    /// <summary>The size shown to the user: the sum of every file's size.</summary>
    internal long TotalBytes { get; }

    private static LocalModelFile? Named(IReadOnlyList<LocalModelFile> files, string? name, string parameter) =>
        name is null
            ? null
            : files.SingleOrDefault(file => file.Name == name) ?? throw new ArgumentException($"The manifest names no file {name}.", parameter);

    private static bool IsPlainName(string name) =>
        name.Length > 0 && name == Path.GetFileName(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
        name.Trim(' ', '.') == name && !name.EndsWith(TemporaryEnding, StringComparison.OrdinalIgnoreCase);
}
