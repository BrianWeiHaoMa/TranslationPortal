using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace TranslationPortal.Tests.Support;

/// <summary>
/// Reads a compiled Windows Installer package through <c>msi.dll</c> and checks its dialog geometry and text fit at
/// Segoe UI 9 / 96 DPI, shared between published-package checks and minimal scratch-payload installer checks.
/// </summary>
internal static class InstallerPackageChecks
{
    private const int ElevationNotRequired = 8;

    private const int MsiDbOpenReadOnly = 0;

    public static Dictionary<string, string?> Properties(MsiDatabase msi) =>
        msi.Rows("SELECT `Property`, `Value` FROM `Property`").ToDictionary(row => row[0]!, row => row[1]);

    /// <summary>The conditions and places of a sequence table's actions, by action.</summary>
    public static Dictionary<string, (string? Condition, int At)> Sequence(MsiDatabase msi, string table = "InstallExecuteSequence") =>
        msi.Rows($"SELECT `Action`, `Condition`, `Sequence` FROM `{table}`").ToDictionary(row => row[0]!, row => (row[1], int.Parse(row[2]!)));

    /// <summary>
    /// The package installs for the signed-in account alone, unelevated: its scope, its folder, its registry and its codes (T4).
    /// </summary>
    public static void InstallsForThisAccountAlone(MsiDatabase msi)
    {
        Assert.True((msi.WordCount & ElevationNotRequired) != 0, $"Word Count {msi.WordCount} does not mark elevated privileges as not required.");
        var properties = Properties(msi);
        Assert.False(properties.ContainsKey("ALLUSERS"), "ALLUSERS is set: the package may install for every user.");
        Assert.False(properties.ContainsKey("MSIINSTALLPERUSER") && properties["MSIINSTALLPERUSER"] != "1");
        Assert.Equal("{C00A9EA9-05B2-49CE-8EF8-7C819705AFCC}", properties["UpgradeCode"]);

        // Every folder lies under the account's local application data or its own Start menu.
        var directories = msi.Rows("SELECT `Directory`, `Directory_Parent`, `DefaultDir` FROM `Directory`").ToDictionary(row => row[0]!, row => (Parent: row[1], Name: LongName(row[2]!)));
        Assert.All(directories, directory => Assert.True(
            directory.Key is "TARGETDIR" or "LocalAppDataFolder" or "ProgramMenuFolder" || directory.Value.Parent is not null and not "TARGETDIR",
            $"{directory.Key} lies outside the account's profile."));
        // %LOCALAPPDATA%\Programs\TranslationPortal: beside the data folder, %LOCALAPPDATA%\TranslationPortal, never in it.
        Assert.Equal(("LocalProgramsFolder", "TranslationPortal"), directories["ProgramFolder"]);
        Assert.Equal(("LocalAppDataFolder", "Programs"), directories["LocalProgramsFolder"]);

        Assert.Contains(msi.Rows("SELECT `Condition` FROM `LaunchCondition`"), row => row[0] == "Installed OR NOT ALLUSERS");
        Assert.All(msi.Rows("SELECT `Root`, `Key` FROM `Registry`"), row => Assert.Equal(("1", @"Software\TranslationPortal"), (row[0], row[1])));
        Assert.All(msi.TablesNamed("RemoveRegistry").SelectMany(_ => msi.Rows("SELECT `Root` FROM `RemoveRegistry`")), row => Assert.Equal("1", row[0]));
        Assert.Empty(msi.TablesNamed("ServiceInstall", "ServiceControl", "Driver", "ODBCDriver"));
    }

