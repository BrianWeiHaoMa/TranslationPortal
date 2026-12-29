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

    /// <summary>
    /// Windows' <c>MB_SYSTEMMODAL</c>, which <see cref="MessageBoxOptions"/> does not name: the box has the topmost style and
    /// blocks no other window. <c>MB_TOPMOST</c> is not enough: on Windows 11 build 26300 the first box of a process started
    /// behind another program's window came up without that style.
    /// </summary>
    private const MessageBoxOptions Topmost = (MessageBoxOptions)0x1000;

    // It says nothing of what was changed: an update asks again as it removes the old version, and a copy started since is
    // refused with the new version already in place.
    public const string QuitFirst =
        "TranslationPortal is running. Quit it first: close its window, or right-click its icon in the notification area "
        + "and choose Quit TranslationPortal. Then run the installer or uninstall again.";

    public static string DeleteDataQuestion(string dataFolder) =>
        $"Also delete {dataFolder}?\n\nIt holds the profiles, settings, cloud key and downloaded models of every copy of "
        + "TranslationPortal on this Windows account. Deleting this data is immediate and permanent, even if you cancel "
        + "uninstall or setup fails later. Choose No to keep them for a later install.";

    /// <summary>True when <paramref name="args"/> are the installer's, not a person's start.</summary>
    public static bool IsRequest(string[] args) =>
        args.Length > 0 && (args[0] == CheckArgument || args[0] == RemoveArgument);

    /// <summary>As the other <c>Run</c>, asking and telling with message boxes in front of the installer's window.</summary>
    public static int Run(string[] args, string dataFolder, WindowsStartup windowsStartup, IReadOnlyList<string> exclusionNames) =>
        Run(args, dataFolder, windowsStartup, exclusionNames, AskOnDesktop, TellOnDesktop);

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

    // No is chosen unless the person changes it.
    private static bool AskOnDesktop(string question) =>
        ShowInFront(question, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private static void TellOnDesktop(string words) =>
        _ = ShowInFront(words, MessageBoxButtons.OK, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button1);

    // The installer starts this process behind its own window, and Windows refuses it the foreground there, so only a topmost
    // box lies in front. A topmost form as its owner does not make the box topmost. The box asks for no foreground, which
    // would send it keys the person means for another window, an Enter or a Y among them.
    private static DialogResult ShowInFront(
        string words, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton chosen) =>
        MessageBox.Show(words, "TranslationPortal", buttons, icon, chosen, Topmost);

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
