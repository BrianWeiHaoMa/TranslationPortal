using System.Diagnostics;
using System.Drawing;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// The two packages a release publish makes (T4): <c>TranslationPortal-&lt;Version&gt;-win-x64.zip</c> and <c>.msi</c>, each
/// under 2 GiB and holding the published folder's files less this repository's debugging symbols. The MSI installs for
/// the signed-in account only, without elevation, into a program folder beside the data folder; it holds no code but the
/// published folder's, opens no network, shows the licence and terms for acceptance before placing files, refuses while
/// a copy runs, removes the old version inside its own transaction, and clears the app's traces only on a real uninstall.
/// Read from the package's tables, and laid out by an administrative installation, which installs nothing.
/// </summary>
public sealed class PublishedPackagesTests
{
    /// <summary>Names the folder holding both packages, for these checks to read.</summary>
    internal const string PackagesFolderVariable = "TRANSLATIONPORTAL_PACKAGES_FOLDER";

    private const long GitHubFileLimit = 2L * 1024 * 1024 * 1024;
    private const int CurrentUserRoot = 1;
    private const int MsiDbOpenReadOnly = 0;
    private const int ExeFromProperty = 50;
    private const int ElevationNotRequired = 8;

    private static readonly string[] OwnDebuggingSymbols = ["TranslationPortal.pdb", "TranslationPortal.EngineHost.pdb"];

    private static readonly string InstallerFolder = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal.Installer");

