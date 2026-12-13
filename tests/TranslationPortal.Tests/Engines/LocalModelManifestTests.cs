using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

public sealed partial class LocalModelManifestTests
{
    [Fact]
    public void EachBuiltInAddressNamesOneCommitOfItsRepository()
    {
        var files = LocalModelManifest.BuiltIn.Files;

        Assert.All(files, file =>
        {
            var match = PinnedAddress().Match(file.Address.AbsoluteUri);
            Assert.True(match.Success, $"{file.Address} does not name one commit.");
            Assert.Equal(file.Name, match.Groups["file"].Value);
        });
        Assert.Equal(files.Sum(file => file.Size), LocalModelManifest.BuiltIn.TotalBytes);
    }

    [Fact]
    public void TheBuiltInModelsAreTheRecognitionAndTranslationModelsChosenUntilMeasured()
    {
        Assert.Equal(
            ["ggerganov/whisper.cpp/ggml-large-v3-turbo-q5_0.bin", "tencent/Hy-MT2-7B-GGUF/Hy-MT2-7B-Q4_K_M.gguf"],
            LocalModelManifest.BuiltIn.Files.Take(2).Select(RepositoryPath));
    }

    [Fact]
    public void The_built_in_voice_model_is_kokoro_at_full_precision_and_each_catalogue_voice_has_its_file()
    {
        var voiceFiles = LocalModelManifest.BuiltIn.Files.Skip(2).ToList();
        var kokoro = "onnx-community/Kokoro-82M-v1.0-ONNX";

        // The full-precision model, not one of the repository's quantized ones (T1 until measured).
        Assert.Equal($"{kokoro}/onnx/model.onnx", RepositoryPath(voiceFiles[0]));
        Assert.Equal(325_532_232, voiceFiles[0].Size);
        // Every voice of every language, keyed by its name; the repository's other voices are not entered.
        var voices = new[] { Language.English, Language.Japanese, Language.MandarinChinese, Language.Spanish }.SelectMany(LocalVoices.Of).ToList();
        Assert.Equal(44, voices.Count);
        Assert.Equal(voices.Select(voice => $"{kokoro}/voices/{voice}.bin"), voiceFiles.Skip(1).Select(RepositoryPath));
        Assert.All(voiceFiles.Skip(1), file => Assert.Equal(522_240, file.Size));
        Assert.Equal(voiceFiles.Count, voiceFiles.Select(file => file.Sha256).Distinct().Count());
        Assert.Single(voiceFiles.Select(file => PinnedAddress().Match(file.Address.AbsoluteUri).Groups["commit"].Value).Distinct());
    }

    // An installation made before the local engine offered Spanish holds every file but the three Spanish voices. It is
    // not ready (State Models), says exactly those files' bytes are missing before downloading (G2), and asks only for
    // them. Their real bytes cannot be served offline (R8), so the completing download serves its own bytes under a
    // manifest that differs only in those three hashes.
    [Fact]
    public void An_installation_from_before_spanish_downloads_only_the_three_spanish_voices_and_becomes_ready()
    {
        string[] spanish = ["ef_dora.bin", "em_alex.bin", "em_santa.bin"];
        var served = spanish.ToDictionary(name => name, name => Enumerable.Range(0, 522_240).Select(i => (byte)(i * name.Length)).ToArray());
        var builtIn = LocalModelManifest.BuiltIn;
        var completing = new LocalModelManifest(
            [.. builtIn.Files.Select(file => served.TryGetValue(file.Name, out var bytes) ? file with { Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)) } : file)],
            "ggml-large-v3-turbo-q5_0.bin", "Hy-MT2-7B-Q4_K_M.gguf", "model.onnx", LocalVoices.All.ToDictionary(voice => voice.Name, voice => voice.FileName));
        using var data = new ScratchFolder();
        var models = Directory.CreateDirectory(Path.Combine(data.Path, "models")).FullName;
        foreach (var file in builtIn.Files.Where(file => !spanish.Contains(file.Name)))
        {
            File.WriteAllBytes(Path.Combine(models, file.StoredName), []);
        }

        List<string> asked = [];
        Task<HttpResponseMessage> Send(HttpRequestMessage request, CancellationToken cancel)
        {
            var name = request.RequestUri!.Segments[^1];
            lock (asked)
            {
                asked.Add(name);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(served[name]) });
        }

        using (var before = LocalModels.Open(data.Path, builtIn, Send, _ => null))
        {
            Assert.False(before.State.IsReady);
            Assert.Equal(1_566_720, before.State.TotalBytes - before.KeptBytes);
        }

        using var store = LocalModels.Open(data.Path, completing, Send, _ => null);
        var heard = new HeardModelStates(store);
        Assert.Equal(1_566_720, store.State.TotalBytes - store.KeptBytes);

        Assert.True(store.StartDownload());
        heard.WaitUntilEnded();

        Assert.True(store.State.IsReady);
        Assert.Equal(spanish, asked.Order());
        Assert.All(builtIn.Files.Where(file => !spanish.Contains(file.Name)), file => Assert.True(File.Exists(Path.Combine(models, file.StoredName))));
    }

    [Theory]
    [InlineData("..\\outside.bin")]
    [InlineData("nested/model.bin")]
    [InlineData("model.bin.download")]
    [InlineData("")]
    public void ANameOutsideTheModelsFolderOrLikeATemporaryOneIsRefused(string name)
    {
        Assert.Throws<ArgumentException>(() =>
            new LocalModelManifest([new(name, new("https://huggingface.co/example/resolve/0/model.bin"), 1, new string('a', 64))]));
    }

    private static string RepositoryPath(LocalModelFile file)
    {
        var match = PinnedAddress().Match(file.Address.AbsoluteUri);
        return $"{match.Groups["repository"].Value}/{match.Groups["folder"].Value}{match.Groups["file"].Value}";
    }

    [GeneratedRegex("^https://huggingface\\.co/(?<repository>[^/]+/[^/]+)/resolve/(?<commit>[0-9a-f]{40})/(?<folder>(?:[^/]+/)*)(?<file>[^/]+)$")]
    private static partial Regex PinnedAddress();
}
