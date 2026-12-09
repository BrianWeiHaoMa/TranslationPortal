namespace TranslationPortal;

// Window owns these files. Settings needs their names to refuse them before opening an import; they live outside Window
// because Window already depends on Settings.
internal static class StartupFileNames
{
    internal const string FileName = "startup.json";
    internal const string Replacement = FileName + ".new";
}
