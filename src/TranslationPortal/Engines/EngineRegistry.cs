namespace TranslationPortal.Engines;

/// <summary>A cloud provider as registered: its engine's name, its description, its key's needs, and its engine over its key.</summary>
internal sealed record RegisteredProvider(EngineName Engine, EngineDescription Description, CloudProvider Keys, Func<CloudKeys, IEngine> Open);

/// <summary>
/// The one list of the engines the app offers (G1): the local engine and each cloud provider, each registered on one
/// line, with the description the host reads wherever it names or words an engine.
/// </summary>
internal static class EngineRegistry
{
    /// <summary>Each cloud provider, one line each.</summary>
    internal static readonly IReadOnlyList<RegisteredProvider> Providers =
    [
        GeminiProvider.Registered,
    ];

    /// <summary>The description of <paramref name="engine"/>.</summary>
    public static EngineDescription Describe(EngineName engine) =>
        engine == EngineName.Local
            ? LocalDescription.Value
            : Providers.FirstOrDefault(provider => provider.Engine == engine)?.Description
                ?? throw new ArgumentOutOfRangeException(nameof(engine), engine, "Not a registered engine.");

    /// <summary>Every registered provider's key file and the file about to replace it: the data folder's own files (R4).</summary>
    internal static IEnumerable<string> KeyFileNames =>
        Providers.SelectMany(provider => (string[])[provider.Keys.KeyFileName, provider.Keys.ReplacementFileName]);

    /// <summary>Each registered provider's engine over the key owner <paramref name="openKeys"/> opens for it.</summary>
    internal static IEngine[] OpenProviders(Func<CloudProvider, CloudKeys> openKeys) =>
        [.. Providers.Select(provider => provider.Open(openKeys(provider.Keys)))];
}