    /// <summary>
    /// What keeps a cancelled or failed removal, and a failed update, registered for an account without elevation (T4). In such
    /// an installation Windows Installer's rollback may not write its own records under HKEY_LOCAL_MACHINE, and it removes them
    /// first of all when every feature of a product goes. So the transaction that removes the files may neither remove every
    /// feature nor touch those records, and the old version of an update goes only once the new one is committed. Seen on
    /// installed packages, since nothing here installs one.
    /// </summary>
    public static void KeepsItsRegistrationThroughRollback(MsiDatabase msi)
    {
        const string KeepsRegistration = "REMOVE=\"Program\"";
        const int SetsProperty = 51;
        var actions = msi.Rows("SELECT `Action`, `Type`, `Source`, `Target` FROM `CustomAction`").ToDictionary(row => row[0]!, row => (Type: int.Parse(row[1]!), Source: row[2], Target: row[3]));
        var first = Sequence(msi);

        // The first transaction: a removal of everything, an update's of the old version included, removes Program alone.
        Assert.Equal((SetsProperty, "REMOVE", "Program"), actions["KeepRegistrationWhileFilesGo"]);
        Assert.Equal("REMOVE~=\"ALL\"", first["KeepRegistrationWhileFilesGo"].Condition);
        Assert.True(first["KeepRegistrationWhileFilesGo"].At < first["CostFinalize"].At, "The features to remove are settled before the removal is narrowed.");
        // Registration has a component, without which Windows Installer counts the feature as gone; Program has every other.
        var features = msi.Rows("SELECT `Feature_`, `Component_` FROM `FeatureComponents`").ToLookup(row => row[0]!, row => row[1]!);
        Assert.Equal(["Program", "Registration"], msi.Rows("SELECT `Feature` FROM `Feature`").Select(row => row[0]!).Order(StringComparer.Ordinal));
        Assert.Equal("Registration", Assert.Single(features["Registration"]));
        Assert.Equal(
            msi.Rows("SELECT `Component` FROM `Component`").Select(row => row[0]!).Where(component => component != "Registration").Order(StringComparer.Ordinal),
            features["Program"].Order(StringComparer.Ordinal));
        // It owns nothing the second transaction, which removes no file, shortcut or registry value, would leave behind.
        foreach (var table in new[] { "File", "Registry", "Shortcut", "RemoveFile" })
        {
            Assert.DoesNotContain(msi.Rows($"SELECT `Component_` FROM `{table}`"), row => row[0] == "Registration");
        }

        // None of the actions that write those records runs in it.
        Assert.All(["RegisterUser", "RegisterProduct", "PublishFeatures", "PublishProduct"], (string action) => Assert.Equal($"NOT {KeepsRegistration}", first[action].Condition));

        // The second transaction, once the first is committed: every feature, with no rollback and nothing placed or removed.
        Assert.Equal(KeepsRegistration, first["SEQUENCE"].Condition);
        Assert.True(first["SEQUENCE"].At > first["InstallFinalize"].At, "The registration goes before the files' transaction is committed.");
        Assert.Equal("RemoveRegistration", Properties(msi)["SEQUENCE"]);
        Assert.Equal((SetsProperty, "REMOVE", "ALL"), actions["RemoveEveryFeature"]);
        var second = Sequence(msi, "RemoveRegistration");
        Assert.All(second.Values, action => Assert.Null(action.Condition));
        Assert.Equal(
            ["RemoveEveryFeature", "DisableRollback", "CostFinalize", "InstallInitialize", "ProcessComponents", "UnpublishFeatures", "PublishProduct", "InstallFinalize"],
            second.OrderBy(action => action.Value.At).Select(action => action.Key));

        // An update: the old version goes after the new one is committed, whose files are placed whatever their file versions.
        Assert.True(first["RemoveExistingProducts"].At > first["InstallFinalize"].At, "The old version is removed inside the new one's transaction.");
        Assert.Equal("amus", Properties(msi)["REINSTALLMODE"]);
        Assert.DoesNotContain("MigrateFeatureStates", first.Keys);
        // The installer opened again places what a removal stopped between the two transactions took.
        Assert.Equal((SetsProperty, "ADDLOCAL", "ALL"), actions["PlaceEveryFeatureAgain"]);
        Assert.Equal("Installed AND NOT REMOVE AND NOT REINSTALL AND NOT ADDLOCAL", first["PlaceEveryFeatureAgain"].Condition);
        Assert.True(first["PlaceEveryFeatureAgain"].At < first["CostFinalize"].At);
    }

