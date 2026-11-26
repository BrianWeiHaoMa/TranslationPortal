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
            LocalModelManifest.BuiltIn.Files.Select(file =>
            {
                var match = PinnedAddress().Match(file.Address.AbsoluteUri);
                return $"{match.Groups["repository"].Value}/{match.Groups["file"].Value}";
            }));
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

    [GeneratedRegex("^https://huggingface\\.co/(?<repository>[^/]+/[^/]+)/resolve/[0-9a-f]{40}/(?<file>[^/]+)$")]
    private static partial Regex PinnedAddress();
}
