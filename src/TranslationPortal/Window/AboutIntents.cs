using TranslationPortal.Directions;

namespace TranslationPortal.Window;

/// <summary>
/// The About card's host side: the version the page shows, and the three things it opens, each a fixed target the page
/// names by word and never by path: the app folder's <c>README.txt</c> and <c>THIRD-PARTY-NOTICES.txt</c> in Notepad, and
/// the data folder in File Explorer. Each opens from a process started outside this process's job (S5), so closing
/// TranslationPortal leaves the user's window open.
/// </summary>
internal sealed class AboutIntents(string appFolder, string dataFolder)
{
    public const string OpenName = "open-about";
    public const string HowItWorks = "how-it-works";
    public const string ThirdPartyNotices = "third-party-notices";
    public const string DataFolder = "data-folder";

    /// <summary>The answer to a target that is not one of the three, or to any open with no About to serve it.</summary>
    public static readonly IntentAnswer NotOpened = IntentAnswer.No("TranslationPortal does not open that.");

    public static bool Handles(string name) => name == OpenName;

    /// <summary>The product's version as the project stamps it, in three parts (<c>0.2.0</c>); each view sent carries it.</summary>
    public static string Version => typeof(AboutIntents).Assembly.GetName().Version?.ToString(3) ?? "unknown";

    /// <summary>Opens the target the intent names; refused, with words the card shows, when it is not there or cannot open.</summary>
    public IntentAnswer Ask(Intent intent)
    {
        ArgumentNullException.ThrowIfNull(intent);
        if (Plan(intent.Arguments?.GetValueOrDefault("target")) is not { } launch)
        {
            return NotOpened;
        }

        if (launch.Refusal is { } refusal)
        {
            return IntentAnswer.No(refusal);
        }

        return BrowserOpening.StartOutsideTheJob(launch.Application!, launch.CommandLine!) is null
            ? IntentAnswer.No($"Windows could not open {launch.What}.")
            : IntentAnswer.Yes;
    }

    /// <summary>
    /// What opening <paramref name="target"/> starts, or why nothing can; null for a target that is not one of the three.
    /// The data folder is made first when absent, as the first save would make it.
    /// </summary>
    internal Launch? Plan(string? target)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        switch (target)
        {
            case HowItWorks:
                return TextFile(Path.Combine(appFolder, "README.txt"), "README.txt", windows);
            case ThirdPartyNotices:
                return TextFile(Path.Combine(appFolder, "THIRD-PARTY-NOTICES.txt"), "THIRD-PARTY-NOTICES.txt", windows);
            case DataFolder:
                var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataFolder));
                try
                {
                    Directory.CreateDirectory(folder);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return Launch.Refused($"The data folder could not be made: {e.Message}");
                }

                var explorer = Path.Combine(windows, "explorer.exe");
                return Directory.Exists(folder)
                    ? new Launch("the data folder", explorer, CommandLine(explorer, folder), null)
                    : Launch.Refused("The data folder is not there.");
            default:
                return null;
        }
    }

    private static Launch TextFile(string path, string name, string windows)
    {
        var notepad = Path.Combine(windows, "notepad.exe");
        return File.Exists(path)
            ? new Launch(name, notepad, CommandLine(notepad, path), null)
            : Launch.Refused($"{name} is not in the app folder.");
    }

    // A Windows path holds no quote, so each quoted path reaches the program as one argument.
    private static string CommandLine(string application, string path) => $"\"{application}\" \"{path}\"";

    /// <summary>A program and its command line, with what it opens in words; or only a refusal.</summary>
    internal sealed record Launch(string What, string? Application, string? CommandLine, string? Refusal)
    {
        public static Launch Refused(string refusal) => new(string.Empty, null, null, refusal);
    }
}
