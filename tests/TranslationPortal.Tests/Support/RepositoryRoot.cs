namespace TranslationPortal.Tests.Support;

public static class RepositoryRoot
{
    /// <summary>The folder holding the solution file, found upward from the test binaries.</summary>
    public static string Path { get; } = Find();

    private static string Find()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (folder.GetFiles("TranslationPortal.slnx").Length > 0)
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("No TranslationPortal.slnx above the test binaries.");
    }
}
