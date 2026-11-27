using TranslationPortal.Window;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// The user naming a file at the window's edge, where <see cref="AppRig"/> stands for the window: a check sets the path
/// the user names, to write or to read, or null for a cancel, and reads each time a file was asked for and on which thread.
/// </summary>
public sealed class StandInFileNaming : IFileNaming
{
    private readonly object gate = new();
    private readonly List<(string SuggestedName, string? Thread)> asked = [];
    private readonly List<string?> askedToRead = [];

    /// <summary>The path the user names next, or null when they cancel; a cancel until a check says otherwise.</summary>
    public string? NamedPath { get; set; }

    /// <summary>The file the user names next to read, or null when they cancel; a cancel until a check says otherwise.</summary>
    public string? NamedFileToRead { get; set; }

    /// <summary>The thread each file to read was asked for on.</summary>
    public IReadOnlyList<string?> AskedToRead
    {
        get
        {
            lock (gate)
            {
                return [.. askedToRead];
            }
        }
    }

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

    public string? NameFileToRead()
    {
        lock (gate)
        {
            askedToRead.Add(Thread.CurrentThread.Name);
        }

        return NamedFileToRead;
    }
}
