using System.Runtime.InteropServices;
using Microsoft.Win32;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>Windows Error Reporting reports no crash of TranslationPortal (the G2, N3 entry, S13).</summary>
public sealed class CrashReportExclusionTests
{
    private const string ExcludedList = @"Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications";

    [Fact]
    public void An_excluded_executable_is_in_the_current_users_list()
    {
        // A name of the check's own, removed afterwards, so the user's list is left as it was.
        var name = $"TranslationPortal.Tests.{Guid.NewGuid():N}.exe";
        try
        {
            CrashReportExclusion.Exclude(name);

            using var list = Registry.CurrentUser.OpenSubKey(ExcludedList);
            Assert.NotNull(list);
            Assert.Contains(name, list.GetValueNames(), StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            _ = WerRemoveExcludedApplication(name, bAllUsers: false);
        }
    }

    [Fact]
    public void The_start_excludes_the_executable_before_any_part_starts()
    {
        var program = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Start", "Program.cs"));

        var excluded = program.IndexOf("CrashReportExclusion.ExcludeThisExecutable()", StringComparison.Ordinal);
        var started = program.IndexOf("RunningParts.StartWithEngines(", StringComparison.Ordinal);
        var openedKey = program.IndexOf("GeminiKeys.Open(", StringComparison.Ordinal);

        Assert.True(excluded > 0 && started > excluded, "The exclusion is not made before the parts start.");
        Assert.True(openedKey > excluded, "The exclusion is not made before the key owner opens.");
    }

    [DllImport("wer.dll", CharSet = CharSet.Unicode)]
    private static extern int WerRemoveExcludedApplication(string pwzExeName, [MarshalAs(UnmanagedType.Bool)] bool bAllUsers);
}