    private static string Version => typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    [Fact]
    public void No_build_or_check_makes_a_package_the_installer_project_being_outside_the_solution()
    {
        var solution = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "TranslationPortal.slnx"));
        Assert.DoesNotContain("TranslationPortal.Installer", solution, StringComparison.OrdinalIgnoreCase);
        var app = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "TranslationPortal.csproj"));
        Assert.Contains("<Target Name=\"BuildInstaller\" AfterTargets=\"ArchivePublishedFolder\" Condition=\"'$(ArchivesPublish)' == 'true'\">", app, StringComparison.Ordinal);
        Assert.Contains(@"TranslationPortal-$(Version)-win-x64.zip", app, StringComparison.Ordinal);
        Assert.Contains(@"TranslationPortal-$(Version)-win-x64.msi", app, StringComparison.Ordinal);
    }

    [Fact]
    public void The_installer_tool_is_pinned_exactly_and_no_WiX_extension_or_dialog_library_is_used()
    {
        var project = File.ReadAllText(Path.Combine(InstallerFolder, "TranslationPortal.Installer.wixproj"));
        Assert.Contains("<Project Sdk=\"WixToolset.Sdk/5.0.2\">", project, StringComparison.Ordinal);
        Assert.DoesNotContain("PackageReference", project, StringComparison.Ordinal);
        foreach (var source in Directory.EnumerateFiles(InstallerFolder, "*.wxs"))
        {
            var text = File.ReadAllText(source);
            Assert.DoesNotContain("wixext", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("WixUI", text, StringComparison.Ordinal);
            Assert.DoesNotContain("BinaryRef", text, StringComparison.Ordinal);
        }
    }

    [PublishedPackagesFact]
    public void Both_packages_are_under_two_GiB_newer_than_the_publish_and_named_for_the_version()
    {
        var published = File.GetLastWriteTimeUtc(Path.Combine(PublishedFolderFactAttribute.Folder!, "TranslationPortal.dll"));
        foreach (var package in new[] { Zip, Msi })
        {
            Assert.True(File.Exists(package), $"No package at {package}.");
            Assert.InRange(new FileInfo(package).Length, 1, GitHubFileLimit - 1);
            Assert.True(File.GetLastWriteTimeUtc(package) >= published, $"{package} is older than the publish.");
        }
    }

    [PublishedPackagesFact]
    public void The_zip_holds_the_published_folders_files_at_their_paths_and_lengths()
    {
        using var zip = ZipFile.OpenRead(Zip);
        Assert.Equal(Expected().Select(file => file.Path), zip.Entries.Select(entry => entry.FullName).Order(StringComparer.OrdinalIgnoreCase));
        var lengths = Expected().ToDictionary(file => file.Path, file => file.Length, StringComparer.OrdinalIgnoreCase);
        Assert.All(zip.Entries, entry => Assert.Equal(lengths[entry.FullName], entry.Length));
    }

    [PublishedPackagesFact]
    public void The_installers_file_table_is_the_published_folders_files_under_the_program_folder()
    {
        using var msi = MsiDatabase.Open(Msi);
        var directories = msi.Rows("SELECT `Directory`, `Directory_Parent`, `DefaultDir` FROM `Directory`").ToDictionary(row => row[0]!, row => (Parent: row[1], Name: LongName(row[2]!)));
        var componentFolder = msi.Rows("SELECT `Component`, `Directory_` FROM `Component`").ToDictionary(row => row[0]!, row => row[1]!);

        string Relative(string directory)
        {
            var parts = new List<string>();
            for (var at = directory; at != "ProgramFolder"; at = directories[at].Parent ?? throw new Xunit.Sdk.XunitException($"{directory} is outside the program folder."))
            {
                parts.Insert(0, directories[at].Name);
            }

            return string.Concat(parts.Select(part => part + "/"));
        }

        var files = msi.Rows("SELECT `FileName`, `Component_`, `FileSize` FROM `File`")
            .Select(row => (Path: Relative(componentFolder[row[1]!]) + LongName(row[0]!), Length: long.Parse(row[2]!)))
            .OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(Expected(), files);

        // %LOCALAPPDATA%\Programs\TranslationPortal: beside the data folder, %LOCALAPPDATA%\TranslationPortal, never in it.
        Assert.Equal(("LocalProgramsFolder", "TranslationPortal"), directories["ProgramFolder"]);
        Assert.Equal(("LocalAppDataFolder", "Programs"), directories["LocalProgramsFolder"]);
    }

    [PublishedPackagesFact]
    public void The_installer_needs_no_elevation_and_writes_only_to_this_accounts_profile_and_registry()
    {
        using var msi = MsiDatabase.Open(Msi);
        Assert.True((msi.WordCount & ElevationNotRequired) != 0, $"Word Count {msi.WordCount} does not mark elevated privileges as not required.");
        var properties = Properties(msi);
        Assert.False(properties.ContainsKey("ALLUSERS"), "ALLUSERS is set: the package may install for every user.");
        Assert.False(properties.ContainsKey("MSIINSTALLPERUSER") && properties["MSIINSTALLPERUSER"] != "1");

        // Every folder lies under the account's local application data or its own Start menu.
        foreach (var row in msi.Rows("SELECT `Directory`, `Directory_Parent` FROM `Directory`"))
        {
            Assert.True(row[0] is "TARGETDIR" or "LocalAppDataFolder" or "ProgramMenuFolder" || row[1] is not null and not "TARGETDIR",
                $"{row[0]} lies outside the account's profile.");
        }

        Assert.Contains(msi.Rows("SELECT `Condition` FROM `LaunchCondition`"), row => row[0] == "Installed OR NOT ALLUSERS");
        Assert.All(msi.Rows("SELECT `Root` FROM `Registry`"), row => Assert.Equal(CurrentUserRoot.ToString(), row[0]));
        Assert.All(msi.TablesNamed("RemoveRegistry").SelectMany(_ => msi.Rows("SELECT `Root` FROM `RemoveRegistry`")), row => Assert.Equal(CurrentUserRoot.ToString(), row[0]));
        Assert.Empty(msi.TablesNamed("ServiceInstall", "ServiceControl", "Driver", "ODBCDriver"));
    }

    [PublishedPackagesFact]
    public void The_installer_holds_no_code_but_the_published_folders_and_opens_no_network()
    {
        using var msi = MsiDatabase.Open(Msi);
        // No custom action library, WiX's or another's, is carried: the Binary table, when present, is empty.
        Assert.Empty(msi.TablesNamed("Binary").SelectMany(_ => msi.Rows("SELECT `Name` FROM `Binary`")));
        var actions = msi.Rows("SELECT `Action`, `Type`, `Source`, `Target` FROM `CustomAction`").ToList();
        Assert.Equal(2, actions.Count);
        Assert.All(actions, action =>
        {
            Assert.Equal(ExeFromProperty, int.Parse(action[1]!) & 0x3F);
            Assert.Equal("INSTALLEDEXE", action[2]);
            Assert.Matches(@"^--installer-(check|remove) \[UILevel\]$", action[3]);
        });

        // Every cabinet is inside the package: nothing is fetched.
        Assert.All(msi.Rows("SELECT `Cabinet` FROM `Media`"), row => Assert.StartsWith("#", row[0], StringComparison.Ordinal));
        // The licence dialog's text cites addresses for a person to read; nothing that acts names one.
        var tables = string.Join("\n", new[] { "Property", "CustomAction" }.SelectMany(table => msi.Rows($"SELECT * FROM `{table}`")).SelectMany(row => row));
        Assert.DoesNotMatch(new Regex(@"https?://(?!github\.com/BrianWeiHaoMa/TranslationPortal\b)", RegexOptions.IgnoreCase), tables);
    }

    [PublishedPackagesFact]
    public void The_installer_searches_the_installed_copy_where_it_installs_it()
    {
        using var msi = MsiDatabase.Open(Msi);
        var search = Assert.Single(msi.Rows("SELECT `Signature_`, `Path`, `Depth` FROM `DrLocator`"), row => row[1] is not null);
        Assert.Equal(@"[LocalAppDataFolder]Programs\TranslationPortal", search[1]);
        Assert.Equal("TranslationPortal.exe", LongName(Assert.Single(msi.Rows("SELECT `FileName` FROM `Signature`"))[0]!));
    }

    [PublishedPackagesFact]
    public void The_installer_refuses_while_a_copy_runs_replaces_the_old_version_inside_its_transaction_and_cleans_up_only_on_uninstall()
    {
        using var msi = MsiDatabase.Open(Msi);
        var sequence = msi.Rows("SELECT `Action`, `Condition`, `Sequence` FROM `InstallExecuteSequence`")
            .ToDictionary(row => row[0]!, row => (Condition: row[1], At: int.Parse(row[2]!)));

        Assert.Equal("INSTALLEDEXE", sequence["RefuseWhileTranslationPortalRuns"].Condition);
        Assert.True(sequence["RefuseWhileTranslationPortalRuns"].At < sequence["InstallValidate"].At, "The running copy is looked for after files in use are.");
        // Inside the transaction: a failure while new files are placed rolls the old version back in.
        Assert.InRange(sequence["RemoveExistingProducts"].At, sequence["InstallInitialize"].At + 1, sequence["InstallFiles"].At - 1);
        Assert.InRange(sequence["RemoveExistingProducts"].At, sequence["InstallInitialize"].At + 1, sequence["RemoveFiles"].At - 1);

        // An upgrade runs the old version's removal: the clean-up and the data question are for a real uninstall only.
        Assert.Equal("INSTALLEDEXE AND REMOVE~=\"ALL\" AND NOT UPGRADINGPRODUCTCODE", sequence["RemoveTranslationPortalTraces"].Condition);
        Assert.InRange(sequence["RemoveTranslationPortalTraces"].At, sequence["InstallInitialize"].At + 1, sequence["RemoveFiles"].At - 1);
        var deferred = 0x400;
        Assert.Equal(deferred, int.Parse(Assert.Single(msi.Rows("SELECT `Type` FROM `CustomAction` WHERE `Action` = 'RemoveTranslationPortalTraces'"))[0]!) & deferred);

        var upgrade = Assert.Single(msi.Rows("SELECT `UpgradeCode`, `VersionMin`, `VersionMax`, `Attributes`, `ActionProperty` FROM `Upgrade` WHERE `ActionProperty` = 'WIX_UPGRADE_DETECTED'"));
        Assert.Equal(Properties(msi)["UpgradeCode"], upgrade[0]);
        Assert.Equal(Version, upgrade[2]);
        // The same version included: a rebuilt package replaces the installed one rather than registering beside it.
        var versionMaxInclusive = 0x200;
        Assert.Equal(versionMaxInclusive, int.Parse(upgrade[3]!) & versionMaxInclusive);
    }

    [PublishedPackagesFact]
    public void A_person_accepts_the_licence_and_the_terms_before_files_are_placed()
    {
        using var msi = MsiDatabase.Open(Msi);
        var ui = msi.Rows("SELECT `Action`, `Condition`, `Sequence` FROM `InstallUISequence`").ToDictionary(row => row[0]!, row => (Condition: row[1], At: int.Parse(row[2]!)));
        Assert.Equal("NOT Installed", ui["LicenceDlg"].Condition);
        Assert.True(ui["LicenceDlg"].At < ui["ExecuteAction"].At);

        var text = Assert.Single(msi.Rows("SELECT `Text` FROM `Control` WHERE `Dialog_` = 'LicenceDlg' AND `Type` = 'ScrollableText'"))[0]!;
        var folder = PublishedFolderFactAttribute.Folder!;
        foreach (var shipped in new[] { "LICENSE.txt", "MICROSOFT-AND-NVIDIA-TERMS.txt" })
        {
            // Every word of the shipped text, in order, is in the dialog.
            var words = Regex.Split(File.ReadAllText(Path.Combine(folder, shipped)), @"[\s=\-]+").Where(word => word.Length > 0);
            var at = 0;
            foreach (var word in words.Select(RichText))
            {
                var found = text.IndexOf(word, at, StringComparison.Ordinal);
                Assert.True(found >= 0, $"The licence dialog lacks \"{word}\" of {shipped}, in order.");
                at = found + word.Length;
            }
        }

        var conditions = msi.Rows("SELECT `Action`, `Condition` FROM `ControlCondition` WHERE `Dialog_` = 'LicenceDlg' AND `Control_` = 'Install'").ToDictionary(row => row[0]!, row => row[1]);
        Assert.Equal("LicenceAccepted <> \"1\"", conditions["Disable"]);
        Assert.Equal("LicenceAccepted = \"1\"", conditions["Enable"]);
        var next = Assert.Single(msi.Rows("SELECT `Event`, `Argument`, `Condition` FROM `ControlEvent` WHERE `Dialog_` = 'LicenceDlg' AND `Control_` = 'Install'"));
        Assert.Equal("EndDialog|Return|LicenceAccepted = \"1\"", string.Join('|', next));
    }

    [PublishedPackagesFact]
    public void An_installation_with_an_interface_shows_why_it_failed_in_its_own_error_dialog()
    {
        using var msi = MsiDatabase.Open(Msi);
        // Without a valid error dialog Windows Installer only logs an error, and the person sees no reason at all.
        Assert.Equal("ErrorDlg", Properties(msi).GetValueOrDefault("ErrorDialog"));
        var dialog = Assert.Single(msi.Rows("SELECT `Attributes`, `Control_First` FROM `Dialog` WHERE `Dialog` = 'ErrorDlg'"));
        const int ErrorDialogStyle = 0x10000;
        Assert.Equal(ErrorDialogStyle, int.Parse(dialog[0]!) & ErrorDialogStyle);
        Assert.Equal("ErrorText", dialog[1]);
        const int Visible = 1;
        var errorText = Assert.Single(msi.Rows("SELECT `Type`, `Attributes` FROM `Control` WHERE `Dialog_` = 'ErrorDlg' AND `Control` = 'ErrorText'"));
        Assert.Equal("Text", errorText[0]);
        Assert.Equal(Visible, int.Parse(errorText[1]!) & Visible);

        // The seven buttons Windows Installer chooses among for each message, unlinked from the tab order, each named for
        // the answer it gives.
        var buttons = msi.Rows("SELECT `Control`, `Control_Next`, `Attributes`, `Text` FROM `Control` WHERE `Dialog_` = 'ErrorDlg' AND `Type` = 'PushButton'")
            .ToDictionary(row => row[0]!, row => (Next: row[1], Attributes: int.Parse(row[2]!), Caption: row[3]));
        Assert.All(buttons.Values, button => Assert.Null(button.Next));
        Assert.All(buttons.Values, button => Assert.Equal(Visible, button.Attributes & Visible));
        var answers = msi.Rows("SELECT `Control_`, `Event`, `Argument` FROM `ControlEvent` WHERE `Dialog_` = 'ErrorDlg'")
            .Select(row => row[1] == "EndDialog" && buttons.TryGetValue(row[0]!, out var button)
                ? $"{row[2]}={button.Caption}"
                : throw new Xunit.Sdk.XunitException($"{string.Join('|', row)} is not an error button's EndDialog."));
        Assert.Equal(
            ["ErrorAbort=Cancel", "ErrorCancel=Cancel", "ErrorIgnore=&Ignore", "ErrorNo=&No", "ErrorOk=OK", "ErrorRetry=&Retry", "ErrorYes=&Yes"],
            answers.Order(StringComparer.Ordinal));

        // A refusal from the installed copy ends its program nonzero: Windows Installer's own words would blame the package.
        var programFailed = Assert.Single(msi.TablesNamed("Error").SelectMany(_ => msi.Rows("SELECT `Message` FROM `Error` WHERE `Error` = 1722")))[0]!;
        Assert.DoesNotContain("problem with this Windows Installer package", programFailed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("If TranslationPortal is running, quit it, then try again.", programFailed, StringComparison.Ordinal);
    }

    [PublishedPackagesFact]
    public void Every_installer_control_lies_inside_its_dialog()
    {
        using var msi = MsiDatabase.Open(Msi);
        var dialogs = msi.Rows("SELECT `Dialog`, `Width`, `Height` FROM `Dialog`").ToDictionary(row => row[0]!, row => (Width: int.Parse(row[1]!), Height: int.Parse(row[2]!)));
        var outside = msi.Rows("SELECT `Dialog_`, `Control`, `X`, `Y`, `Width`, `Height` FROM `Control`")
            .Where(row => int.Parse(row[2]!) + int.Parse(row[4]!) > dialogs[row[0]!].Width || int.Parse(row[3]!) + int.Parse(row[5]!) > dialogs[row[0]!].Height)
            .Select(row => $"{row[0]}.{row[1]}");
        Assert.Empty(outside);
    }

    [PublishedPackagesFact]
    public void The_words_of_every_installer_dialog_fit_their_control_uncut()
    {
        using var msi = MsiDatabase.Open(Msi);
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

        Assert.Empty(cut);
    }

    [PublishedPackagesFact]
    public void The_installer_names_its_product_and_publisher_and_starts_the_installed_copy_from_the_Start_menu()
    {
        using var msi = MsiDatabase.Open(Msi);
        var properties = Properties(msi);
        Assert.Equal("TranslationPortal", properties["ProductName"]);
        Assert.Equal("Brian Wei Hao Ma", properties["Manufacturer"]);
        Assert.Equal(Version, properties["ProductVersion"]);
        Assert.Equal("TranslationPortal.ico", properties["ARPPRODUCTICON"]);
        Assert.Single(msi.Rows("SELECT `Name` FROM `Icon` WHERE `Name` = 'TranslationPortal.ico'"));

        var shortcut = Assert.Single(msi.Rows("SELECT `Directory_`, `Name`, `Target`, `WkDir` FROM `Shortcut`"));
        Assert.Equal("ProgramMenuFolder|TranslationPortal|[ProgramFolder]TranslationPortal.exe|ProgramFolder", string.Join('|', shortcut[0], LongName(shortcut[1]!), shortcut[2], shortcut[3]));

        // Start with Windows from the installed copy fits Windows' 260 characters on this account (S15).
        var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "TranslationPortal", "TranslationPortal.exe");
        Assert.InRange(new WindowsStartup(WindowsStartup.RunKey, installed).Command.Length, 1, WindowsStartup.LongestCommand);
    }

    [PublishedPackagesFact]
    public void An_administrative_installation_lays_out_the_published_folders_files_byte_for_byte()
    {
        using var scratch = new ScratchFolder();
        var target = Path.Combine(scratch.Path, "image");
        using (var install = new ChildProcess(new ProcessStartInfo("msiexec.exe")
        {
            ArgumentList = { "/a", Msi, "/qn", $"TARGETDIR={target}", "/l*v", Path.Combine(scratch.Path, "admin.log") },
            UseShellExecute = false,
        }))
        {
            install.Exits(TimeSpan.FromMinutes(10), "the administrative installation");
            Assert.True(install.Process.ExitCode == 0, $"msiexec /a exited {install.Process.ExitCode}; see {Path.Combine(scratch.Path, "admin.log")}.");
        }

        var exe = Assert.Single(Directory.EnumerateFiles(target, "TranslationPortal.exe", SearchOption.AllDirectories));
        var laidOut = Path.GetDirectoryName(exe)!;
        var published = PublishedFolderFactAttribute.Folder!;
        Assert.Equal(Expected().Select(file => file.Path), ThirdPartyNoticesIndex.FilesOf(laidOut).Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(Expected(), file => Assert.True(
            File.ReadAllBytes(Path.Combine(published, file.Path)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(laidOut, file.Path))),
            $"{file.Path} differs from the published folder's."));
    }

    private static string Zip => Path.Combine(PublishedPackagesFactAttribute.Folder!, $"TranslationPortal-{Version}-win-x64.zip");

    private static string Msi => Path.Combine(PublishedPackagesFactAttribute.Folder!, $"TranslationPortal-{Version}-win-x64.msi");

    private static List<(string Path, long Length)> Expected()
    {
        var folder = PublishedFolderFactAttribute.Folder!;
        var files = ThirdPartyNoticesIndex.FilesOf(folder);
        Assert.Contains("TranslationPortal.pdb", files);
        return [.. files
            .Where(file => !OwnDebuggingSymbols.Contains(file, StringComparer.OrdinalIgnoreCase))
            .Select(file => (file, new FileInfo(Path.Combine(folder, file)).Length))
            .OrderBy(file => file.file, StringComparer.OrdinalIgnoreCase)];
    }

    private static Dictionary<string, string?> Properties(MsiDatabase msi) =>
        msi.Rows("SELECT `Property`, `Value` FROM `Property`").ToDictionary(row => row[0]!, row => row[1]);

    // Text as rich text writes it: braces and backslashes escaped, every character past ASCII as \uN?.
    private static string RichText(string text) =>
        string.Concat(text.Select(c => c is '\\' or '{' or '}' ? $"\\{c}" : c > 126 ? $"\\u{(short)c}?" : c.ToString()));

    // A file or folder name as "short|long", "long", or a folder's "target:source": the long target name.
    private static string LongName(string name)
    {
        var target = name.Split(':')[0];
        return target.Contains('|') ? target[(target.IndexOf('|') + 1)..] : target;
    }

    /// <summary>A package opened read-only through Windows Installer's own database functions.</summary>
    private sealed class MsiDatabase : IDisposable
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
