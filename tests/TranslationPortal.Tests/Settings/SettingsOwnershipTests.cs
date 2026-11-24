using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>Only Settings names or opens settings.json or the file about to replace it (R5).</summary>
public sealed class SettingsOwnershipTests
{
    [Fact]
    public void No_product_source_outside_settings_names_the_settings_file()
    {
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        var settingsFolder = Path.Combine(product, "Settings") + Path.DirectorySeparatorChar;

        var offenders = Directory.EnumerateFiles(product, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.StartsWith(settingsFolder, StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => File.ReadAllText(path).Contains("settings.json", StringComparison.OrdinalIgnoreCase))
            .Select(path => Path.GetRelativePath(RepositoryRoot.Path, path))
            .ToList();

        Assert.NotEmpty(Directory.EnumerateFiles(settingsFolder, "*.cs"));
        Assert.Empty(offenders);
    }
}
