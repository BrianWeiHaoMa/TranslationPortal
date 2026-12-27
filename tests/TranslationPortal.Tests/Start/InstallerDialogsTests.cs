using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.InstallerPackageChecks;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// Non-skipped verification of the compiled per-user MSI's dialogs, uninstall cancellation/error wording, custom-action
/// schedule, and Segoe UI 9 / 96 DPI control bounds over a minimal scratch payload (G23, T4).
/// </summary>
public sealed class InstallerDialogsTests(InstallerDialogsTests.CompiledInstallerFixture installer)
    : IClassFixture<InstallerDialogsTests.CompiledInstallerFixture>
{
    private const string UninstallCondition = "REMOVE~=\"ALL\"";
    private const string NotUninstallCondition = "NOT REMOVE~=\"ALL\"";

    public sealed class CompiledInstallerFixture : IDisposable
    {
        private readonly ScratchFolder scratch = new();

        public CompiledInstallerFixture()
        {
            try
            {
                MsiPath = CompileMinimalInstaller(scratch);
            }
            catch
            {
                scratch.Dispose();
                throw;
            }
        }

        public string MsiPath { get; }

        public void Dispose() => scratch.Dispose();
    }

    [Fact]
    public void Every_installer_control_lies_inside_its_dialog()
    {
        using var msi = MsiDatabase.Open(installer.MsiPath);
        Assert.Empty(ControlsOutsideDialog(msi));
    }

    [Fact]
    public void The_words_of_every_installer_dialog_fit_their_control_uncut_at_96_dpi()
    {
        using var msi = MsiDatabase.Open(installer.MsiPath);
        Assert.Empty(OverflowingDialogControls(msi));
    }

    [Theory]
    [InlineData("CancelDlg")]
    [InlineData("UserExitDlg")]
    [InlineData("FatalErrorDlg")]
    public void Uninstall_cancel_and_error_dialogs_qualify_rollback_instead_of_promising_full_restoration(string dialog)
    {
        using var msi = MsiDatabase.Open(installer.MsiPath);
        var texts = msi.Rows($"SELECT `Control`, `Text` FROM `Control` WHERE `Dialog_` = '{dialog}' AND `Type` = 'Text'")
            .ToDictionary(row => row[0]!, row => row[1] ?? "");
        var conditions = msi.Rows($"SELECT `Control_`, `Action`, `Condition` FROM `ControlCondition` WHERE `Dialog_` = '{dialog}'")
            .GroupBy(row => row[0]!)
            .ToDictionary(group => group.Key, group => group.ToDictionary(row => row[1]!, row => row[2]!));

        var uninstallControl = Assert.Single(conditions, entry =>
            entry.Value.GetValueOrDefault("Show") == UninstallCondition
            && entry.Value.GetValueOrDefault("Hide") == NotUninstallCondition).Key;
        var installControl = Assert.Single(conditions, entry =>
            entry.Value.GetValueOrDefault("Show") == NotUninstallCondition
            && entry.Value.GetValueOrDefault("Hide") == UninstallCondition).Key;

        var uninstallText = texts[uninstallControl];
        Assert.DoesNotContain("Nothing was changed", uninstallText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("everything is put back as it was", uninstallText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("everything was put back as it was", uninstallText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("program files", uninstallText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("data folder", uninstallText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("startup", uninstallText, StringComparison.OrdinalIgnoreCase);
        Assert.Matches("(?i)(cannot be restored|were not restored)", uninstallText);

        Assert.NotEqual(installControl, uninstallControl);
        Assert.NotEmpty(texts[installControl]);
    }

    [Fact]
    public void Error_1722_qualifies_uninstall_rollback_and_keeps_the_quit_guidance()
    {
        using var msi = MsiDatabase.Open(installer.MsiPath);
        var message = Assert.Single(msi.Rows("SELECT `Message` FROM `Error` WHERE `Error` = 1722"))[0]!;
        Assert.DoesNotContain("problem with this Windows Installer package", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("put everything back as it was", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Nothing was changed", message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("program files", message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("data folder", message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("cannot be restored", message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("If TranslationPortal is running, quit it, then try again.", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Error_dialog_and_uninstall_cleanup_schedule_stay_wired()
    {
        using var msi = MsiDatabase.Open(installer.MsiPath);
        Assert.Equal("ErrorDlg", Properties(msi).GetValueOrDefault("ErrorDialog"));
        var sequence = msi.Rows("SELECT `Action`, `Condition`, `Sequence` FROM `InstallExecuteSequence`")
            .ToDictionary(row => row[0]!, row => (Condition: row[1], At: int.Parse(row[2]!)));

        Assert.Equal("INSTALLEDEXE", sequence["RefuseWhileTranslationPortalRuns"].Condition);
        Assert.True(sequence["RefuseWhileTranslationPortalRuns"].At < sequence["InstallValidate"].At);
        Assert.Equal("INSTALLEDEXE AND REMOVE~=\"ALL\" AND NOT UPGRADINGPRODUCTCODE", sequence["RemoveTranslationPortalTraces"].Condition);
        Assert.InRange(sequence["RemoveTranslationPortalTraces"].At, sequence["InstallInitialize"].At + 1, sequence["RemoveFiles"].At - 1);
    }
}
