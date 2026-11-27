using TranslationPortal.Window;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The user naming a file at the window's edge, where <see cref="AppRig"/> stands for the window: a check sets the path
/// the user names, or null for a cancel, and reads each time a file was asked for and on which thread.
/// </summary>
public sealed class StandInFileNaming : IFileNaming
{
    private readonly object gate = new();
    private readonly List<(string SuggestedName, string? Thread)> asked = [];

    /// <summary>The path the user names next, or null when they cancel; a cancel until a check says otherwise.</summary>
    public string? NamedPath { get; set; }

    public IReadOnlyList<(string SuggestedName, string? Thread)> Asked
    {
        get
        {
            lock (gate)
            {
                return [.. asked];
            }
        }
    }

    public string? NameFileToWrite(string suggestedName)
    {
        lock (gate)
        {
            asked.Add((suggestedName, Thread.CurrentThread.Name));
        }

        return NamedPath;
    }
}
