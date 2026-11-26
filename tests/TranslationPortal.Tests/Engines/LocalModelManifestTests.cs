using System.Text.RegularExpressions;
using TranslationPortal.Engines;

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
        var voices = new[] { Language.English, Language.Japanese, Language.MandarinChinese }.SelectMany(LocalVoices.Of).ToList();
        Assert.Equal(41, voices.Count);
        Assert.Equal(voices.Select(voice => $"{kokoro}/voices/{voice}.bin"), voiceFiles.Skip(1).Select(RepositoryPath));
        Assert.All(voiceFiles.Skip(1), file => Assert.Equal(522_240, file.Size));
        Assert.Equal(voiceFiles.Count, voiceFiles.Select(file => file.Sha256).Distinct().Count());
        Assert.Single(voiceFiles.Select(file => PinnedAddress().Match(file.Address.AbsoluteUri).Groups["commit"].Value).Distinct());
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
