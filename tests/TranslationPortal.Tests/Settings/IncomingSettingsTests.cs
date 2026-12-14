using System.Text.Json;
using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// Saved incoming settings, build version 0.5.0, 0.1.2 upgrades, incoming hotkey uniqueness and clearing,
/// G16 separate incoming profile deletion rules, and atomic conditional call-app relocation (G11, G13, G15, G16, G23, G25, G31, R5).
/// </summary>
public sealed class IncomingSettingsTests : IDisposable
{
    private readonly ScratchFolder folder = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        folder.Dispose();
        elsewhere.Dispose();
    }

    [Fact]
    public void Build_version_is_0_4_0_and_defaults_keep_incoming_unassigned_and_listening_off()
    {
        Assert.Equal(new Version(0, 10, 0), SettingsStore.BuildVersion);

        var document = SettingsStore.Open(folder.Path).Current;

        Assert.Null(document.CallApp);
        Assert.Null(document.IncomingProfileId);
        Assert.Null(document.IncomingProfile);
        Assert.Null(document.GoverningProfileId(Direction.Outgoing));
        Assert.Null(document.GoverningProfileId(Direction.Incoming));
        Assert.Null(document.HotkeyFor(HotkeyAction.Incoming));
        Assert.Equal(1.0, document.IncomingVoiceVolume);
        Assert.Equal(SettingsRules.DefaultIncomingPauseMilliseconds, document.IncomingPauseMilliseconds);
        Assert.Equal(SettingsRules.DefaultIncomingMaximumMilliseconds, document.IncomingMaximumMilliseconds);
        Assert.Null(document.IncomingLagLimitMilliseconds);
        Assert.False(document.Listening);
    }

    [Fact]
    public void All_incoming_settings_and_call_app_round_trip_through_settings_json()
    {
        var settings = SettingsStore.Open(folder.Path);
        var p1 = settings.CreateProfile("Outgoing", Language.Japanese, Language.English, "Out").ProfileId!;
        var p2 = settings.CreateProfile("Incoming", Language.MandarinChinese, Language.English, "In").ProfileId!;
        var callApp = new CallAppChoice(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
        var incomingKey = Hotkey.FromScanCode(0x44, false, HotkeyModifiers.Alt);

        Assert.True(settings.SelectProfile(p1).IsSaved);
        Assert.True(settings.SelectIncomingProfile(p2).IsSaved);
        Assert.True(settings.ChooseCallApp(callApp).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Incoming, incomingKey).IsSaved);
        Assert.True(settings.SetIncomingVoiceVolume(0.45).IsSaved);
        Assert.True(settings.SetIncomingPauseMilliseconds(SettingsRules.MinIncomingPauseMilliseconds).IsSaved);
        Assert.True(settings.SetIncomingMaximumMilliseconds(SettingsRules.MaxIncomingMaximumMilliseconds).IsSaved);
        Assert.True(settings.SetIncomingLagLimitMilliseconds(SettingsRules.MinIncomingLagLimitMilliseconds).IsSaved);
        Assert.True(settings.SetListening(true).IsSaved);

        var reopened = SettingsStore.Open(folder.Path).Current;

        Assert.Equal(p1, reopened.SelectedProfileId);
        Assert.Equal(p2, reopened.IncomingProfileId);
        Assert.Equal(p1, reopened.GoverningProfileId(Direction.Outgoing));
        Assert.Equal(p2, reopened.GoverningProfileId(Direction.Incoming));
        Assert.Equal(callApp, reopened.CallApp);
        Assert.Equal(incomingKey, reopened.HotkeyFor(HotkeyAction.Incoming));
        Assert.Equal(0.45, reopened.IncomingVoiceVolume);
        Assert.Equal(SettingsRules.MinIncomingPauseMilliseconds, reopened.IncomingPauseMilliseconds);
        Assert.Equal(SettingsRules.MaxIncomingMaximumMilliseconds, reopened.IncomingMaximumMilliseconds);
        Assert.Equal(SettingsRules.MinIncomingLagLimitMilliseconds, reopened.IncomingLagLimitMilliseconds);
        Assert.True(reopened.Listening);

        // Call app with empty version-info names is also valid and round-trips.
        var bareApp = new CallAppChoice(@"C:\Apps\CustomCall.exe", "", "");
        Assert.True(settings.ChooseCallApp(bareApp).IsSaved);
        Assert.Equal(bareApp, SettingsStore.Open(folder.Path).Current.CallApp);
    }

    [Fact]
    public void Incoming_settings_validate_bounds_and_leave_saved_state_unchanged_on_refusal()
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetIncomingVoiceVolume(0.5).IsSaved);
        var before = settings.Current;
        var bytes = File.ReadAllBytes(folder.File(SettingsStore.FileName));
        var handed = new List<SettingsDocument>();
        using var _ = settings.Subscribe(handed.Add);
        handed.Clear();

        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingVoiceVolume(0.0).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingVoiceVolume(0.005).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingVoiceVolume(-0.1).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingVoiceVolume(1.01).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingVoiceVolume(double.NaN).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingPauseMilliseconds(SettingsRules.MinIncomingPauseMilliseconds - 1).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingPauseMilliseconds(SettingsRules.MaxIncomingPauseMilliseconds + 1).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingMaximumMilliseconds(SettingsRules.MinIncomingMaximumMilliseconds - 1).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingMaximumMilliseconds(SettingsRules.MaxIncomingMaximumMilliseconds + 1).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingLagLimitMilliseconds(SettingsRules.MinIncomingLagLimitMilliseconds - 1).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetIncomingLagLimitMilliseconds(SettingsRules.MaxIncomingLagLimitMilliseconds + 1).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SelectIncomingProfile("missing").Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.ChooseCallApp(new CallAppChoice("   ", "App", "Co")).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.ChooseCallApp(new CallAppChoice(@"C:\Apps\", "App", "Co")).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.ChooseCallApp(new CallAppChoice(@"C:\App.exe", "\uD83D", "Co")).Outcome);

        Assert.Same(before, settings.Current);
        Assert.Empty(handed);
        Assert.Equal(bytes, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
    }

    [Fact]
    public void Incoming_hotkey_enforces_uniqueness_across_all_five_actions_and_is_clearable()
    {
        var settings = SettingsStore.Open(folder.Path);
        var ptt = settings.Current.HotkeyFor(HotkeyAction.PushToTalk)!.Value;
        var passThrough = settings.Current.HotkeyFor(HotkeyAction.PassThrough)!.Value;
        var offKey = Hotkey.FromScanCode(0x40, false, HotkeyModifiers.None);
        var cancelKey = Hotkey.FromScanCode(0x41, false, HotkeyModifiers.None);
        var incomingKey = Hotkey.FromScanCode(0x44, false, HotkeyModifiers.None);
        Assert.True(settings.AssignHotkey(HotkeyAction.Off, offKey).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Cancel, cancelKey).IsSaved);

        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.Incoming, ptt).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.Incoming, passThrough).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.Incoming, offKey).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.Incoming, cancelKey).Outcome);
        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.Incoming));

        Assert.True(settings.AssignHotkey(HotkeyAction.Incoming, incomingKey).IsSaved);
        Assert.Equal(SettingsOutcome.Refused, settings.AssignHotkey(HotkeyAction.Off, incomingKey).Outcome);
        Assert.True(SettingsStore.CanClearHotkey(HotkeyAction.Incoming));

        Assert.True(settings.ClearHotkey(HotkeyAction.Incoming).IsSaved);
        Assert.Null(settings.Current.HotkeyFor(HotkeyAction.Incoming));
        Assert.Null(SettingsStore.Open(folder.Path).Current.HotkeyFor(HotkeyAction.Incoming));
        // Freed key can now be assigned to another hotkey.
        Assert.True(settings.AssignHotkey(HotkeyAction.Off, incomingKey).IsSaved);
    }

    [Fact]
    public void Undamaged_0_1_2_settings_json_and_export_upgrade_with_incoming_defaults()
    {
        var legacy = new JsonObject
        {
            ["version"] = "0.1.2",
            ["profiles"] = new JsonArray(new JsonObject
            {
                ["id"] = "p1",
                ["name"] = "Apex",
                ["userLanguage"] = "ja",
                ["callLanguage"] = "en",
                ["context"] = "Context",
            }),
            ["selectedProfile"] = "p1",
            ["hotkeys"] = new JsonObject
            {
                ["pushToTalk"] = new JsonObject { ["scanCode"] = 66, ["extended"] = false, ["modifiers"] = new JsonArray() },
                ["passThrough"] = new JsonObject { ["scanCode"] = 67, ["extended"] = false, ["modifiers"] = new JsonArray() },
                ["off"] = null,
                ["cancel"] = null,
            },
            ["engine"] = "local",
            ["outgoingVoiceVolume"] = 0.8,
            ["outgoingOriginalVolume"] = 0.0,
        };

        // Direct settings.json upgrade.
        File.WriteAllText(folder.File(SettingsStore.FileName), legacy.ToJsonString());
        var opened = SettingsStore.Open(folder.Path).Current;
        AssertUpgraded(opened);

        // Export .tpsettings import upgrade.
        using var targetFolder = new ScratchFolder();
        var target = SettingsStore.Open(targetFolder.Path);
        Assert.True(target.SetListening(true).IsSaved);
        Assert.True(target.SetIncomingVoiceVolume(0.3).IsSaved);
        var exportFile = elsewhere.File("legacy-0.1.2.tpsettings");
        File.WriteAllBytes(exportFile, SettingsImportTests.Seal(legacy));

        var reading = target.ReadImport(exportFile);
        Assert.Null(reading.Refusal);
        Assert.True(target.Import(reading.Import!).IsSaved);
        AssertUpgraded(target.Current);
        Assert.Equal(new Version(0, 10, 0), target.Current.Version);

        static void AssertUpgraded(SettingsDocument doc)
        {
            Assert.Equal("p1", doc.SelectedProfileId);
            Assert.Null(doc.IncomingProfileId);
            Assert.Equal("p1", doc.GoverningProfileId(Direction.Incoming));
            Assert.Null(doc.CallApp);
            Assert.Null(doc.HotkeyFor(HotkeyAction.Incoming));
            Assert.Equal(1.0, doc.IncomingVoiceVolume);
            Assert.Equal(SettingsRules.DefaultIncomingPauseMilliseconds, doc.IncomingPauseMilliseconds);
            Assert.Equal(SettingsRules.DefaultIncomingMaximumMilliseconds, doc.IncomingMaximumMilliseconds);
            Assert.Null(doc.IncomingLagLimitMilliseconds);
            Assert.False(doc.Listening);
        }
    }

    [Fact]
    public void Selecting_the_incoming_profile_for_outgoing_leaves_one_profile_governing_both_across_a_restart()
    {
        var settings = SettingsStore.Open(folder.Path);
        var a = settings.CreateProfile("A", Language.Japanese, Language.English, "").ProfileId!;
        var b = settings.CreateProfile("B", Language.MandarinChinese, Language.English, "").ProfileId!;
        var c = settings.CreateProfile("C", Language.English, Language.Japanese, "").ProfileId!;
        Assert.True(settings.SelectProfile(a).IsSaved);
        Assert.True(settings.SelectIncomingProfile(b).IsSaved);

        Assert.True(settings.SelectProfile(b).IsSaved);
        Assert.Null(settings.Current.IncomingProfileId);
        Assert.Equal(b, settings.Current.GoverningProfileId(Direction.Incoming));

        Assert.True(settings.SelectProfile(c).IsSaved);
        var reopened = SettingsStore.Open(folder.Path).Current;
        foreach (var document in new[] { settings.Current, reopened })
        {
            Assert.Equal(c, document.GoverningProfileId(Direction.Outgoing));
            Assert.Equal(c, document.GoverningProfileId(Direction.Incoming));
            Assert.Null(document.SeparateIncomingProfileId);
        }

        // A separate profile other than the one selected for outgoing stays.
        Assert.True(settings.SelectIncomingProfile(a).IsSaved);
        Assert.True(settings.SelectProfile(b).IsSaved);
        Assert.Equal(a, settings.Current.IncomingProfileId);
    }

    [Fact]
    public void Equal_saved_ids_are_one_profile_read_as_written_and_the_next_selection_governs_both()
    {
        var legacy = new JsonObject
        {
            ["version"] = "0.2.0",
            ["profiles"] = new JsonArray(
                new JsonObject { ["id"] = "p1", ["name"] = "One", ["userLanguage"] = "ja", ["callLanguage"] = "en", ["context"] = "" },
                new JsonObject { ["id"] = "p2", ["name"] = "Two", ["userLanguage"] = "zh", ["callLanguage"] = "en", ["context"] = "" }),
            ["selectedProfile"] = "p1",
            ["incomingProfile"] = "p1",
        };

        // As an earlier build left it in settings.json.
        File.WriteAllText(folder.File(SettingsStore.FileName), legacy.ToJsonString());
        var settings = SettingsStore.Open(folder.Path);
        Assert.Equal("p1", settings.Current.IncomingProfileId);
        Assert.Null(settings.Current.SeparateIncomingProfileId);
        Assert.Equal("p1", settings.Current.GoverningProfileId(Direction.Incoming));
        Assert.True(settings.SelectProfile("p2").IsSaved);
        Assert.Equal("p2", settings.Current.GoverningProfileId(Direction.Incoming));
        Assert.Null(SettingsStore.Open(folder.Path).Current.IncomingProfileId);

        // As an imported file holds it: replaced with exactly the file's, then interpreted (G31).
        var exportFile = elsewhere.File("equal-ids.tpsettings");
        File.WriteAllBytes(exportFile, SettingsImportTests.Seal(legacy));
        var reading = settings.ReadImport(exportFile);
        Assert.Null(reading.Refusal);
        Assert.True(settings.Import(reading.Import!).IsSaved);
        Assert.Equal("p1", settings.Current.SelectedProfileId);
        Assert.Equal("p1", settings.Current.IncomingProfileId);
        Assert.Equal("p1", SettingsStore.Open(folder.Path).Current.IncomingProfileId);
        Assert.Null(settings.Current.SeparateIncomingProfileId);
        Assert.True(settings.SelectProfile("p2").IsSaved);
        Assert.Equal("p2", settings.Current.GoverningProfileId(Direction.Outgoing));
        Assert.Equal("p2", settings.Current.GoverningProfileId(Direction.Incoming));
    }

    [Fact]
    public void DeleteProfile_obeys_all_three_G16_cases()
    {
        // Case 1: P1 outgoing, P2 incoming -> deleting P2 returns incoming to P1.
        using (var case1 = new ScratchFolder())
        {
            var settings = SettingsStore.Open(case1.Path);
            var p1 = settings.CreateProfile("P1", Language.Japanese, Language.English, "").ProfileId!;
            var p2 = settings.CreateProfile("P2", Language.MandarinChinese, Language.English, "").ProfileId!;
            Assert.True(settings.SelectProfile(p1).IsSaved);
            Assert.True(settings.SelectIncomingProfile(p2).IsSaved);

            Assert.True(settings.DeleteProfile(p2).IsSaved);

            Assert.Equal(p1, settings.Current.SelectedProfileId);
            Assert.Null(settings.Current.IncomingProfileId);
            Assert.Equal(p1, settings.Current.GoverningProfileId(Direction.Outgoing));
            Assert.Equal(p1, settings.Current.GoverningProfileId(Direction.Incoming));
        }

        // Case 2: P1 outgoing, P2 incoming -> deleting P1 leaves outgoing without a profile while incoming stays on P2.
        using (var case2 = new ScratchFolder())
        {
            var settings = SettingsStore.Open(case2.Path);
            var p1 = settings.CreateProfile("P1", Language.Japanese, Language.English, "").ProfileId!;
            var p2 = settings.CreateProfile("P2", Language.MandarinChinese, Language.English, "").ProfileId!;
            Assert.True(settings.SelectProfile(p1).IsSaved);
            Assert.True(settings.SelectIncomingProfile(p2).IsSaved);

            Assert.True(settings.DeleteProfile(p1).IsSaved);

            Assert.Null(settings.Current.SelectedProfileId);
            Assert.Equal(p2, settings.Current.IncomingProfileId);
            Assert.Null(settings.Current.GoverningProfileId(Direction.Outgoing));
            Assert.Equal(p2, settings.Current.GoverningProfileId(Direction.Incoming));
            Assert.Equal(p2, SettingsStore.Open(case2.Path).Current.IncomingProfileId);
        }

        // Case 3: P1 governing both -> deleting P1 leaves both without a profile.
        using (var case3 = new ScratchFolder())
        {
            var settings = SettingsStore.Open(case3.Path);
            var p1 = settings.CreateProfile("P1", Language.Japanese, Language.English, "").ProfileId!;
            Assert.True(settings.SelectProfile(p1).IsSaved);

            Assert.True(settings.DeleteProfile(p1).IsSaved);

            Assert.Null(settings.Current.SelectedProfileId);
            Assert.Null(settings.Current.IncomingProfileId);
            Assert.Null(settings.Current.GoverningProfileId(Direction.Outgoing));
            Assert.Null(settings.Current.GoverningProfileId(Direction.Incoming));
        }
    }

    [Fact]
    public void RelocateCallApp_updates_atomically_only_when_current_choice_matches_and_path_differs()
    {
        var settings = SettingsStore.Open(folder.Path);
        var original = new CallAppChoice(@"C:\Apps\Discord\app-1\Discord.exe", "Discord", "Discord Inc.");
        var relocatedPath = @"C:\Apps\Discord\app-2\Discord.exe";
        Assert.True(settings.ChooseCallApp(original).IsSaved);

        var handed = new List<SettingsDocument>();
        using var _ = settings.Subscribe(handed.Add);
        handed.Clear();

        // Identical path (including case-only difference) is refused without writing or changing the document reference.
        var beforeSamePath = settings.Current;
        Assert.Equal(SettingsOutcome.Refused, settings.RelocateCallApp(original, original.Path).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.RelocateCallApp(original, original.Path.ToLowerInvariant()).Outcome);
        Assert.Same(beforeSamePath, settings.Current);
        Assert.Empty(handed);

        // Matching choice and new path updates atomically and notifies subscribers.
        Assert.True(settings.RelocateCallApp(original, relocatedPath).IsSaved);
        var expectedRelocated = original with { Path = relocatedPath };
        Assert.Equal(expectedRelocated, settings.Current.CallApp);
        Assert.Equal(expectedRelocated, Assert.Single(handed).CallApp);
        Assert.Equal(expectedRelocated, SettingsStore.Open(folder.Path).Current.CallApp);

        // Stale choice (after a newer call-app choice or relocation) is refused and changes nothing.
        var afterRelocation = settings.Current;
        var bytesAfter = File.ReadAllBytes(folder.File(SettingsStore.FileName));
        handed.Clear();
        Assert.Equal(SettingsOutcome.Refused, settings.RelocateCallApp(original, @"C:\Apps\Discord\app-3\Discord.exe").Outcome);
        Assert.Same(afterRelocation, settings.Current);
        Assert.Empty(handed);
        Assert.Equal(bytesAfter, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RelocateCallApp_returns_NotSaved_and_keeps_state_unchanged_when_file_cannot_be_replaced(bool denyCreate)
    {
        var settings = SettingsStore.Open(folder.Path);
        var original = new CallAppChoice(@"C:\Apps\Discord\app-1\Discord.exe", "Discord", "Discord Inc.");
        Assert.True(settings.ChooseCallApp(original).IsSaved);
        var path = folder.File(SettingsStore.FileName);
        var before = settings.Current;
        var bytes = File.ReadAllBytes(path);
        var handed = new List<SettingsDocument>();
        using var _ = settings.Subscribe(handed.Add);
        handed.Clear();

        SettingsResult result;
        using (denyCreate
            ? folder.DenyCreatingFiles()
            : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = settings.RelocateCallApp(original, @"C:\Apps\Discord\app-2\Discord.exe");
        }

        Assert.Equal(SettingsOutcome.NotSaved, result.Outcome);
        Assert.NotNull(result.Reason);
        Assert.Same(before, settings.Current);
        Assert.Empty(handed);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Equal(original, SettingsStore.Open(folder.Path).Current.CallApp);
    }
}
