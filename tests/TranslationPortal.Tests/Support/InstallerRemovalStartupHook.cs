using TranslationPortal.Start;

// Run by the apphost before Program: this process answers the installer's removal request with the boxes a person sees,
// as Program does, but takes away the crash-report exclusions the check names instead of this account's own.
internal static partial class StartupHook
{
    internal const string InstallerRemovalExclusions = "TRANSLATIONPORTAL_INSTALLER_REMOVAL_CHECK";

    private static void RunInstallerRemoval()
    {
        if (Environment.GetEnvironmentVariable(InstallerRemovalExclusions) is not { } exclusions)
        {
            return;
        }

        var dataFolder = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA")!, "TranslationPortal");
        Environment.Exit(InstallerRequests.Run(
            Environment.GetCommandLineArgs()[1..], dataFolder, WindowsStartup.ForThisExecutable(), exclusions.Split(';')));
    }
}
