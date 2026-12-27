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
    public const int ElevationNotRequired = 8;

    private const int MsiDbOpenReadOnly = 0;

    public static Dictionary<string, string?> Properties(MsiDatabase msi) =>
        msi.Rows("SELECT `Property`, `Value` FROM `Property`").ToDictionary(row => row[0]!, row => row[1]);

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
