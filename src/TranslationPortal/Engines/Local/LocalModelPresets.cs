namespace TranslationPortal.Engines;

/// <summary>
/// One built-in local model set (P3, P5): the id it is saved and sent under, its name, the reference hardware shown
/// before it downloads (L5), and its manifest. The sets differ only in their translation model.
/// </summary>
internal sealed record LocalModelSet(string Id, string Name, string ReferenceHardware, LocalModelManifest Manifest);

/// <summary>
/// The local engine's two model sets over one <c>models</c> folder: Standard translates with Hy-MT3-1.8B, High quality
/// with Hy-MT2-7B; both share the recognition model, the voice model and its voices, file for file, so a file either set
/// names is stored once.
/// </summary>
internal static class LocalModelPresets
{
    internal const string StandardId = "standard";
    internal const string HighQualityId = "high-quality";

    private const string KokoroAddress = "https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/1939ad2a8e416c0acfeecc08a694d14ef25f2231";

    // T1's until-measured choices. Each address names one commit, so a publisher replacing a file cannot change what is fetched.
    // Whisper large-v3-turbo, q5_0, MIT.
    private static readonly LocalModelFile Recognition = new(
        "ggml-large-v3-turbo-q5_0.bin",
        new("https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-large-v3-turbo-q5_0.bin"),
        574_041_195,
        "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2");

    // Kokoro-82M v1.0 at full precision, Apache-2.0, and each of its voices' files.
    private static readonly LocalModelFile Voice = new(
        "model.onnx", new($"{KokoroAddress}/onnx/model.onnx"), 325_532_232, "8fbea51ea711f2af382e88c833d9e288c6dc82ce5e98421ea61c058ce21a34cb");

    private static readonly LocalModelFile[] VoiceFiles =
        [.. LocalVoices.All.Select(voice => new LocalModelFile(voice.FileName, new($"{KokoroAddress}/voices/{voice.FileName}"), LocalVoices.FileSize, voice.Sha256))];

    internal static readonly LocalModelSet Standard = new(
        StandardId,
        "Standard",
        "an 8 GB NVIDIA graphics card (such as a GeForce RTX 4060 8 GB), an 8-core processor and 16 GB of memory, with NVIDIA's display driver installed",
        // Tencent Hy-MT3-1.8B, Q4_K_M, Apache-2.0.
        Manifest(new(
            "Hy-MT3-1.8B-Q4_K_M.gguf",
            new("https://huggingface.co/tencent/Hy-MT3-1.8B-GGUF/resolve/02969629feae5b30a9c084179517a5de188f8862/Hy-MT3-1.8B-Q4_K_M.gguf"),
            1_348_432_160,
            "bae6e591103654ff43ef0de7d1492f6e6df1f955505f6bb2cc52e86fc399a942")));

    internal static readonly LocalModelSet HighQuality = new(
        HighQualityId,
        "High quality",
        "a GeForce RTX 4080 (16 GB) graphics card, a Ryzen 9 9950X3D processor and 96 GB of memory, with NVIDIA's display driver installed",
        // Tencent Hy-MT2-7B, Q4_K_M, Apache-2.0.
        Manifest(new(
            "Hy-MT2-7B-Q4_K_M.gguf",
            new("https://huggingface.co/tencent/Hy-MT2-7B-GGUF/resolve/ab8472660ac61fac25f1af43fac2599d52a8a775/Hy-MT2-7B-Q4_K_M.gguf"),
            4_624_648_896,
            "9f96256500f3fc1ab4d64336b58f52a949a95ad7516b0c229476eef782f9f77b")));

    internal static readonly IReadOnlyList<LocalModelSet> All = [Standard, HighQuality];

    /// <summary>The set saved or sent under <paramref name="id"/>, or null when no built-in set has it.</summary>
    internal static LocalModelSet? Named(string? id) => All.SingleOrDefault(set => set.Id == id);

    /// <summary>
    /// The set a run starts with: the one this PC saved, even when its files are absent; else the only set completely on
    /// disk, so a PC that downloaded one set before keeps it; else the one this PC's graphics card is recommended.
    /// </summary>
    internal static LocalModelSet Starting(string? savedId, Func<LocalModelSet, bool> isReady, IPcGraphicsProbe probe) =>
        Named(savedId) ?? (All.Where(isReady).ToList() is [var only] ? only : PcGraphics.Recommend(probe.Read()));

    private static LocalModelManifest Manifest(LocalModelFile translation) => new(
        [Recognition, translation, Voice, .. VoiceFiles],
        recognitionModel: Recognition.Name,
        translationModel: translation.Name,
        voiceModel: Voice.Name,
        voices: LocalVoices.All.ToDictionary(voice => voice.Name, voice => voice.FileName));
}
