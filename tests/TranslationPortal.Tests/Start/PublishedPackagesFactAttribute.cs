namespace TranslationPortal.Tests.Start;

/// <summary>
/// A check that reads the two release packages in the folder <see cref="PublishedPackagesTests.PackagesFolderVariable"/>
/// names against the published folder <see cref="EngineHostDeploymentTests.PublishedFolderVariable"/> names: it runs only
/// when both are named, since a release publish takes minutes and gigabytes; skipped is reported, never passed.
/// </summary>
public sealed class PublishedPackagesFactAttribute : FactAttribute
{
    public PublishedPackagesFactAttribute()
    {
        if (Folder is null || PublishedFolderFactAttribute.Folder is null)
        {
            Skip = $"Not run: it reads the packages in the folder {PublishedPackagesTests.PackagesFolderVariable} names against the published folder {EngineHostDeploymentTests.PublishedFolderVariable} names.";
        }
    }

    /// <summary>The folder holding both packages, as the variable names it, or null.</summary>
    public static string? Folder =>
        Environment.GetEnvironmentVariable(PublishedPackagesTests.PackagesFolderVariable) is { Length: > 0 } folder
            ? Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar)
            : null;
}
