using System.Text.RegularExpressions;
using TranslationPortal.Engines;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Engines;

/// <summary>
/// Each engine is described once, in its own directory, and registered on one line (G1, G21): the host words an engine
/// only from its description, so no sentence written for one provider is said of another.
/// </summary>
public sealed partial class EngineDescriptionsTests
{
    [Fact]
    public void The_hosts_source_names_the_provider_only_in_its_directory_the_name_table_and_its_registration()
    {
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        var named = Directory.EnumerateFiles(product, "*.cs", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(product, path))
            .Where(path => !path.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !path.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !path.StartsWith(Path.Combine("Engines", "Gemini") + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && path != Path.Combine("Engines", "EngineName.cs"))
            .SelectMany(path => File.ReadLines(Path.Combine(product, path)).Select(line => (Path: path, Line: line)))
            .Where(entry => ProviderName().IsMatch(entry.Line))
            .Select(entry => $"{entry.Path}: {entry.Line.Trim()}")
            .ToList();

        Assert.Equal(["Engines" + Path.DirectorySeparatorChar + "EngineRegistry.cs: GeminiProvider.Registered,"], named);
    }

    [Fact]
    public void The_pages_files_name_no_provider_its_maker_or_its_key_source()
    {
        var page = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "Page");
        var named = Directory.EnumerateFiles(page, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".js" or ".css" or ".html")
            .SelectMany(path => File.ReadLines(path).Select(line => (Path: Path.GetRelativePath(page, path), Line: line)))
            .Where(entry => ProviderName().IsMatch(entry.Line) || KeySource().IsMatch(entry.Line))
            .Select(entry => $"{entry.Path}: {entry.Line.Trim()}")
            .ToList();

        Assert.True(Directory.EnumerateFiles(page, "*.js").Count() > 50, "The page's scripts were not found.");
        Assert.Empty(named);
    }

    [Fact]
    public void Every_engine_has_its_own_description_and_says_whether_it_runs_on_this_PC()
    {
        var engines = Enum.GetValues<EngineName>();
        var descriptions = engines.Select(EngineRegistry.Describe).ToArray();

        // The second provider of the key checks exists only there: no stored name is added for it (R8).
        Assert.Equal([EngineName.Local, EngineName.Gemini], engines);
        Assert.Equal(engines.Length, descriptions.Select(description => description.Label).Distinct().Count());
        Assert.Equal(engines.Length, descriptions.Select(description => description.NotReady).Distinct().Count());
        Assert.Equal(engines.Length, descriptions.Select(description => description.SelectRefused).Distinct().Count());
        Assert.All(engines, engine => Assert.Equal(engine.IsLocal(), EngineRegistry.Describe(engine).RunsOnThisPc));
        Assert.True(EngineName.Local.IsLocal());
        Assert.False(EngineName.Gemini.IsLocal());
        Assert.Equal(
            EngineRegistry.Providers.Select(provider => provider.Engine),
            engines.Where(engine => !EngineRegistry.Describe(engine).RunsOnThisPc));
    }

    [Fact]
    public void The_data_folders_key_files_are_each_registered_providers_own_file_and_its_replacement()
    {
        Assert.Equal(
            EngineRegistry.Providers.SelectMany(provider => (string[])[provider.Keys.KeyFileName, provider.Keys.KeyFileName + ".new"]),
            EngineRegistry.KeyFileNames);
        Assert.Equal(["gemini.key", "gemini.key.new"], EngineRegistry.KeyFileNames);

        // Every provider's owner opens over the one data folder, whose names Windows compares without case.
        Assert.Equal(EngineRegistry.KeyFileNames.Count(), EngineRegistry.KeyFileNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void The_cloud_engine_names_the_models_its_catalogue_serves_and_the_local_engine_names_none()
    {
        Assert.Equal(
            $"Recognition {GeminiCatalogue.RecognitionModel}, translation {GeminiCatalogue.TranslationModel}, voice {GeminiCatalogue.SynthesisModel}",
            EngineRegistry.Describe(EngineName.Gemini).Rows.Models);
        Assert.Null(EngineRegistry.Describe(EngineName.Local).Rows.Models);
    }

    [Fact]
    public void The_cloud_engines_cost_omits_a_fixed_daily_count_and_names_per_model_and_voice_limits()
    {
        var cost = EngineRegistry.Describe(EngineName.Gemini).Rows.Cost;

        Assert.DoesNotContain("about 300 utterances a day", cost, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"\b\d+\s+utterances?\s+a\s+day\b", cost);
        Assert.Contains("limited per model", cost, StringComparison.Ordinal);
        Assert.Contains("voice can run out first", cost, StringComparison.Ordinal);
        Assert.Contains("Google AI Studio", cost, StringComparison.Ordinal);
        Assert.Contains("roughly $0.40 an hour of two-way talk", cost, StringComparison.Ordinal);
    }

    [GeneratedRegex("gemini|google", RegexOptions.IgnoreCase)]
    private static partial Regex ProviderName();

    [GeneratedRegex("ai studio", RegexOptions.IgnoreCase)]
    private static partial Regex KeySource();
}
