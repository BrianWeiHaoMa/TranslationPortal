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

    private const string KokoroAddress = "https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/1939ad2a8e416c0acfeecc08a694d14ef25f2231";

    // T1's until-measured choices. Each address names one commit, so a publisher replacing a file cannot change what is fetched.
    internal static readonly LocalModelManifest BuiltIn = new(
    [
        // Whisper large-v3-turbo, q5_0, MIT.
        new(
            "ggml-large-v3-turbo-q5_0.bin",
            new("https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-large-v3-turbo-q5_0.bin"),
            574_041_195,
            "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2"),
        // Tencent Hy-MT2-7B, Q4_K_M, Apache-2.0.
        new(
            "Hy-MT2-7B-Q4_K_M.gguf",
            new("https://huggingface.co/tencent/Hy-MT2-7B-GGUF/resolve/ab8472660ac61fac25f1af43fac2599d52a8a775/Hy-MT2-7B-Q4_K_M.gguf"),
            4_624_648_896,
            "9f96256500f3fc1ab4d64336b58f52a949a95ad7516b0c229476eef782f9f77b"),
        // Kokoro-82M v1.0 at full precision, Apache-2.0, and each of its voices' files.
        new("model.onnx", new($"{KokoroAddress}/onnx/model.onnx"), 325_532_232, "8fbea51ea711f2af382e88c833d9e288c6dc82ce5e98421ea61c058ce21a34cb"),
        .. LocalVoices.All.Select(voice => new LocalModelFile(
            voice.FileName, new($"{KokoroAddress}/voices/{voice.FileName}"), LocalVoices.FileSize, voice.Sha256)),
    ],
    recognitionModel: "ggml-large-v3-turbo-q5_0.bin",
    translationModel: "Hy-MT2-7B-Q4_K_M.gguf",
    voiceModel: "model.onnx",
    voices: LocalVoices.All.ToDictionary(voice => voice.Name, voice => voice.FileName));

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
