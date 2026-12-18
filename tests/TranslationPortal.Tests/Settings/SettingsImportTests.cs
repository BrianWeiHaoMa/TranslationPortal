using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// Importing an export file into Settings (G31, State Export and import): the file is read and checked once; a damaged
/// file, or a later version's, is refused and changes nothing; an earlier version's is upgraded as it reads; a confirmed
/// import replaces everything saved with exactly the document read, by the one move every change makes.
/// </summary>
public sealed class SettingsImportTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();
    private readonly ScratchFolder otherPc = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
        otherPc.Dispose();
    }

    /// <summary>An export file over <paramref name="json"/>, its hash computed here rather than by the product's routine.</summary>
    internal static byte[] Seal(byte[] json) =>
        [.. json, (byte)'\n', .. Encoding.ASCII.GetBytes(string.Concat(SHA256.HashData(json).Select(value => value.ToString("x2"))))];

    internal static byte[] Seal(JsonNode json) => Seal(Encoding.UTF8.GetBytes(json.ToJsonString()));

    [Fact]
    public void A_confirmed_import_replaces_everything_with_the_files_document_in_one_save()
    {
        var source = SettingsStore.Open(otherPc.Path);
        var apex = source.CreateProfile("Apex", Language.Japanese, Language.English, "Apex Legends.").ProfileId!;
        Assert.True(source.SelectProfile(apex).IsSaved);
        Assert.True(source.ChooseTheme(ThemeChoice.Light).IsSaved);
        var file = elsewhere.File("moved.tpsettings");
        Assert.True(source.Export(file).IsSaved);

        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Only here", Language.English, Language.Japanese, "").IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Off, Hotkey.FromScanCode(0x44, false, HotkeyModifiers.None)).IsSaved);
        var handed = new List<SettingsDocument>();
        using var _ = settings.Subscribe(handed.Add);
        handed.Clear();

        var reading = settings.ReadImport(file);

        Assert.Null(reading.Refusal);
        Assert.Empty(handed);
        var result = settings.Import(reading.Import!);

        Assert.True(result.IsSaved, result.Reason);
        var document = Assert.Single(handed);
        Assert.Same(document, settings.Current);
        // Replaced, not merged: the profile only this PC had is gone and the file's unassigned off hotkey is unassigned.
        Assert.Equal(["Apex"], document.Profiles.Select(profile => profile.Name));
        Assert.Equal(apex, document.SelectedProfileId);
        Assert.Null(document.HotkeyFor(HotkeyAction.Off));
        Assert.Equal(ThemeChoice.Light, document.Theme);
        Assert.Equal(File.ReadAllBytes(otherPc.File(SettingsStore.FileName)), File.ReadAllBytes(data.File(SettingsStore.FileName)));
        Assert.Equal([data.File(SettingsStore.FileName)], Directory.EnumerateFileSystemEntries(data.Path));
    }

    [Fact]
    public void The_document_saved_is_the_one_read_even_when_the_file_changed_or_went_after_it_was_read()
    {
        var file = elsewhere.File("moved.tpsettings");
        var source = SettingsStore.Open(otherPc.Path);
        Assert.True(source.CreateProfile("As shown", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(source.Export(file).IsSaved);

        var changed = SettingsStore.Open(data.Path);
        var reading = changed.ReadImport(file);
        Assert.True(source.CreateProfile("Added later", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(source.Export(file).IsSaved);
        Assert.True(changed.Import(reading.Import!).IsSaved);
        Assert.Equal(["As shown"], changed.Current.Profiles.Select(profile => profile.Name));

        using var other = new ScratchFolder();
        var gone = SettingsStore.Open(other.Path);
        reading = gone.ReadImport(file);
        File.Delete(file);
        Assert.True(gone.Import(reading.Import!).IsSaved);
        Assert.Equal(["As shown", "Added later"], gone.Current.Profiles.Select(profile => profile.Name));
    }

    public static TheoryData<string> DamagedFiles => new()
    {
        "cut inside the JSON",
        "cut just after the JSON",
        "cut inside the hash",
        "line ends rewritten to line feeds",
        "line ends rewritten with a final line end",
        "a byte changed in a profile's context",
        "the hash in upper case",
        "an empty file",
    };

    [Theory]
    [MemberData(nameof(DamagedFiles))]
    public void A_damaged_file_is_refused_with_its_reason_and_changes_nothing(string damage)
    {
        var whole = ExportWithContext("We are playing Apex Legends.");
        var text = whole[..^65];
        byte[] damaged = damage switch
        {
            "cut inside the JSON" => whole[..(text.Length / 2)],
            "cut just after the JSON" => text,
            "cut inside the hash" => whole[..^10],
            "line ends rewritten to line feeds" => Replace(whole, "\r\n", "\n"),
            "line ends rewritten with a final line end" => [.. Replace(whole, "\n", "\r\n"), (byte)'\r', (byte)'\n'],
            "a byte changed in a profile's context" => Replace(whole, "Apex Legends", "Apex Legendz"),
            "the hash in upper case" => [.. text, (byte)'\n', .. Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(whole[^64..]).ToUpperInvariant())],
            _ => [],
        };
        Assert.NotEqual(whole, damaged);

        AssertRefused(damaged, "damaged");
    }

    [Fact]
    public void A_whole_file_whose_document_breaks_a_rule_or_names_an_unknown_engine_is_refused()
    {
        var json = JsonNode.Parse(ExportWithContext("A context.")[..^65])!;
        json["hotkeys"]!["off"] = json["hotkeys"]!["passThrough"]!.DeepClone();
        AssertRefused(Seal(json), "cannot use");

        json = JsonNode.Parse(ExportWithContext("A context.")[..^65])!;
        json["engine"] = "whisperer";
        AssertRefused(Seal(json), "cannot read");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_later_versions_file_is_refused_as_that_before_the_rest_is_read(bool holdingAnUnknownValue)
    {
        var json = JsonNode.Parse(ExportWithContext("A context.")[..^65])!;
        var build = SettingsStore.BuildVersion;
        json["version"] = new Version(build.Major, build.Minor, build.Build + 1).ToString();
        if (holdingAnUnknownValue)
        {
            json["engine"] = "a-later-engine";
            json["aLaterField"] = "on";
        }

        AssertRefused(Seal(json), "later version");
    }

    [Fact]
    public void A_file_carrying_a_later_revision_of_this_version_is_refused_as_a_later_versions()
    {
        var json = JsonNode.Parse(ExportWithContext("A context.")[..^65])!;
        var build = SettingsStore.BuildVersion;
        json["version"] = new Version(build.Major, build.Minor, build.Build, 1).ToString();

        AssertRefused(Seal(json), "later version");
    }

    [Fact]
    public void A_whole_file_whose_version_cannot_be_read_is_refused_with_its_reason()
    {
        AssertRefused(Seal(Encoding.UTF8.GetBytes("{\"version\":\"\\uD800\"}")), "cannot read");
    }

    [Theory]
    [InlineData("backup.tpsettings")]
    [InlineData(@"Backups\travel.tpsettings")]
    public void An_export_kept_in_the_data_folder_beside_or_below_settings_json_is_accepted(string name)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetRecentConversationLength(3).IsSaved);
        var path = data.File(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, ExportWithContext("Kept as a backup."));

        var reading = settings.ReadImport(path);

        Assert.Null(reading.Refusal);
        Assert.True(settings.Import(reading.Import!).IsSaved);
        Assert.Equal("Kept as a backup.", Assert.Single(settings.Current.Profiles).Context);
    }

    [Fact]
    public void An_earlier_versions_file_without_the_newer_fields_is_accepted_with_their_defaults()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.ChooseTheme(ThemeChoice.Dark).IsSaved);
        Assert.True(settings.SetMonitorVolume(0.5).IsSaved);
        // As a build before the theme wrote it: an earlier version, no theme, no monitor volume, and no off or cancel hotkey.
        var earlier = new JsonObject
        {
            ["version"] = "0.0.1",
            ["profiles"] = new JsonArray(new JsonObject
            {
                ["id"] = "p1",
                ["name"] = "Earlier",
                ["userLanguage"] = "ja",
                ["callLanguage"] = "en",
                ["context"] = "",
            }),
            ["selectedProfile"] = "p1",
            ["engine"] = "gemini",
        };

        var reading = settings.ReadImport(Write(Seal(earlier)));

        Assert.Null(reading.Refusal);
        Assert.True(settings.Import(reading.Import!).IsSaved);
        var document = settings.Current;
        Assert.Equal(ThemeChoice.MatchWindows, document.Theme);
        Assert.Equal(0, document.MonitorVolume);
        Assert.Equal(EngineName.Gemini, document.Engine);
        Assert.Equal(SettingsDocument.DefaultPushToTalk, document.HotkeyFor(HotkeyAction.PushToTalk));
        Assert.Equal(SettingsStore.BuildVersion, document.Version);
        Assert.Contains($"\"version\": \"{SettingsStore.BuildVersion}\"", File.ReadAllText(data.File(SettingsStore.FileName)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_replacement_that_fails_leaves_the_file_the_document_and_every_subscriber_as_they_were(bool denyCreate)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Kept", Language.Japanese, Language.English, "").IsSaved);
        var path = data.File(SettingsStore.FileName);
        var before = File.ReadAllBytes(path);
        var current = settings.Current;
        var reading = settings.ReadImport(Write(ExportWithContext("From the file.")));
        var handed = new List<SettingsDocument>();
        using var _ = settings.Subscribe(handed.Add);
        handed.Clear();

        SettingsResult result;
        if (denyCreate)
        {
            using (data.DenyCreatingFiles())
            {
                result = settings.Import(reading.Import!);
            }
        }
        else
        {
            // Windows refuses the move over a file held open without deletion sharing.
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                result = settings.Import(reading.Import!);
            }
        }

        Assert.Equal(SettingsOutcome.NotSaved, result.Outcome);
        Assert.Contains("not imported", result.Reason, StringComparison.Ordinal);
        Assert.Same(current, settings.Current);
        Assert.Empty(handed);
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal([path], Directory.EnumerateFileSystemEntries(data.Path));
    }

    [Fact]
    public void An_import_read_before_another_save_replaces_nothing()
    {
        var settings = SettingsStore.Open(data.Path);
        var reading = settings.ReadImport(Write(ExportWithContext("From the file.")));
        Assert.True(settings.SetRecentConversationLength(3).IsSaved);
        var current = settings.Current;

        var result = settings.Import(reading.Import!);

        Assert.Equal(SettingsOutcome.Refused, result.Outcome);
        Assert.Contains("changed", result.Reason, StringComparison.Ordinal);
        Assert.Same(current, settings.Current);
    }

    [Theory]
    [InlineData(SettingsStore.FileName)]
    [InlineData("settings.json.new")]
    [InlineData("gemini.key")]
    [InlineData("gemini.key.new")]
    [InlineData("window.json")]
    [InlineData("window.json.new")]
    [InlineData("startup.json")]
    [InlineData("startup.json.new")]
    public void A_file_in_Settings_own_folder_is_not_read_as_an_import(string name)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetRecentConversationLength(3).IsSaved);
        File.WriteAllBytes(data.File(name), ExportWithContext("Planted."));
        var current = settings.Current;

        using var locked = File.Open(data.File(name), FileMode.Open, FileAccess.Read, FileShare.None);
        var reading = settings.ReadImport(data.File(name));

        Assert.Null(reading.Import);
        Assert.Contains("own files", reading.Refusal, StringComparison.Ordinal);
        Assert.Same(current, settings.Current);
    }

    public static TheoryData<string> RegisteredKeyFiles => [.. EngineRegistry.KeyFileNames];

    // Every registered provider's key file and its replacement are Settings' own folder's files (R4), not one provider's.
    [Theory]
    [MemberData(nameof(RegisteredKeyFiles))]
    public void Any_registered_providers_key_file_or_its_replacement_is_not_read_as_an_import(string name)
    {
        var settings = SettingsStore.Open(data.Path);
        File.WriteAllBytes(data.File(name), ExportWithContext("Planted."));
        var current = settings.Current;

        var reading = settings.ReadImport(data.File(name));

        Assert.Null(reading.Import);
        Assert.Contains("own files", reading.Refusal, StringComparison.Ordinal);
        Assert.Same(current, settings.Current);
    }

    [Fact]
    public void A_mouse_button_exported_is_imported_on_another_pc_as_the_same_hotkey_and_said_in_its_words()
    {
        var source = SettingsStore.Open(otherPc.Path);
        var mouse4 = Hotkey.FromButton(MouseButton.X1, HotkeyModifiers.None);
        Assert.True(source.AssignHotkey(HotkeyAction.PushToTalk, mouse4).IsSaved);
        var file = elsewhere.File("mouse.tpsettings");
        Assert.True(source.Export(file).IsSaved);
        var settings = SettingsStore.Open(data.Path);

        var reading = settings.ReadImport(file);

        Assert.Null(reading.Refusal);
        using var hotkeys = new HotkeysRig();
        var rows = TranslationPortal.Window.SettingsComparison.Differences(reading.Import!.Replaces, reading.Import.Document, hotkeys.Hotkeys.Say);
        var row = Assert.Single(rows);
        Assert.Equal(("Push-to-talk hotkey", "F8", "Mouse 4"), (row.Label, row.Before, row.After));
        Assert.True(settings.Import(reading.Import).IsSaved);
        Assert.Equal(mouse4, SettingsStore.Open(data.Path).Current.HotkeyFor(HotkeyAction.PushToTalk));
        Assert.Equal(File.ReadAllBytes(otherPc.File(SettingsStore.FileName)), File.ReadAllBytes(data.File(SettingsStore.FileName)));
    }

    [Theory]
    [InlineData("""{"button":"x3","modifiers":[]}""")]
    [InlineData("""{"button":"left","modifiers":[]}""")]
    [InlineData("""{"button":"x1","scanCode":66,"extended":false,"modifiers":[]}""")]
    [InlineData("""{"button":"x2","virtualKey":6,"modifiers":[]}""")]
    public void An_export_naming_another_button_or_a_key_and_a_button_is_refused_and_changes_nothing(string hotkey)
    {
        var source = SettingsStore.Open(otherPc.Path);
        Assert.True(source.AssignHotkey(HotkeyAction.PushToTalk, Hotkey.FromButton(MouseButton.X1, HotkeyModifiers.None)).IsSaved);
        var json = JsonNode.Parse(File.ReadAllBytes(otherPc.File(SettingsStore.FileName)))!;
        json["hotkeys"]!["pushToTalk"] = JsonNode.Parse(hotkey);

        AssertRefused(Seal(json), "cannot read");
    }

    private void AssertRefused(byte[] file, string reasonPart)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.CreateProfile("Kept", Language.Japanese, Language.English, "").IsSaved);
        var before = File.ReadAllBytes(data.File(SettingsStore.FileName));
        var current = settings.Current;

        var reading = settings.ReadImport(Write(file));

        Assert.Null(reading.Import);
        Assert.Contains(reasonPart, reading.Refusal, StringComparison.Ordinal);
        Assert.Contains("nothing was imported", reading.Refusal, StringComparison.Ordinal);
        Assert.Same(current, settings.Current);
        Assert.Equal(before, File.ReadAllBytes(data.File(SettingsStore.FileName)));
    }

    private byte[] ExportWithContext(string context)
    {
        using var source = new ScratchFolder();
        var settings = SettingsStore.Open(source.Path);
        Assert.True(settings.CreateProfile("Apex", Language.Japanese, Language.English, context).IsSaved);
        var file = elsewhere.File($"{Guid.NewGuid():N}.tpsettings");
        Assert.True(settings.Export(file).IsSaved);
        var bytes = File.ReadAllBytes(file);
        File.Delete(file);
        return bytes;
    }

    private string Write(byte[] bytes)
    {
        var file = elsewhere.File($"{Guid.NewGuid():N}.tpsettings");
        File.WriteAllBytes(file, bytes);
        return file;
    }

    private static byte[] Replace(byte[] bytes, string from, string to) =>
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace(from, to, StringComparison.Ordinal));
}
