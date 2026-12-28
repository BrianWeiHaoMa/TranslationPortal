using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using TranslationPortal.Engines;
using TranslationPortal.Start;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Start;

/// <summary>
/// The archive a publish makes is the product as it reaches a PC (T4, Foundations Runtime and Packaging): extracted, it is
/// the published folder less this repository's own debugging symbols, self-contained, with a text telling its user how to
/// start, set up and remove TranslationPortal that asks them to install VB-CABLE and nothing else (G2, P1).
/// </summary>
public sealed partial class PublishedArchiveTests
{
    /// <summary>Names a folder the archive was extracted to, for these checks and the published folder's checks to read.</summary>
    internal const string ExtractedArchiveVariable = "TRANSLATIONPORTAL_EXTRACTED_ARCHIVE";

    private const string UserTextName = "README.txt";

    private const string LicenceSection = "Licence, notices and terms";

    private const string ExclusionsKeyPath = @"HKCU:\Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications";

    // Built from this repository with the building PC's folders in them; every other file of the folder is archived.
    private static readonly string[] OwnDebuggingSymbols = ["TranslationPortal.pdb", "TranslationPortal.EngineHost.pdb"];

    private static readonly string UserText =
        File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Packaging", UserTextName)).ReplaceLineEndings("\n");

    [Fact]
    public void The_text_for_the_user_is_in_the_app_folder_as_written()
    {
        Assert.Equal(UserText, File.ReadAllText(Path.Combine(EngineHostDeploymentTests.AppFolder, UserTextName)).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void The_text_names_vb_cable_and_where_to_get_it_as_the_one_thing_to_install_and_asks_for_nothing_else()
    {
        var install = Section("Install VB-CABLE for your call");

        Assert.Contains("VB-CABLE", install, StringComparison.Ordinal);
        Assert.Single(Address().Matches(install));
        Assert.Contains("https://vb-audio.com/Cable/", install, StringComparison.Ordinal);
        Assert.Contains("Nothing else needs to be installed", install, StringComparison.Ordinal);
        foreach (var asked in new[] { ".NET", "Visual C++", "redistributable", "runtime", "Run as administrator", "WebView2" })
        {
            Assert.DoesNotContain(asked, UserText, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void The_text_says_how_to_start_point_a_call_app_at_the_virtual_microphone_and_find_the_notices()
    {
        var start = Section("Start");
        Assert.Contains("TranslationPortal.exe", start, StringComparison.Ordinal);
        Assert.Contains("navigation rail to open Audio", start, StringComparison.Ordinal);
        Assert.Contains("the virtual microphone Audio names, \"CABLE Output (VB-Audio Virtual Cable)\" as VB-CABLE installs it,", Section("To make your first call"), StringComparison.Ordinal);
        Assert.Contains("Pin to Start", start, StringComparison.Ordinal);
        Assert.Contains("Pin to taskbar", start, StringComparison.Ordinal);
        Assert.Contains(ThirdPartyNoticesIndex.FileName, Section(LicenceSection), StringComparison.Ordinal);
    }

    [Fact]
    public void The_engine_step_says_the_engines_differ_in_languages_and_where_each_engines_are_listed()
    {
        var engine = Regex.Replace(Section("Try it in your headphones first"), @"\s+", " ");
        engine = engine[engine.IndexOf("1. Engine.", StringComparison.Ordinal)..engine.IndexOf("2. Microphone & headphones.", StringComparison.Ordinal)];

        // True of this build and of one with more cloud providers (G4): the three every engine offers, more on a cloud one.
        Assert.Contains("every engine offers English, Japanese and Mandarin Chinese, and a cloud engine", engine, StringComparison.Ordinal);
        Assert.Contains("offers more", engine, StringComparison.Ordinal);
        // Engines shows one engine's detail beside its list, and every engine in Compare all.
        Assert.Contains("Each engine's detail lists the languages it offers", engine, StringComparison.Ordinal);
        Assert.Contains("Compare all", engine, StringComparison.Ordinal);
        Assert.DoesNotContain("card", engine, StringComparison.Ordinal);
    }

    [Fact]
    public void The_first_call_takes_the_apps_setup_steps_in_order_apart_from_what_is_optional_naming_each_control_one_way()
    {
        var firstCall = Regex.Replace(Section("Try it in your headphones first") + Section("To make your first call"), @"\s+", " ");
        var optional = Regex.Replace(Section("Optional"), @"\s+", " ");
        // The private test needs no VB-CABLE (G29), so the text leads with it: the test, then what to install, then the call.
        var sections = new[] { "Start", "Try it in your headphones first", "Install VB-CABLE for your call", "To make your first call", "Optional" }
            .Select(heading => UserText.IndexOf($"\n{heading}\n", StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, sections);
        Assert.Equal(sections.Order(), sections);

        // The order of Session's first three setup rows, the private test, then the call's setup and the first translation.
        var steps = new[] { "1. Engine.", "2. Microphone & headphones.", "3. Profile.", "4. Test in headphones.", "5. Virtual microphone and your call app.", "6. Start translating." }
            .Select(step => firstCall.IndexOf(step, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, steps);
        Assert.Equal(steps.Order(), steps);
        Assert.Contains("only you hear it", firstCall, StringComparison.Ordinal);
        Assert.Contains("offers Try in headphones", firstCall, StringComparison.Ordinal);
        Assert.Contains("Set up call app beside Start translating", firstCall, StringComparison.Ordinal);
        Assert.Contains("Open Google AI Studio", firstCall, StringComparison.Ordinal);

        Assert.Contains("In Audio, under Your call app, choose your running call app", firstCall, StringComparison.Ordinal);
        Assert.Contains("Your first profile is selected automatically", firstCall, StringComparison.Ordinal);
        Assert.Contains("Saving the key selects Gemini if the selected Local engine is unready", firstCall, StringComparison.Ordinal);
        Assert.Contains("works without VB-CABLE", firstCall, StringComparison.Ordinal);
        // Both test controls, each by its one name and place.
        Assert.Contains("choose Test in headphones on Session's empty transcript", firstCall, StringComparison.Ordinal);
        Assert.Contains("Test in headphones switch at the top of the transcript", firstCall, StringComparison.Ordinal);
        Assert.Contains("four rows, Engine, Microphone & headphones, Profile and Virtual microphone", firstCall, StringComparison.Ordinal);
        // A Settings view is named as the rail shows it, so "Incoming" never reads as the header's Incoming switch.
        foreach (var view in new[] { "Outgoing", "Incoming", "Hotkeys & sounds", "Voices", "General" })
        {
            Assert.Contains($"Settings → {view}", optional, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("In Settings,", UserText, StringComparison.Ordinal);
        Assert.DoesNotContain("Settings under", UserText, StringComparison.Ordinal);
        Assert.Contains("Hear each translation when it plays to the call, at your own headphone volume.", UserText);

        foreach (var name in new[] { "Translate on/off", "Conversation memory", "Your mic in the call", "Hear the translation" })
        {
            Assert.Contains(name, UserText, StringComparison.Ordinal);
        }

        foreach (var old in new[] { "Test without a call", "Audio Devices", "use Incoming to choose your running call app", "each opening the view that fixes it", "or turn on the Test in headphones switch", "Use a separate profile for Incoming" })
        {
            Assert.DoesNotContain(old, UserText, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void The_text_says_how_to_remove_the_folder_the_app_writes_and_both_crash_report_exclusions_it_adds()
    {
        var remove = Section("Remove TranslationPortal");

        Assert.Contains(@"%LOCALAPPDATA%\TranslationPortal", remove, StringComparison.Ordinal);
        // The exclusions the app adds for the current user (S13), by the file names it gives Windows Error Reporting.
        Assert.Contains(
            "When TranslationPortal starts, it asks Windows Error Reporting, for your Windows account, not to report crashes of\n" +
            $"   TranslationPortal.exe, and, once it first tries to start the local models, of {EngineHostWire.HostFileName}. To\n" +
            "   remove whichever of those entries it added, run this in PowerShell. It prints nothing when it is done:",
            remove, StringComparison.Ordinal);
        _ = RemovalCommand();
    }

    [Fact]
    public void The_text_says_how_to_update_in_place_keeping_settings_and_Start_with_Windows_before_removal()
    {
        Assert.True(UserText.IndexOf("\nUpdate an existing copy\n", StringComparison.Ordinal) < UserText.IndexOf("\nRemove TranslationPortal\n", StringComparison.Ordinal));
        var update = Regex.Replace(Section("Update an existing copy"), @"\s+", " ");

        // Start with Windows names the old path (S15), so the new copy takes that exact place, whole, not merged in.
        foreach (var said in new[]
        {
            @"%LOCALAPPDATA%\TranslationPortal", "keep that folder",
            "right-click its icon in the notification area and choose Quit TranslationPortal",
            "a new, empty folder beside this one, not inside it",
            "move the new folder to this folder's exact place and name", "Do not copy the new files into this folder",
            "Start with Windows then keeps starting the new version", "version under About in Settings → General",
        })
        {
            Assert.Contains(said, update, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Delete the folder %LOCALAPPDATA%", update, StringComparison.Ordinal);
    }

    [Fact]
    public void The_text_tells_a_user_of_either_package_how_to_start_update_and_remove_it()
    {
        var start = Regex.Replace(Section("Start"), @"\s+", " ");
        Assert.Contains("TranslationPortal-<version>-win-x64.msi", start, StringComparison.Ordinal);
        Assert.Contains("TranslationPortal-<version>-win-x64.zip", start, StringComparison.Ordinal);
        Assert.Contains("tick that you accept them, and choose Install", start, StringComparison.Ordinal);
        Assert.Contains(@"%LOCALAPPDATA%\Programs\TranslationPortal, asks for no administrator rights", start, StringComparison.Ordinal);

        var update = Regex.Replace(Section("Update an existing copy"), @"\s+", " ");
        Assert.Contains("Open the new version's installer and choose Install", update, StringComparison.Ordinal);
        Assert.Contains("the installer says to quit it and changes nothing", update, StringComparison.Ordinal);

        // The uninstall asks once, keeps the shared data folder by default, and removes what the app added.
        var remove = Regex.Replace(Section("Remove TranslationPortal"), @"\s+", " ");
        Assert.Contains("Windows Settings → Apps → Installed apps", remove, StringComparison.Ordinal);
        Assert.Contains(@"whether to delete %LOCALAPPDATA%\TranslationPortal as well", remove, StringComparison.Ordinal);
        Assert.Contains("every copy on your Windows account: No, the default, keeps it", remove, StringComparison.Ordinal);
        Assert.Contains("both Windows Error Reporting entries described in step 5", remove, StringComparison.Ordinal);
        // Every copy shares the data folder: removing an extracted copy deletes it only when no copy stays, an installed one included.
        Assert.Contains(@"4. If no other copy of TranslationPortal stays on this PC, an installed one included, delete the folder %LOCALAPPDATA%\TranslationPortal", remove, StringComparison.Ordinal);
        Assert.True(remove.IndexOf("If you installed", StringComparison.Ordinal) < remove.IndexOf("If you extracted the archive", StringComparison.Ordinal));
    }

    [Fact]
    public void The_text_says_to_quit_from_the_notification_area_when_closing_keeps_TranslationPortal_running()
    {
        var remove = Section("Remove TranslationPortal");

        Assert.Contains(
            "Quit TranslationPortal: close its window,\n   or, while Keep running when I close the window is on in Settings → General, right-click its icon in the\n" +
            "   notification area and choose Quit TranslationPortal.",
            remove, StringComparison.Ordinal);
        Assert.DoesNotContain("When you close", UserText, StringComparison.Ordinal);
    }

    // The app's exclusion exists once it has started, the host's only once the local engine has; the key, once either has.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void The_texts_removal_command_removes_whichever_exclusions_exist_and_reports_no_error(bool appExcluded, bool hostExcluded)
    {
        var scratch = $@"Software\TranslationPortal.Tests.{Guid.NewGuid():N}";
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(scratch + @"\ExcludedApplications"))
            {
                if (appExcluded)
                {
                    key.SetValue("TranslationPortal.exe", 1, RegistryValueKind.DWord);
                }

                if (hostExcluded)
                {
                    key.SetValue(EngineHostWire.HostFileName, 1, RegistryValueKind.DWord);
                }

                key.SetValue("Other.exe", 1, RegistryValueKind.DWord);
            }

            var (output, errors) = RunInWindowsPowerShell(RemovalCommandAt($@"HKCU:\{scratch}\ExcludedApplications"));

            Assert.Equal("", errors);
            Assert.Equal("", output);
            using var after = Registry.CurrentUser.OpenSubKey(scratch + @"\ExcludedApplications")!;
            Assert.Equal(["Other.exe"], after.GetValueNames());
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(scratch, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void The_texts_removal_command_reports_no_error_when_no_exclusion_was_ever_added()
    {
        var scratch = $@"Software\TranslationPortal.Tests.{Guid.NewGuid():N}";
        try
        {
            var (output, errors) = RunInWindowsPowerShell(RemovalCommandAt($@"HKCU:\{scratch}\ExcludedApplications"));

            Assert.Equal("", errors);
            Assert.Equal("", output);
            Assert.Null(Registry.CurrentUser.OpenSubKey(scratch));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(scratch, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void The_text_covers_both_directions_and_listening_and_quotes_no_specification_label()
    {
        Assert.Contains("incoming", UserText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Listening", UserText, StringComparison.Ordinal);
        Assert.Empty(SpecificationLabel().Matches(UserText));
    }

    [Fact]
    public void The_text_names_the_mit_licence_of_translationportals_own_code_and_the_terms_that_using_it_accepts_for_others_files()
    {
        var section = Section(LicenceSection);

        Assert.Contains($"TranslationPortal's own code is under the MIT licence in {LicenceAndTermsTests.LicenceName} in this folder.", section, StringComparison.Ordinal);
        // Microsoft's and NVIDIA's licences require recipients to agree: the text names the terms and says that using it
        // accepts them, and that they reach no further than those files.
        Assert.Contains(LicenceAndTermsTests.TermsName, section, StringComparison.Ordinal);
        Assert.Contains("By installing,\nextracting, starting or passing on TranslationPortal you agree to those terms for those files.", section, StringComparison.Ordinal);
        Assert.Contains("They govern only those\nfiles and add nothing to the MIT licence.", section, StringComparison.Ordinal);
    }

    [PublishedFolderFact]
    public void Each_published_folder_carries_its_runtime_the_text_for_the_user_and_the_notices_index()
    {
        foreach (var folder in new[] { PublishedFolderFactAttribute.Folder!, ExtractedArchiveFactAttribute.Folder }.OfType<string>())
        {
            // Self-contained: the runtimes are named as included and their files are beside the app, so a start on a PC
            // with .NET installed proves nothing a PC without it would not show.
            Assert.Equal(["Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App"], IncludedFrameworks(folder, "TranslationPortal.runtimeconfig.json"));
            Assert.Equal(["Microsoft.NETCore.App"], IncludedFrameworks(folder, "TranslationPortal.EngineHost.runtimeconfig.json"));
            Assert.True(File.Exists(Path.Combine(folder, "coreclr.dll")), $"coreclr.dll is not in {folder}.");
            Assert.Equal(UserText, File.ReadAllText(Path.Combine(folder, UserTextName)).ReplaceLineEndings("\n"));
            Assert.True(File.Exists(Path.Combine(folder, ThirdPartyNoticesIndex.FileName)), $"{ThirdPartyNoticesIndex.FileName} is not in {folder}.");
        }
    }

    [ExtractedArchiveFact]
    public void The_extracted_archive_holds_every_file_of_the_published_folder_at_its_path_with_its_bytes_less_this_repositorys_debugging_symbols()
    {
        var published = PublishedFolderFactAttribute.Folder!;
        var extracted = ExtractedArchiveFactAttribute.Folder!;
        Assert.NotEqual(published, extracted, StringComparer.OrdinalIgnoreCase);
        var publishedFiles = ThirdPartyNoticesIndex.FilesOf(published);
        Assert.Contains("TranslationPortal.pdb", publishedFiles);

        var expected = publishedFiles.Where(file => !OwnDebuggingSymbols.Contains(file, StringComparer.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Equal(expected, ThirdPartyNoticesIndex.FilesOf(extracted).Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(expected, file => Assert.True(SameBytes(Path.Combine(published, file), Path.Combine(extracted, file)), $"{file} differs from the published folder's."));

        // The folder came from the archive this publish made beside its build output: the same entries at the same paths
        // and lengths, written after the publish.
        var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
        var archive = Path.GetFullPath(Path.Combine(published, "..", "..", "..", $"TranslationPortal-{version}-win-x64.zip"));
        Assert.True(File.Exists(archive), $"No archive at {archive}.");
        Assert.True(File.GetLastWriteTimeUtc(archive) >= File.GetLastWriteTimeUtc(Path.Combine(published, "TranslationPortal.dll")), $"{archive} is older than the publish.");
        using var zip = ZipFile.OpenRead(archive);
        Assert.Equal(expected, zip.Entries.Select(entry => entry.FullName).Order(StringComparer.OrdinalIgnoreCase));
        Assert.All(zip.Entries, entry => Assert.Equal(new FileInfo(Path.Combine(extracted, entry.FullName)).Length, entry.Length));
    }

    private static string[] IncludedFrameworks(string folder, string runtimeConfig)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, runtimeConfig)));
        var options = document.RootElement.GetProperty("runtimeOptions");
        Assert.False(options.TryGetProperty("frameworks", out _), $"{runtimeConfig} in {folder} asks for an installed runtime.");
        return [.. options.GetProperty("includedFrameworks").EnumerateArray().Select(framework => framework.GetProperty("name").GetString()!).Order(StringComparer.Ordinal)];
    }

    // The one command line of the removal steps, pinned whole before any check redirects and runs it.
    private static string RemovalCommand()
    {
        var command = Assert.Single(Section("Remove TranslationPortal").Split('\n'), line => line.TrimStart().StartsWith("Remove-ItemProperty ", StringComparison.Ordinal)).Trim();
        Assert.Equal(
            @$"Remove-ItemProperty -Path '{ExclusionsKeyPath}' -Name 'TranslationPortal.exe','{EngineHostWire.HostFileName}' -ErrorAction SilentlyContinue",
            command);
        return command;
    }

    // The removal command aimed at a scratch key instead; refused unless the real key is gone from it, so a check can never
    // remove this PC's own exclusions.
    private static string RemovalCommandAt(string scratchKeyPath)
    {
        var command = RemovalCommand().Replace(ExclusionsKeyPath, scratchKeyPath, StringComparison.Ordinal);
        Assert.Contains(scratchKeyPath, command, StringComparison.Ordinal);
        Assert.DoesNotContain("Windows Error Reporting", command, StringComparison.OrdinalIgnoreCase);
        return command;
    }

    // Windows PowerShell 5.1, which every Windows 11 has; what its console shows in red arrives here as error output.
    private static (string Output, string Errors) RunInWindowsPowerShell(string command)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", command })
        {
            start.ArgumentList.Add(argument);
        }

        var powerShell = new ChildProcess(start);
        return Cleanup.After(
            () =>
            {
                var errors = powerShell.Process.StandardError.ReadToEndAsync();
                var output = powerShell.Process.StandardOutput.ReadToEndAsync();
                powerShell.Exits(EventWait.Limit, "Windows PowerShell");
                return (output.Result.Trim(), errors.Result.Trim());
            },
            powerShell.Dispose);
    }

    private static bool SameBytes(string first, string second)
    {
        if (new FileInfo(first).Length != new FileInfo(second).Length)
        {
            return false;
        }

        using var a = File.OpenRead(first);
        using var b = File.OpenRead(second);
        return SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b));
    }

    // The text under one heading of the text for the user, up to the next.
    private static string Section(string heading)
    {
        var start = UserText.IndexOf($"\n{heading}\n{new string('-', heading.Length)}\n", StringComparison.Ordinal);
        Assert.True(start >= 0, $"The text for the user has no section \"{heading}\".");
        var next = Heading().Match(UserText, start + heading.Length + 2);
        return UserText[start..(next.Success ? next.Index : UserText.Length)];
    }

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex Address();

    [GeneratedRegex(@"\n[^\n]+\n-+\n")]
    private static partial Regex Heading();

    // The labels the specifications cite each other by; a user knows none of them.
    [GeneratedRegex(@"\b(E[1-6]|F[1-4]|[GNLSRPT]\d+)\b")]
    private static partial Regex SpecificationLabel();
}