    /// <summary>An installer replaces every older version, and a rebuilt one of the same version, rather than registering beside it.</summary>
    public static void ReplacesUpTo(MsiDatabase msi, string version)
    {
        var upgrade = Assert.Single(msi.Rows("SELECT `UpgradeCode`, `VersionMax`, `Attributes` FROM `Upgrade` WHERE `ActionProperty` = 'WIX_UPGRADE_DETECTED'"));
        Assert.Equal(Properties(msi)["UpgradeCode"], upgrade[0]);
        Assert.Equal(version, upgrade[1]);
        const int VersionMaxInclusive = 0x200;
        Assert.Equal(VersionMaxInclusive, int.Parse(upgrade[2]!) & VersionMaxInclusive);
    }

    /// <summary>
    /// The installed copy is asked twice: before anything changes, whether a copy runs, and on a removal that is no update's,
    /// while its files are still there, to clear its traces (G22, G23).
    /// </summary>
    public static void AsksTheInstalledCopy(MsiDatabase msi)
    {
        var sequence = Sequence(msi);
        Assert.Equal("INSTALLEDEXE", sequence["RefuseWhileTranslationPortalRuns"].Condition);
        Assert.True(sequence["RefuseWhileTranslationPortalRuns"].At < sequence["InstallValidate"].At, "The running copy is looked for after files in use are.");
        // An update runs the old version's removal: the clean-up and the data question are for a real uninstall only.
        Assert.Equal("INSTALLEDEXE AND REMOVE=\"Program\" AND NOT UPGRADINGPRODUCTCODE", sequence["RemoveTranslationPortalTraces"].Condition);
        Assert.InRange(sequence["RemoveTranslationPortalTraces"].At, sequence["InstallInitialize"].At + 1, sequence["RemoveFiles"].At - 1);
        const int Deferred = 0x400;
        Assert.Equal(Deferred, int.Parse(Assert.Single(msi.Rows("SELECT `Type` FROM `CustomAction` WHERE `Action` = 'RemoveTranslationPortalTraces'"))[0]!) & Deferred);
    }

    /// <summary>
    /// The package carries no code but the published folder's: its actions ask the installed copy or set a property (T4, R9).
    /// </summary>
    public static void HoldsNoCodeOfItsOwn(MsiDatabase msi)
    {
        const int ExeFromProperty = 50;
        const int SetsProperty = 51;
        // No custom action library, WiX's or another's, is carried: the Binary table, when present, is empty.
        Assert.Empty(msi.TablesNamed("Binary").SelectMany(_ => msi.Rows("SELECT `Name` FROM `Binary`")));
        var actions = msi.Rows("SELECT `Action`, `Type`, `Source`, `Target` FROM `CustomAction`").ToLookup(row => int.Parse(row[1]!) & 0x3F);
        Assert.Equal([ExeFromProperty, SetsProperty], actions.Select(kind => kind.Key).Order());
        Assert.Equal(2, actions[ExeFromProperty].Count());
        Assert.All(actions[ExeFromProperty], action =>
        {
            Assert.Equal("INSTALLEDEXE", action[2]);
            Assert.Matches(@"^--installer-(check|remove) \[UILevel\]$", action[3]);
        });
    }

    /// <summary>A file or folder name as "short|long", "long", or a folder's "target:source": the long target name.</summary>
    public static string LongName(string name)
    {
        var target = name.Split(':')[0];
        return target.Contains('|') ? target[(target.IndexOf('|') + 1)..] : target;
    }

    public static List<string> ControlsOutsideDialog(MsiDatabase msi)
    {
        var dialogs = msi.Rows("SELECT `Dialog`, `Width`, `Height` FROM `Dialog`")
            .ToDictionary(row => row[0]!, row => (Width: int.Parse(row[1]!), Height: int.Parse(row[2]!)));
        return
        [
            .. msi.Rows("SELECT `Dialog_`, `Control`, `X`, `Y`, `Width`, `Height` FROM `Control`")
                .Where(row => int.Parse(row[2]!) + int.Parse(row[4]!) > dialogs[row[0]!].Width
                    || int.Parse(row[3]!) + int.Parse(row[5]!) > dialogs[row[0]!].Height)
                .Select(row => $"{row[0]}.{row[1]}"),
        ];
    }

