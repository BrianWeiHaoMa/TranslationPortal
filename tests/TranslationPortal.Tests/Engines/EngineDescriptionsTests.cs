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
    // The wire's files and members that still name Gemini until the wire names engines by their stored names.
    private static readonly string[] WireFiles =
    [
        Path.Combine("Window", "GeminiKeyIntents.cs"),
        Path.Combine("Window", "WindowHost.cs"),
        Path.Combine("Window", "WindowMessages.cs"),
        Path.Combine("Settings", "SettingsStoreEngineChoice.cs"),
    ];

    private static readonly (string File, string[] Members)[] WireMembers =
    [
        (Path.Combine("Window", "SettingsIntents.cs"),
            ["SelectGeminiForSavedKey", "Selects Gemini for a key just saved", "\"Gemini could not be selected because the engine choice could not be saved.\"",
                "\"Gemini is now the selected engine.\""]),
        (Path.Combine("Start", "RunningParts.cs"), ["GeminiKeyIntents"]),
    ];

    [Fact]
    public void The_hosts_source_names_the_provider_only_in_its_directory_the_name_table_its_registration_and_the_wire()
    {
        var product = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal");
        var named = Directory.EnumerateFiles(product, "*.cs", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(product, path))
            .Where(path => !path.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !path.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !path.StartsWith(Path.Combine("Engines", "Gemini") + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && path != Path.Combine("Engines", "EngineName.cs")
                && !WireFiles.Contains(path))
            .SelectMany(path => File.ReadLines(Path.Combine(product, path)).Select(line => (Path: path, Line: line)))
            .Where(entry => ProviderName().IsMatch(Unwired(entry.Path, entry.Line)))
            .Select(entry => $"{entry.Path}: {entry.Line.Trim()}")
            .ToList();

        Assert.Equal(["Engines" + Path.DirectorySeparatorChar + "EngineRegistry.cs: GeminiProvider.Registered,"], named);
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

    private static string Unwired(string path, string line)
    {
        foreach (var (file, members) in WireMembers)
        {
            if (file == path)
            {
                line = members.Aggregate(line, (rest, member) => rest.Replace(member, "", StringComparison.Ordinal));
            }
        }

        return line;
    }

    [GeneratedRegex("gemini|google", RegexOptions.IgnoreCase)]
    private static partial Regex ProviderName();
}
