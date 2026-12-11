using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

public sealed class GeminiKeyFileTests
{
    private static readonly byte[] Before = [0x91, 0x5A, 0xB3];
    private static readonly byte[] After = [0x27, 0x59, 0x84, 0x10];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RealCreateDenialLeavesOnlyThePreviousFile(bool hadFile)
    {
        using var folder = new ScratchFolder();
        var file = new CloudKeyFile(folder.Path, GeminiProvider.Keys);
        if (hadFile)
        {
            Assert.True(file.TryReplace(Before));
        }

        using (folder.DenyCreatingFiles())
        {
            Assert.False(file.TryReplace(After));
        }

        Assert.Equal(hadFile ? Before : null, new CloudKeyFile(folder.Path, GeminiProvider.Keys).Read());
    }

    [Fact]
    public void ARealOpenHandleCanRefuseReplacementAndRemovalWithoutChangingTheFile()
    {
        using var folder = new ScratchFolder();
        var file = new CloudKeyFile(folder.Path, GeminiProvider.Keys);
        Assert.True(file.TryReplace(Before));

        // Windows allows deleting this open file but refuses an overwrite move over it.
        using (File.Open(folder.File("gemini.key"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            Assert.False(file.TryReplace(After));
            Assert.Equal(Before, File.ReadAllBytes(folder.File("gemini.key")));
        }

        using (File.Open(folder.File("gemini.key"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(file.TryReplace(After));
            Assert.Equal(Before, File.ReadAllBytes(folder.File("gemini.key")));
            Assert.False(file.TryRemove());
            Assert.Equal(Before, File.ReadAllBytes(folder.File("gemini.key")));
        }

        Assert.True(file.TryReplace(After));
        Assert.Equal(After, new CloudKeyFile(folder.Path, GeminiProvider.Keys).Read());
        Assert.True(file.TryRemove());
        Assert.Null(new CloudKeyFile(folder.Path, GeminiProvider.Keys).Read());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StartingDiscardsAReplacementLeftByAnInterruption(bool hadFile)
    {
        using var folder = new ScratchFolder();
        var file = new CloudKeyFile(folder.Path, GeminiProvider.Keys);
        if (hadFile)
        {
            Assert.True(file.TryReplace(Before));
        }

        File.WriteAllBytes(folder.File("gemini.key.new"), After);

        Assert.Equal(hadFile ? Before : null, new CloudKeyFile(folder.Path, GeminiProvider.Keys).Read());
        Assert.False(File.Exists(folder.File("gemini.key.new")));
    }

    [Fact]
    public void RemovalRequiresDeletingAnyAbandonedReplacement()
    {
        using var folder = new ScratchFolder();
        var file = new CloudKeyFile(folder.Path, GeminiProvider.Keys);
        Assert.True(file.TryReplace(Before));
        File.WriteAllBytes(folder.File("gemini.key.new"), After);

        using (File.Open(folder.File("gemini.key.new"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(file.TryRemove());
            Assert.Equal(Before, File.ReadAllBytes(folder.File("gemini.key")));
        }

        Assert.True(file.TryRemove());
        Assert.False(File.Exists(folder.File("gemini.key.new")));
        Assert.False(File.Exists(folder.File("gemini.key")));
    }

    [Fact]
    public void ATemporarilyLockedAbandonedReplacementDoesNotHideTheCommittedKey()
    {
        using var folder = new ScratchFolder();
        var file = new CloudKeyFile(folder.Path, GeminiProvider.Keys);
        Assert.True(file.TryReplace(Before));
        var replacement = folder.File("gemini.key.new");
        File.WriteAllBytes(replacement, After);

        using (File.Open(replacement, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(Before, new CloudKeyFile(folder.Path, GeminiProvider.Keys).Read());
        }

        Assert.Equal(Before, new CloudKeyFile(folder.Path, GeminiProvider.Keys).Read());
        Assert.False(File.Exists(replacement));
    }
}
