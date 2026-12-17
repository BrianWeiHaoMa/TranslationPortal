using System.Runtime.InteropServices;

namespace TranslationPortal.Start;

/// <summary>
/// Keeps Windows Error Reporting from reporting a crash of TranslationPortal, whose memory can hold captured sound and
/// text (the G2, N3 entry, S13): the executable is added, by its file name, to the current user's excluded applications.
/// </summary>
public static class CrashReportExclusion
{
    /// <summary>Excludes the running executable; done before any part that captures or holds an utterance starts.</summary>
    public static void ExcludeThisExecutable() =>
        Exclude(Path.GetFileName(Environment.ProcessPath ?? throw new InvalidOperationException("The executable's path is unknown.")));

    /// <summary>Excludes the executable named <paramref name="fileName"/> for the current user only.</summary>
    public static void Exclude(string fileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        Marshal.ThrowExceptionForHR(WerAddExcludedApplication(fileName, bAllUsers: false));
    }

    /// <summary>Removes the current user's exclusion of <paramref name="fileName"/>, if there is one; uninstalling does this.</summary>
    public static void Remove(string fileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        // A name never excluded gives a failure code: there is nothing to remove, which is the outcome wanted.
        _ = WerRemoveExcludedApplication(fileName, bAllUsers: false);
    }

    [DllImport("wer.dll", CharSet = CharSet.Unicode)]
    private static extern int WerRemoveExcludedApplication(string pwzExeName, [MarshalAs(UnmanagedType.Bool)] bool bAllUsers);

    [DllImport("wer.dll", CharSet = CharSet.Unicode)]
    private static extern int WerAddExcludedApplication(string pwzExeName, [MarshalAs(UnmanagedType.Bool)] bool bAllUsers);
}
