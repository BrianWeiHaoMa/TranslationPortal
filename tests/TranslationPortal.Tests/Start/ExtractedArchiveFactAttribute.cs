
namespace TranslationPortal.Tests.Start;

/// <summary>
/// A check that compares the archive, extracted to the folder <see cref="PublishedArchiveTests.ExtractedArchiveVariable"/>
/// names, with the published folder <see cref="EngineHostDeploymentTests.PublishedFolderVariable"/> names: it runs only
/// when both are named, since a publish and its archive take minutes and gigabytes; skipped is reported, never passed.
/// </summary>
public sealed class ExtractedArchiveFactAttribute : FactAttribute
{
    public ExtractedArchiveFactAttribute()
    {
        if (Folder is null || PublishedFolderFactAttribute.Folder is null)
        {
            Skip = $"Not run: it compares the extracted archive, which {PublishedArchiveTests.ExtractedArchiveVariable} names, with the published folder, which {EngineHostDeploymentTests.PublishedFolderVariable} names.";
        }
    }

    /// <summary>The folder the archive was extracted to, as the variable names it, or null.</summary>
    public static string? Folder =>
        Environment.GetEnvironmentVariable(PublishedArchiveTests.ExtractedArchiveVariable) is { Length: > 0 } folder
            ? Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar)
            : null;
}
