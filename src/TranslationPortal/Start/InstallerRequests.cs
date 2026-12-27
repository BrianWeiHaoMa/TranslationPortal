namespace TranslationPortal.Start;

/// <summary>
/// What the per-user installer asks of the installed <c>TranslationPortal.exe</c> (T4). The installer holds no code of its
/// own, so these run from the installed copy, before the installer changes or removes its folder:
/// <list type="bullet">
/// <item><see cref="CheckArgument"/>: refuses while any copy, a portable one included, runs in this sign-in, since its
/// files would be locked and every copy shares the data folder and the crash-report exclusions.</item>
/// <item><see cref="RemoveArgument"/>: on an uninstall that is not part of an upgrade, removes what the copies added
/// outside their folders: a Start with Windows entry naming this copy, and the crash-report exclusions (a remaining copy
/// adds them again at its next start); then, with an interface, asks once whether to delete the data folder, keeping it
/// unless the person says yes.</item>
/// </list>
/// Each takes the installer's <c>UILevel</c> after it: 2 is no interface, and nothing is shown then.
/// </summary>
internal static class InstallerRequests
{
    public const string CheckArgument = "--installer-check";
    public const string RemoveArgument = "--installer-remove";

    /// <summary>A copy of TranslationPortal is running: the installer stops and changes nothing.</summary>
    public const int CopyRunning = 4;

    /// <summary>The arguments were not a request this version knows.</summary>
    public const int UnknownRequest = 5;

    /// <summary>Windows Installer's <c>UILevel</c> for an installation with no interface.</summary>
    private const int NoInterface = 2;

    public const string QuitFirst =
        "TranslationPortal is running. Quit it first: close its window, or right-click its icon in the notification area "
        + "and choose Quit TranslationPortal. Then run the installer or uninstall again. Nothing was changed.";

    public static string DeleteDataQuestion(string dataFolder) =>
        $"Also delete {dataFolder}?\n\nIt holds the profiles, settings, cloud key and downloaded models of every copy of "
        + "TranslationPortal on this Windows account. Deleting this data is immediate and permanent, even if you cancel "
        + "uninstall or setup fails later. Choose No to keep them for a later install.";

    /// <summary>True when <paramref name="args"/> are the installer's, not a person's start.</summary>
    public static bool IsRequest(string[] args) =>
        args.Length > 0 && (args[0] == CheckArgument || args[0] == RemoveArgument);

    /// <summary>Carries out the request in <paramref name="args"/> and returns the installer's exit code.</summary>
    /// <param name="exclusionNames">The executable names the copies exclude from Windows Error Reporting.</param>
    /// <param name="ask">Asks the person a yes-or-no question; true for yes.</param>
    /// <param name="tell">Shows the person words.</param>
    public static int Run(
        string[] args, string dataFolder, WindowsStartup windowsStartup, IReadOnlyList<string> exclusionNames,
        Func<string, bool> ask, Action<string> tell)
    {
        if (!IsRequest(args) || args.Length != 2 || !int.TryParse(args[1], out var uiLevel))
        {
            return UnknownRequest;
        }

        var interactive = uiLevel > NoInterface;
        if (args[0] == CheckArgument)
        {
            if (!CopyRuns())
            {
                return Program.Ended;
            }

            if (interactive)
            {
                tell(QuitFirst);
            }

            return CopyRunning;
        }

        // A copy started after the check shares the exclusions and the data folder: leave both, and the files are locked.
        // The place is held until the removal ends, so no copy starts during it, while the data question waits included.
        using var place = OneCopy.TryTake();
        if (place is null)
        {
            if (interactive)
            {
                tell(QuitFirst);
            }

            return CopyRunning;
        }

        windowsStartup.RemoveIfThisCopy();
        foreach (var name in exclusionNames)
        {
            CrashReportExclusion.Remove(name);
        }

        if (interactive && Directory.Exists(dataFolder) && ask(DeleteDataQuestion(dataFolder)))
        {
            try
            {
                Directory.Delete(dataFolder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                tell($"Some of {dataFolder} could not be deleted ({e.Message}). Delete what is left in File Explorer.");
            }
        }

        return Program.Ended;
    }

    /// <summary>Asks with a message box in front of the installer's window, No chosen unless changed.</summary>
    public static bool AskOnDesktop(string question)
    {
        using var front = InFront();
        return MessageBox.Show(front, question, "TranslationPortal", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2)
            == DialogResult.Yes;
    }

    public static void TellOnDesktop(string words)
    {
        using var front = InFront();
        _ = MessageBox.Show(front, words, "TranslationPortal", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    // A topmost window never shown: a message box it owns is topmost too, so it stays in front of the installer's window.
    private static Form InFront() => new() { TopMost = true, ShowInTaskbar = false };

    // A running copy holds the one-copy mutex for its whole run (G22); the mutex exists only while some copy holds it open.
    private static bool CopyRuns()
    {
        if (!Mutex.TryOpenExisting(OneCopy.PlaceName, out var place))
        {
            return false;
        }

        place.Dispose();
        return true;
    }
}