    /// <summary>
    /// The words above the progress bar are the package's own. A control that follows the running action shows Windows
    /// Installer's words for it, placeholders unfilled ("Copying new files File: [1]"); action texts of the package's own would
    /// still leave them while an update removes an old version. Seen in the installer's window: nothing here installs a package.
    /// </summary>
    public static void ShowsItsOwnWordsWhileFilesMove(MsiDatabase msi)
    {
        // Of what Windows Installer reports as it runs, a control follows the bar's place alone.
        var followed = Assert.Single(msi.Rows("SELECT `Dialog_`, `Control_`, `Event`, `Attribute` FROM `EventMapping`"));
        Assert.Equal("ProgressDlg|ProgressBar|SetProgress|Progress", string.Join('|', followed));

        // Beside the two headings, one of which a condition hides, stands one line: shown, true of whatever runs, above the bar.
        const int Visible = 1;
        var conditioned = msi.Rows("SELECT `Control_` FROM `ControlCondition` WHERE `Dialog_` = 'ProgressDlg'").Select(row => row[0]!).ToHashSet();
        var line = Assert.Single(
            msi.Rows("SELECT `Control`, `Text`, `Attributes`, `Y`, `Height` FROM `Control` WHERE `Dialog_` = 'ProgressDlg' AND `Type` = 'Text'"),
            row => !conditioned.Contains(row[0]!));
        Assert.Equal("Please wait. This can take a few minutes.", line[1]);
        Assert.Equal(Visible, int.Parse(line[2]!) & Visible);
        var bar = Assert.Single(msi.Rows("SELECT `Y` FROM `Control` WHERE `Dialog_` = 'ProgressDlg' AND `Type` = 'ProgressBar'"));
        Assert.True(int.Parse(line[3]!) + int.Parse(line[4]!) <= int.Parse(bar[0]!), "The line covers the progress bar.");
    }

    public static List<string> OverflowingDialogControls(MsiDatabase msi)
    {
        var styles = msi.Rows("SELECT `TextStyle`, `FaceName`, `Size`, `StyleBits` FROM `TextStyle`")
            .ToDictionary(row => row[0]!, row => (Face: row[1]!, Points: int.Parse(row[2]!), Bold: (int.Parse(row[3] ?? "0") & 1) != 0));
        var defaultStyle = Properties(msi)["DefaultUIFont"]!;
        // An installer unit is 1/12 of the height of 10-point MS Sans Serif ("Installer Units"): 16 pixels at 96 DPI.
        const double PixelsPerUnit = 16.0 / 12;
        const int CheckBoxGlyph = 17;
        const int ButtonEdge = 6;
        const int NoPrefix = 0x20000;
        var cut = new List<string>();

        var controls = msi.Rows("SELECT `Dialog_`, `Control`, `Type`, `Width`, `Height`, `Text`, `Attributes` FROM `Control` WHERE `Type` = 'Text' OR `Type` = 'CheckBox' OR `Type` = 'PushButton'");
        // The error dialog's text is each message the package carries: its own errors and its launch conditions' refusals.
        var errorText = Assert.Single(controls, row => row[0] == "ErrorDlg" && row[1] == "ErrorText");
        var messages = msi.Rows("SELECT `Message` FROM `Error`").Concat(msi.Rows("SELECT `Description` FROM `LaunchCondition`"))
            .Select(message => errorText[..5].Append(message[0]).Append(errorText[6]).ToArray());
        foreach (var row in controls.Concat(messages))
        {
            if (row[5] is not { Length: > 0 } text)
            {
                continue;
            }

            var style = defaultStyle;
            if (Regex.Match(text, @"^\{[\\&]([^}]+)\}") is { Success: true } styled)
            {
                style = styled.Groups[1].Value;
                text = text[styled.Length..];
            }

            // Where the control takes accelerators, "&&" shows one ampersand and a lone "&" underlines the next letter.
            if ((int.Parse(row[6]!) & NoPrefix) == 0)
            {
                text = text.Replace("&&", "\u0001").Replace("&", "").Replace('\u0001', '&');
            }

            var (face, points, bold) = styles[style];
            using var font = new Font(face, points * 96f / 72, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            var edge = row[2] == "PushButton" ? ButtonEdge : 0;
            var width = (int)(int.Parse(row[3]!) * PixelsPerUnit) - (row[2] == "CheckBox" ? CheckBoxGlyph : edge);
            var height = (int)(int.Parse(row[4]!) * PixelsPerUnit) - edge;
            // A button shows one line inside its edge; a checkbox's and a text's words wrap, and what passes the foot is cut.
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | (row[2] == "PushButton" ? TextFormatFlags.SingleLine : TextFormatFlags.WordBreak);
            var drawn = TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), flags);
            if (drawn.Width > width || drawn.Height > height)
            {
                cut.Add($"{row[0]}.{row[1]} \"{text[..Math.Min(40, text.Length)]}\": {drawn.Width}×{drawn.Height} px of words in {width}×{height} px");
            }
        }

