namespace TranslationPortal.Engines;

/// <summary>An engine, named <c>local</c> or <c>gemini</c> wherever it is stored.</summary>
public enum EngineName
{
    Local,
    Gemini,
}

public static class EngineNames
{
    // The one table of stored names; both directions read it.
    private static readonly (EngineName Value, string Name)[] Table =
    [
        (EngineName.Local, "local"),
        (EngineName.Gemini, "gemini"),
    ];

    public static string Name(this EngineName engine) =>
        Table.FirstOrDefault(entry => entry.Value == engine).Name
        ?? throw new ArgumentOutOfRangeException(nameof(engine), engine, "Not a known value.");

    /// <summary>Whether it is the local engine, running on the PC, rather than a cloud engine (G1, P3, P4).</summary>
    public static bool IsLocal(this EngineName engine) => EngineRegistry.Describe(engine).RunsOnThisPc;

    public static bool TryParse(string? name, out EngineName engine)
    {
        foreach (var entry in Table)
        {
            if (entry.Name == name)
            {
                engine = entry.Value;
                return true;
            }
        }

        engine = default;
        return false;
    }
}
