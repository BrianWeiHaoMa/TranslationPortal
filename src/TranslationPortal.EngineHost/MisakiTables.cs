namespace TranslationPortal;

/// <summary>
/// Where MisakiSharp's Japanese and Mandarin code opens its tables: in the engine host, the resources this assembly
/// embeds, their one copy (the app's own <c>MisakiTables</c> reads them from this file for transcript readings).
/// </summary>
internal static class MisakiTables
{
    public static Stream Open(string name) =>
        typeof(MisakiTables).Assembly.GetManifestResourceStream(name)
        ?? throw new FileNotFoundException($"The engine host holds no table {name}.");
}