        return cut;
    }

    /// <summary>
    /// Compiles <c>TranslationPortal.Installer.wixproj</c> over a three-file minimal scratch payload into <paramref name="scratch"/>,
    /// leaving nothing in the repository tree and using only the local NuGet cache when WiX 5.0.2 is already cached (R8).
    /// </summary>
    public static string CompileMinimalInstaller(ScratchFolder scratch, string version = "0.1.0")
    {
        var publish = Path.Combine(scratch.Path, "pub");
        var intermediate = Path.Combine(scratch.Path, "obj");
        var output = Path.Combine(scratch.Path, "out");
        Directory.CreateDirectory(publish);
        Directory.CreateDirectory(intermediate);
        Directory.CreateDirectory(output);

        File.WriteAllBytes(Path.Combine(publish, "TranslationPortal.exe"), [0x4D, 0x5A]);
        File.Copy(Path.Combine(RepositoryRoot.Path, "LICENSE"), Path.Combine(publish, "LICENSE.txt"));
        File.Copy(
            Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Notices", "MICROSOFT-AND-NVIDIA-TERMS.txt"),
            Path.Combine(publish, "MICROSOFT-AND-NVIDIA-TERMS.txt"));

        var project = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal.Installer", "TranslationPortal.Installer.wixproj");
        var start = new ProcessStartInfo("dotnet")
        {
            ArgumentList =
            {
                "build",
                project,
                "-c",
                "Release",
                "--disable-build-servers",
                $"-p:ProductVersion={version}",
                $"-p:PublishFolder={publish}",
                $"-p:BaseIntermediateOutputPath={intermediate}\\",
                $"-p:IntermediateOutputPath={intermediate}\\",
                $"-p:MSBuildProjectExtensionsPath={intermediate}\\",
                $"-p:OutputPath={output}\\",
                $"-p:LicenceRtf={Path.Combine(intermediate, "Licence.rtf")}",
            },
            WorkingDirectory = RepositoryRoot.Path,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        if (HasCachedWixSdk())
        {
            var offlineConfig = scratch.File("NuGet.Config");
            File.WriteAllText(offlineConfig, "<configuration><packageSources><clear /></packageSources></configuration>");
            start.ArgumentList.Add($"-p:RestoreConfigFile={offlineConfig}");
        }

        using var build = new ChildProcess(start);
        var stdout = build.Process.StandardOutput.ReadToEndAsync();
        var stderr = build.Process.StandardError.ReadToEndAsync();
        build.Exits(TimeSpan.FromMinutes(2), "building the minimal installer package");
        var outText = stdout.GetAwaiter().GetResult();
        var errText = stderr.GetAwaiter().GetResult();
        Assert.True(build.Process.ExitCode == 0, $"WiX build exited {build.Process.ExitCode}.\n{outText}\n{errText}");

        var msi = Path.Combine(output, $"TranslationPortal-{version}-win-x64.msi");
        Assert.True(File.Exists(msi), $"Expected compiled installer at {msi}.");
        return msi;
    }

    private static bool HasCachedWixSdk()
    {
        var globalPackages = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (string.IsNullOrWhiteSpace(globalPackages))
        {
            globalPackages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        }

        return Directory.Exists(Path.Combine(globalPackages, "wixtoolset.sdk", "5.0.2"));
    }

    /// <summary>A package opened read-only through Windows Installer's own database functions.</summary>
    internal sealed class MsiDatabase : IDisposable
    {
        private readonly IntPtr handle;

        private MsiDatabase(IntPtr handle) => this.handle = handle;

        public static MsiDatabase Open(string path)
        {
            Check(MsiOpenDatabaseW(path, MsiDbOpenReadOnly, out var handle), $"open {path}");
            return new MsiDatabase(handle);
        }

        /// <summary>The summary information's Word Count: 2 compressed, 8 elevated privileges not required.</summary>
        public int WordCount
        {
            get
            {
                Check(MsiGetSummaryInformationW(handle, null, 0, out var summary), "read the summary information");
                try
                {
                    var size = 0u;
                    Check(MsiSummaryInfoGetPropertyW(summary, 15, out _, out var value, IntPtr.Zero, null, ref size), "read Word Count");
                    return value;
                }
                finally
                {
                    MsiCloseHandle(summary);
                }
            }
        }

        public IEnumerable<string> TablesNamed(params string[] names) =>
            Rows("SELECT `Name` FROM `_Tables`").Select(row => row[0]!).Where(name => names.Contains(name));

        public List<string?[]> Rows(string query)
        {
            Check(MsiDatabaseOpenViewW(handle, query, out var view), query);
            var rows = new List<string?[]>();
            try
            {
                Check(MsiViewExecute(view, IntPtr.Zero), query);
                while (MsiViewFetch(view, out var record) == 0)
                {
                    try
                    {
                        var count = MsiRecordGetFieldCount(record);
                        var row = new string?[count];
                        for (var field = 1u; field <= count; field++)
                        {
                            if (MsiRecordIsNull(record, field))
                            {
                                continue;
                            }

                            var size = 0u;
                            _ = MsiRecordGetStringW(record, field, new StringBuilder(1), ref size);
                            var text = new StringBuilder((int)size + 1);
                            size++;
                            Check(MsiRecordGetStringW(record, field, text, ref size), query);
                            row[field - 1] = text.ToString();
                        }

                        rows.Add(row);
                    }
                    finally
                    {
                        MsiCloseHandle(record);
                    }
                }
            }
            finally
            {
                MsiCloseHandle(view);
            }

            return rows;
        }

        public void Dispose() => MsiCloseHandle(handle);

        private static void Check(uint error, string what)
        {
            if (error != 0)
            {
                throw new Xunit.Sdk.XunitException($"Windows Installer error {error}: {what}");
            }
        }

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        private static extern uint MsiOpenDatabaseW(string path, nint persist, out IntPtr handle);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        private static extern uint MsiDatabaseOpenViewW(IntPtr database, string query, out IntPtr view);

        [DllImport("msi.dll")]
        private static extern uint MsiViewExecute(IntPtr view, IntPtr record);

        [DllImport("msi.dll")]
        private static extern uint MsiViewFetch(IntPtr view, out IntPtr record);

        [DllImport("msi.dll")]
        private static extern uint MsiRecordGetFieldCount(IntPtr record);

        [DllImport("msi.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool MsiRecordIsNull(IntPtr record, uint field);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        private static extern uint MsiRecordGetStringW(IntPtr record, uint field, StringBuilder value, ref uint size);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        private static extern uint MsiGetSummaryInformationW(IntPtr database, string? path, uint updateCount, out IntPtr summary);

        [DllImport("msi.dll", CharSet = CharSet.Unicode)]
        private static extern uint MsiSummaryInfoGetPropertyW(IntPtr summary, uint property, out uint dataType, out int value, IntPtr fileTime, StringBuilder? text, ref uint size);

        [DllImport("msi.dll")]
        private static extern uint MsiCloseHandle(IntPtr handle);
    }
}
