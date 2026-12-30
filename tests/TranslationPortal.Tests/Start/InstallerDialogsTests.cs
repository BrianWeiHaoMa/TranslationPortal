using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.InstallerPackageChecks;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// Non-skipped verification of the compiled per-user MSI's dialogs, cancellation and error wording, scope, removal and
/// update order, and Segoe UI 9 / 96 DPI control bounds over a minimal scratch payload (G23, T4).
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

    [Fact]
    public void The_installer_shows_its_own_words_while_it_copies_or_removes_files()
    {
        using var msi = MsiDatabase.Open(installer.MsiPath);
        ShowsItsOwnWordsWhileFilesMove(msi);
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
        // Cancelled once every file has gone, while Windows Installer deletes its backups, an uninstall puts none back.
        Assert.Contains("unless all of them", uninstallText, StringComparison.Ordinal);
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
        // An update's removal of the old version can be refused too, and the new version's files are in place then.
        Assert.Contains("unless an update had already put the new version in place", message, StringComparison.Ordinal);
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
        AsksTheInstalledCopy(msi);
    }

    [Fact]
    public void A_cancelled_or_failed_removal_and_a_failed_update_keep_the_product_registered()
    {
        using var msi = MsiDatabase.Open(installer.MsiPath);
        KeepsItsRegistrationThroughRollback(msi);
    }

    [Fact]
    public void The_installer_stays_this_accounts_own_unelevated_and_replaces_the_versions_already_installed()
    {
        using var msi = MsiDatabase.Open(installer.MsiPath);
        InstallsForThisAccountAlone(msi);
        HoldsNoCodeOfItsOwn(msi);
        ReplacesUpTo(msi, Properties(msi)["ProductVersion"]!);
    }

    [Theory]
    [InlineData("CancelDlg", "Question")]
    [InlineData("UserExitDlg", "Words")]
    [InlineData("FatalErrorDlg", "Words")]
    public void A_stopped_update_says_the_new_version_may_already_be_in_place(string dialog, string control)
    {
        using var msi = MsiDatabase.Open(installer.MsiPath);
        var text = Assert.Single(msi.Rows($"SELECT `Text` FROM `Control` WHERE `Dialog_` = '{dialog}' AND `Control` = '{control}'"))[0]!;
        // The old version is removed after the new one is committed: stopped then, the new one stays.
        Assert.Contains("unless an update", text, StringComparison.Ordinal);
        Assert.Contains("new version in place", text, StringComparison.Ordinal);
        Assert.Contains("old version may still be listed", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing was changed", text, StringComparison.OrdinalIgnoreCase);
    }
}
