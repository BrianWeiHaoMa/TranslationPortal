using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// The export file Settings writes (G31, State Export and import): the saved document's JSON text as Settings' own writer
/// gives it, one line feed, and the lower-case hexadecimal SHA-256 of every byte before it; never written over
/// TranslationPortal's own files (R5), and a write that fails is said.
/// </summary>
public sealed class SettingsExportTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Fact]
    public void The_file_is_the_saved_documents_text_one_line_feed_and_the_lowercase_SHA256_of_the_bytes_before_it()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Apex – 日本語", Language.Japanese, Language.English, "ミカ is Captain M.").IsSaved);
        var target = elsewhere.File("moved.tpsettings");
        File.WriteAllText(data.File("window.json"), """{"x":10,"y":20,"width":1200,"height":840,"maximized":true}""");

        Assert.True(settings.Export(target).IsSaved);

        var bytes = File.ReadAllBytes(target);
        var (text, digits) = Split(bytes);
        // Computed here, not by the product's routine.
        var expected = Encoding.ASCII.GetBytes(string.Concat(SHA256.HashData(text).Select(value => value.ToString("x2"))));
        Assert.Equal(expected, digits);
        Assert.All(digits, digit => Assert.True(digit is >= (byte)'0' and <= (byte)'9' or >= (byte)'a' and <= (byte)'f'));
        Assert.Equal(bytes.Length, text.Length + 1 + 64);
        Assert.Equal((byte)'{', text[0]);
        Assert.Equal((byte)'}', text[^1]);
        // Settings' own writer, for the document now in settings.json: the same bytes.
        Assert.Equal(File.ReadAllBytes(data.File(SettingsStore.FileName)), text);
        Assert.Equal("Apex – 日本語", JsonDocument.Parse(text).RootElement.GetProperty("profiles")[0].GetProperty("name").GetString());
    }

    [Fact]
    public void A_document_with_every_field_off_its_default_reads_back_equal_through_Settings_own_reader()
    {
        var settings = SettingsStore.Open(data.Path);
        var saved = ChangeEveryField(settings);
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        // A field added later and left out of ChangeEveryField fails here, before the export can miss it silently.
        foreach (var property in typeof(SettingsDocument).GetProperties().Where(property => property.CanWrite && property.Name != nameof(SettingsDocument.Version)))
        {
            Assert.True(Describe(property.GetValue(saved)) != Describe(property.GetValue(defaults)), $"{property.Name} is still its default.");
        }

        var target = elsewhere.File("everything.tpsettings");
        Assert.True(settings.Export(target).IsSaved);

        var (text, _) = Split(File.ReadAllBytes(target));
        var read = SettingsJson.Read(text, defaults);
        Assert.Equivalent(saved, read, strict: true);
        Assert.Equal(saved.Version, read.Version);
    }

    [Fact]
    public void An_export_over_an_earlier_builds_document_not_yet_saved_again_carries_this_builds_version()
    {
        File.WriteAllText(data.File(SettingsStore.FileName), """
            {
                "version": "0.0.9",
                "engine": "gemini",
                "recentConversationLength": 3
            }
            """);
        var settings = SettingsStore.Open(data.Path);
        var target = elsewhere.File("upgraded.tpsettings");

        Assert.True(settings.Export(target).IsSaved);

        var (text, _) = Split(File.ReadAllBytes(target));
        var root = JsonDocument.Parse(text).RootElement;
        Assert.Equal(SettingsStore.BuildVersion.ToString(), root.GetProperty("version").GetString());
        Assert.Equal("gemini", root.GetProperty("engine").GetString());
        Assert.Equal(3, root.GetProperty("recentConversationLength").GetInt32());
        // Exporting is not saving: the file the earlier build wrote is untouched.
        Assert.Contains("\"0.0.9\"", File.ReadAllText(data.File(SettingsStore.FileName)), StringComparison.Ordinal);
    }

    [Fact]
    public void An_export_into_a_folder_that_refuses_a_new_file_is_not_written_and_says_so()
    {
        var settings = SettingsStore.Open(data.Path);
        var target = elsewhere.File("refused.tpsettings");
        SettingsResult result;
        using (elsewhere.DenyCreatingFiles())
        {
            result = settings.Export(target);
        }

        Assert.Equal(SettingsOutcome.NotSaved, result.Outcome);
        Assert.Contains("not exported", result.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void An_export_onto_a_folder_is_not_written_and_says_so()
    {
        var settings = SettingsStore.Open(data.Path);
        var target = Directory.CreateDirectory(elsewhere.File("a folder")).FullName;

        var result = settings.Export(target);

        Assert.Equal(SettingsOutcome.NotSaved, result.Outcome);
        Assert.Contains("not exported", result.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.True(Directory.Exists(target));
        Assert.Empty(Directory.EnumerateFileSystemEntries(target));
    }

    [Theory]
    [InlineData("settings.json")]
    [InlineData("SETTINGS.JSON")]
    [InlineData("settings.json.new")]
    [InlineData("gemini.key")]
    public void An_export_onto_TranslationPortals_own_files_is_refused_and_leaves_their_bytes_as_they_were(string name)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Kept", Language.Japanese, Language.English, "").IsSaved);
        File.WriteAllBytes(data.File("settings.json.new"), [1, 2, 3]);
        File.WriteAllBytes(data.File("gemini.key"), [4, 5, 6]);
        var before = Directory.EnumerateFiles(data.Path).ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes);

        var result = settings.Export(Path.Combine(data.Path, name));

        Assert.Equal(SettingsOutcome.Refused, result.Outcome);
        Assert.Contains("choose another", result.Reason, StringComparison.OrdinalIgnoreCase);
        var after = Directory.EnumerateFiles(data.Path).ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes);
        Assert.Equal(before, after);
        Assert.Equal("Kept", Assert.Single(SettingsStore.Open(data.Path).Current.Profiles).Name);
    }

    public static TheoryData<string> RegisteredKeyFiles => [.. EngineRegistry.KeyFileNames];

    // The data folder's own files are every registered provider's key file and its replacement (R4), not one provider's.
    [Theory]
    [MemberData(nameof(RegisteredKeyFiles))]
    public void An_export_onto_any_registered_providers_key_file_or_its_replacement_is_refused(string name)
    {
        var settings = SettingsStore.Open(data.Path);
        File.WriteAllBytes(data.File(name), [7, 8, 9]);

        var result = settings.Export(Path.Combine(data.Path, name));

        Assert.Equal(SettingsOutcome.Refused, result.Outcome);
        Assert.Equal([7, 8, 9], File.ReadAllBytes(data.File(name)));
    }

    [Fact]
    public void An_export_onto_settings_json_named_by_a_relative_path_is_refused()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Kept", Language.Japanese, Language.English, "").IsSaved);
        var before = File.ReadAllBytes(data.File(SettingsStore.FileName));
        var roundabout = Path.Combine(data.Path, "sub", "..", SettingsStore.FileName);

        Assert.Equal(SettingsOutcome.Refused, settings.Export(roundabout).Outcome);

        Assert.Equal(before, File.ReadAllBytes(data.File(SettingsStore.FileName)));
    }

    [Fact]
    public void An_export_onto_settings_json_through_a_junction_to_the_settings_folder_is_refused()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Kept", Language.Japanese, Language.English, "").IsSaved);
        var before = Directory.EnumerateFiles(data.Path).ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes);
        var alias = elsewhere.File("alias");
        Cleanup.After(
            () =>
            {
                var junction = new ChildProcess(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{alias}\" \"{data.Path}\"") { CreateNoWindow = true, UseShellExecute = false });
                var made = Cleanup.After(
                    () =>
                    {
                        junction.Exits(EventWait.Limit, "mklink");
                        return junction.Process.ExitCode;
                    },
                    junction.Dispose);
                Assert.Equal(0, made);

                var result = settings.Export(Path.Combine(alias, SettingsStore.FileName));

                Assert.Equal(SettingsOutcome.Refused, result.Outcome);
                var after = Directory.EnumerateFiles(data.Path).ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes);
                Assert.Equal(before, after);
            },
            () =>
            {
                // The junction alone, never what it points to, whether or not the check got as far as using it.
                if (Directory.Exists(alias) && File.GetAttributes(alias).HasFlag(FileAttributes.ReparsePoint))
                {
                    Directory.Delete(alias);
                }
            });
    }

    [Fact]
    public void An_export_onto_an_existing_file_with_a_name_near_Windows_limit_replaces_it()
    {
        var settings = SettingsStore.Open(data.Path);
        var target = elsewhere.File(new string('b', 240 - SettingsExportFile.Extension.Length) + SettingsExportFile.Extension);
        File.WriteAllBytes(target, [1, 2, 3]);

        Assert.True(settings.Export(target).IsSaved);

        Assert.Equal((byte)'{', File.ReadAllBytes(target)[0]);
        Assert.Equal([Path.GetFileName(target)], Directory.EnumerateFiles(elsewhere.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void Exporting_changes_nothing_saved_and_hands_out_no_document()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetRecentConversationLength(4).IsSaved);
        var handed = 0;
        using var subscription = settings.Subscribe(_ => handed++);
        var before = settings.Current;
        var file = File.ReadAllBytes(data.File(SettingsStore.FileName));

        Assert.True(settings.Export(elsewhere.File("x.tpsettings")).IsSaved);

        Assert.Equal(1, handed);
        Assert.Same(before, settings.Current);
        Assert.Equal(file, File.ReadAllBytes(data.File(SettingsStore.FileName)));
    }

    private static string Describe(object? value) => value is System.Collections.IEnumerable items and not string
        ? string.Join(" | ", items.Cast<object>())
        : value?.ToString() ?? "none";

    /// <summary>The bytes before the file's last line feed, and those after it.</summary>
    internal static (byte[] Text, byte[] Digits) Split(byte[] bytes)
    {
        var lineFeed = Array.LastIndexOf(bytes, (byte)'\n');
        Assert.True(lineFeed > 0, "The file has no line feed.");
        Assert.NotEqual((byte)'\r', bytes[lineFeed - 1]);
        Assert.Equal(64, bytes.Length - lineFeed - 1);
        return (bytes[..lineFeed], bytes[(lineFeed + 1)..]);
    }

    internal static SettingsDocument ChangeEveryField(SettingsStore settings)
    {
        var apex = settings.CreateProfile("Apex", Language.Japanese, Language.English, "We are playing Apex Legends.").ProfileId!;
        var chat = settings.CreateProfile("Chat", Language.MandarinChinese, Language.English, "A chat.", voiceStyle: "Warm and unhurried").ProfileId!;
        Assert.True(settings.SelectProfile(apex).IsSaved);
        Assert.True(settings.SelectIncomingProfile(chat).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.PushToTalk, Hotkey.FromScanCode(0x1D, true, HotkeyModifiers.None)).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.PassThrough, Hotkey.FromScanCode(0x21, false, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift)).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Off, Hotkey.FromVirtualKey(0x91, HotkeyModifiers.Alt)).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Cancel, Hotkey.FromScanCode(0x2E, false, HotkeyModifiers.Win | HotkeyModifiers.Alt)).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Incoming, Hotkey.FromScanCode(0x44, false, HotkeyModifiers.None)).IsSaved);
        Assert.True(settings.ChooseMicrophone(new DeviceChoice("{0.0.1.00000000}.{4b1c}", "Microphone (USB Audio)")).IsSaved);
        Assert.True(settings.ChooseHeadphones(new DeviceChoice("{0.0.0.00000000}.{9d2e}", "Headphones (USB Audio)")).IsSaved);
        Assert.True(settings.ChooseCallApp(new CallAppChoice(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.")).IsSaved);
        Assert.True(settings.ChooseEngine(EngineName.Gemini).IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Gemini, Language.English, "Kore").IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Local, Language.Japanese, "jf_alpha").IsSaved);
        Assert.True(settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(settings.SetOpenMicPauseMilliseconds(SettingsRules.DefaultOpenMicPauseMilliseconds + 100).IsSaved);
        Assert.True(settings.SetOpenMicMaximumMilliseconds(SettingsRules.DefaultOpenMicMaximumMilliseconds - 1000).IsSaved);
        Assert.True(settings.SetOpenMicSensitivity(OpenMicSensitivity.High).IsSaved);
        Assert.True(settings.SetOutgoingVoiceVolume(0.6).IsSaved);
        Assert.True(settings.SetOutgoingVoiceSpeed(VoiceSpeed.Faster).IsSaved);
        Assert.True(settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.True(settings.SetModeSoundsSilenced(true).IsSaved);
        Assert.True(settings.SetSoundEffectsSilenced(true).IsSaved);
        Assert.True(settings.SetPressSoundSilenced(true).IsSaved);
        Assert.True(settings.SetWarningSoundsSilenced(true).IsSaved);
        Assert.True(settings.SetCueVolume(0.8).IsSaved);
        Assert.True(settings.SetPushToTalkTapsCancel(false).IsSaved);
        Assert.True(settings.SetMonitorVolume(0.75).IsSaved);
        Assert.True(settings.SetRecentConversationLength(3).IsSaved);
        Assert.True(settings.SetOutgoingLagLimitMilliseconds(SettingsRules.MinOutgoingLagLimitMilliseconds).IsSaved);
        Assert.True(settings.SetIncomingVoiceVolume(0.65).IsSaved);
        Assert.True(settings.SetIncomingVoiceSpeed(VoiceSpeed.Slowest).IsSaved);
        Assert.True(settings.SetIncomingPauseMilliseconds(SettingsRules.DefaultIncomingPauseMilliseconds + 150).IsSaved);
        Assert.True(settings.SetIncomingMaximumMilliseconds(SettingsRules.DefaultIncomingMaximumMilliseconds - 2000).IsSaved);
        Assert.True(settings.SetIncomingLagLimitMilliseconds(SettingsRules.MinIncomingLagLimitMilliseconds).IsSaved);
        Assert.True(settings.SetListening(true).IsSaved);
        Assert.True(settings.ChooseTheme(ThemeChoice.Dark).IsSaved);
        Assert.True(settings.ChooseTextSize(TextSize.Largest).IsSaved);
        Assert.True(settings.SetCloseToTray(true).IsSaved);
        return settings.Current;
    }
}
