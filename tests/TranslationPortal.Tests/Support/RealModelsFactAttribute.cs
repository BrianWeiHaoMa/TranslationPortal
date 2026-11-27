namespace TranslationPortal.Tests.Support;

/// <summary>
/// The separate check of the real local engine (R8): it runs only when <see cref="Variable"/> names a data folder whose
/// <c>models</c> folder holds the built-in manifest's files, which nothing but its own command sets, so the root
/// <c>dotnet test</c> skips it, with or without models on the PC; skipped is reported, never passed.
/// </summary>
public sealed class RealModelsFactAttribute : FactAttribute
{
    /// <summary>The environment variable naming the data folder, as <c>%LOCALAPPDATA%\TranslationPortal</c>.</summary>
    public const string Variable = "TRANSLATIONPORTAL_REAL_MODELS";

    public RealModelsFactAttribute()
    {
        if (string.IsNullOrEmpty(DataFolder))
        {
            Skip = $"Not run: the real local engine runs only by its own command, with {Variable} naming the data folder of its models.";
        }
    }

    /// <summary>The data folder the variable names, or null.</summary>
    public static string? DataFolder => Environment.GetEnvironmentVariable(Variable);
}
