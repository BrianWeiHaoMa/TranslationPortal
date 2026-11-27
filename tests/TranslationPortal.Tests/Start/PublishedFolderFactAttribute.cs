
namespace TranslationPortal.Tests.Start;

/// <summary>
/// A check that compares the build output with a published folder: it runs only when
/// <see cref="EngineHostDeploymentTests.PublishedFolderVariable"/> names one, since a publish takes minutes and gigabytes;
/// skipped is reported, never passed.
/// </summary>
public sealed class PublishedFolderFactAttribute : FactAttribute
{
    public PublishedFolderFactAttribute()
    {
        if (Folder is null)
        {
            Skip = $"Not run: it compares the build output with a published folder, which {EngineHostDeploymentTests.PublishedFolderVariable} names.";
        }
    }

    /// <summary>The published folder the variable names, or null.</summary>
    public static string? Folder =>
        Environment.GetEnvironmentVariable(EngineHostDeploymentTests.PublishedFolderVariable) is { Length: > 0 } folder
            ? Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar)
            : null;
}
