namespace TranslationPortal.Window;

/// <summary>
/// The user naming a file, at the window's edge, on the window's thread (G31). It returns the path the user named, or
/// null when they cancel, and opens nothing at that path: only Settings opens the file (R5).
/// </summary>
public interface IFileNaming
{
    /// <summary>Asks the user to name a file to write, offering <paramref name="suggestedName"/>; null on a cancel.</summary>
    string? NameFileToWrite(string suggestedName);
}
