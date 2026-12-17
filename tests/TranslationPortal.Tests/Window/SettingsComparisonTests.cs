using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// What an import shows it will replace (G31): every part of the saved document that differs is a row of its group, and
/// nothing when nothing differs. Rows read "group | what changes | on this PC now | from the file" here.
/// </summary>
public sealed class SettingsComparisonTests
{
    [Fact]
    public void Each_saved_part_that_differs_is_said_on_its_own_line()
    {
        using var data = new ScratchFolder();
        var changed = SettingsExportTests.ChangeEveryField(SettingsStore.Open(data.Path));
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        Assert.Empty(SettingsComparison.Differences(defaults, defaults with { }, Say));

        // A field added later is compared, or this fails: each property alone differing gives a line naming it.
        foreach (var property in typeof(SettingsDocument).GetProperties().Where(property => property.CanWrite && property.Name != nameof(SettingsDocument.Version)))
        {
            // A selection is compared between documents that both hold the profile it names, as an importable one does.
            var saved = property.Name is nameof(SettingsDocument.SelectedProfileId) or nameof(SettingsDocument.IncomingProfileId)
                ? defaults with { Profiles = changed.Profiles }
                : defaults;
            var file = saved with { };
            property.SetValue(file, property.GetValue(changed));
            var lines = Rows(saved, file);
            Assert.True(lines.Count > 0, $"{property.Name} differs and nothing says so.");
            Assert.DoesNotContain(lines, line => line.Contains("Other saved details", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_preview_uses_the_names_shown_in_settings()
    {
        var saved = SettingsDocument.Defaults(SettingsStore.BuildVersion) with { RecentConversationLength = 8 };
        var alternate = Hotkey.FromVirtualKey(0x79, HotkeyModifiers.None);
        var file = saved with
        {
            Hotkeys = saved.Hotkeys.SetItem(HotkeyAction.PassThrough, alternate),
            OutgoingOriginalVolume = 0.25,
            MonitorVolume = 0.5,
            RecentConversationLength = 4,
        };

        Assert.Equal(
            ["Hotkeys | Translate on/off hotkey | F9 | F10", "Settings | Your mic in the call | 0% | 25%",
             "Settings | Hear the translation | 0% | 50%", "Settings | Conversation memory length | 8 | 4"],
            Rows(saved, file, key => key == alternate ? "F10" : "F9"));
    }

    [Fact]
    public void Each_sound_choice_is_said_alone_in_the_sounds_cards_words()
    {
        var saved = SettingsDocument.Defaults(SettingsStore.BuildVersion);

        Assert.Equal(["Settings | Sound effects | On | Off"], Rows(saved, saved with { SoundEffectsSilenced = true }));
        Assert.Equal(["Settings | Cue volume | 50% | 75%"], Rows(saved, saved with { CueVolume = 0.75 }));
        Assert.Equal(["Settings | Mode & cancel cues | On | Off"], Rows(saved, saved with { ModeSoundsSilenced = true }));
        Assert.Equal(["Settings | Push-to-talk outside Translating | On | Off"], Rows(saved, saved with { PressSoundSilenced = true }));
        Assert.Equal(["Settings | Warnings & failures | Off | On"],
            Rows(saved with { WarningSoundsSilenced = true }, saved));
    }

    [Fact]
    public void Two_taps_cancelling_is_said_alone_in_the_switchs_words()
    {
        var saved = SettingsDocument.Defaults(SettingsStore.BuildVersion);

        Assert.Equal(["Settings | Tap twice to cancel | On | Off"], Rows(saved, saved with { PushToTalkTapsCancel = false }));
    }

    [Fact]
    public void Each_directions_voice_speed_is_said_alone_as_its_stop()
    {
        var saved = SettingsDocument.Defaults(SettingsStore.BuildVersion);

        Assert.Equal(["Settings | Outgoing voice speed | 1× (normal) | 1.15×"], Rows(saved, saved with { OutgoingVoiceSpeed = VoiceSpeed.Faster }));
        Assert.Equal(["Settings | Incoming voice speed | 0.8× | 1× (normal)"], Rows(saved with { IncomingVoiceSpeed = VoiceSpeed.Slowest }, saved));
        Assert.Equal(
            ["Settings | Outgoing voice speed | 0.9× | 1.3×", "Settings | Incoming voice speed | 1.3× | 0.9×"],
            Rows(saved with { OutgoingVoiceSpeed = VoiceSpeed.Slower, IncomingVoiceSpeed = VoiceSpeed.Fastest },
                saved with { OutgoingVoiceSpeed = VoiceSpeed.Fastest, IncomingVoiceSpeed = VoiceSpeed.Slower }));
    }

    [Fact]
    public void Profiles_only_reordered_are_still_said_to_differ()
    {
        using var data = new ScratchFolder();
        var settings = SettingsStore.Open(data.Path);
        var changed = SettingsExportTests.ChangeEveryField(settings);
        var reordered = changed with { Profiles = [.. changed.Profiles.Reverse()] };

        Assert.Equal([ProfileOrder], Rows(changed, reordered));
        Assert.Equal([ProfileOrder, "Settings | Theme | Light | Dark"], Rows(
            changed with { Theme = ThemeChoice.Light }, reordered with { Theme = ThemeChoice.Dark }));
    }

    [Fact]
    public void A_hotkey_said_in_the_same_words_as_another_is_still_said_to_differ()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var file = defaults with { Hotkeys = defaults.Hotkeys.SetItem(HotkeyAction.PushToTalk, Hotkey.FromVirtualKey(0x77, HotkeyModifiers.None)) };

        var lines = Rows(defaults, file, _ => "F8");

        Assert.Equal(["Hotkeys | Push-to-talk hotkey | F8 | Another key also shown as F8"], lines);
    }

    [Fact]
    public void An_import_says_a_media_key_by_its_name_as_the_hotkey_rows_do()
    {
        using var hotkeys = new HotkeysRig();
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var file = defaults with { Hotkeys = defaults.Hotkeys.SetItem(HotkeyAction.Incoming, Hotkey.FromScanCode(0x30, true, HotkeyModifiers.Ctrl)) };

        var lines = Rows(defaults, file, hotkeys.Hotkeys.Say);

        Assert.Equal(["Hotkeys | Incoming hotkey | Not assigned | Strg + Volume Up"], lines);
    }

    [Fact]
    public void A_deleted_profile_is_said_with_its_languages_so_one_of_two_alike_named_can_be_told()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var saved = defaults with
        {
            Profiles = [new("a", "Work", Language.Japanese, Language.English, ""), new("b", "Work", Language.MandarinChinese, Language.English, "")],
            SelectedProfileId = "a",
        };

        var lines = Rows(saved, saved with { Profiles = [saved.Profiles[0]] });

        Assert.Equal(["Profiles | Work | Mandarin Chinese to English | Deleted"], lines);
    }

    [Fact]
    public void Keep_running_when_I_close_the_window_is_said_as_the_Window_card_names_it()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);

        Assert.Equal(["Settings | Keep running when I close the window | Off | On"], Rows(defaults, defaults with { CloseToTray = true }));
        Assert.Equal(["Settings | Keep running when I close the window | On | Off"], Rows(defaults with { CloseToTray = true }, defaults));
    }

    [Fact]
    public void A_volume_above_nothing_is_never_said_as_nothing()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion) with { OutgoingOriginalVolume = 0.00012 };

        var line = Assert.Single(SettingsComparison.Differences(defaults, defaults with { OutgoingOriginalVolume = 0.00004 }, Say));

        Assert.Equal("Your mic in the call", line.Label);
        Assert.StartsWith("0.01", line.Before, StringComparison.Ordinal);
        Assert.StartsWith("0.004", line.After, StringComparison.Ordinal);
    }

    [Fact]
    public void A_selection_moving_between_two_profiles_of_one_name_is_said()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var saved = defaults with
        {
            Profiles = [new("a", "Game", Language.Japanese, Language.English, ""), new("b", "Game", Language.MandarinChinese, Language.English, "")],
            SelectedProfileId = "a",
        };

        var lines = Rows(saved, saved with { SelectedProfileId = "b" });

        Assert.Equal(["Profiles | Selected profile | Game (Japanese to English) | Game (Mandarin Chinese to English)"], lines);
    }

    [Fact]
    public void A_volume_finer_than_the_views_show_and_another_device_of_the_same_name_are_said()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion) with { Microphone = new("mic-1", "Headset Microphone") };

        var lines = Rows(defaults, defaults with { OutgoingOriginalVolume = 0.00004, Microphone = new("mic-2", "Headset Microphone") });

        Assert.Contains("Devices and call app | Microphone | Headset Microphone | Another device named Headset Microphone", lines);
        Assert.Contains(lines, line => line.StartsWith("Settings | Your mic in the call | 0% | 0.004%", StringComparison.Ordinal));
    }

    [Fact]
    public void Windows_default_is_said_as_itself_against_none_and_against_a_device_of_any_name()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var followed = defaults with { Microphone = DeviceChoice.WindowsDefault, Headphones = DeviceChoice.WindowsDefault };
        var named = defaults with { Microphone = new("mic-1", "Windows default"), Headphones = new("headphones-1", "Headphones (USB Audio)") };

        Assert.Equal(
            ["Devices and call app | Microphone | None | Windows default", "Devices and call app | Headphones | None | Windows default"],
            Rows(defaults, followed));
        Assert.Equal(
            ["Devices and call app | Microphone | Windows default | Another device named Windows default", "Devices and call app | Headphones | Windows default | Headphones (USB Audio)"],
            Rows(followed, named));
        Assert.Equal(
            ["Devices and call app | Microphone | Windows default | Windows default, following Windows", "Devices and call app | Headphones | Headphones (USB Audio) | Windows default"],
            Rows(named, followed));
        Assert.Empty(Rows(followed, followed with { }));
    }

    [Fact]
    public void Two_call_apps_sharing_a_display_name_at_different_paths_still_show_as_differing()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var saved = defaults with { CallApp = new CallAppChoice(@"C:\Users\alice\AppData\Local\Discord\app-1\Discord.exe", "Discord", "Discord Inc.") };
        var moved = defaults with { CallApp = new CallAppChoice(@"C:\Users\alice\AppData\Local\Discord\app-2\Discord.exe", "Discord", "Discord Inc.") };
        var differentMeta = defaults with { CallApp = new CallAppChoice(@"C:\Users\alice\AppData\Local\Discord\app-1\Discord.exe", "Discord", "Other Co.") };

        var pathDiff = Assert.Single(SettingsComparison.Differences(saved, moved, Say));
        Assert.Equal(("Devices and call app", "Call app"), (pathDiff.Group, pathDiff.Label));
        Assert.Contains(@"app-1\Discord.exe", pathDiff.Before, StringComparison.Ordinal);
        Assert.Contains(@"app-2\Discord.exe", pathDiff.After, StringComparison.Ordinal);

        var metaDiff = Assert.Single(SettingsComparison.Differences(saved, differentMeta, Say));
        Assert.Contains("Discord Inc.", metaDiff.Before, StringComparison.Ordinal);
        Assert.Contains("Other Co.", metaDiff.After, StringComparison.Ordinal);

        // An empty product name vs one matching the file name share DisplayName but still differ on exact process match.
        var emptyProduct = defaults with { CallApp = new CallAppChoice(@"C:\Apps\Chat.exe", "", "Acme") };
        var fileNameProduct = defaults with { CallApp = new CallAppChoice(@"C:\Apps\Chat.exe", "Chat.exe", "Acme") };
        var productDiff = Assert.Single(SettingsComparison.Differences(emptyProduct, fileNameProduct, Say));
        Assert.NotEqual(productDiff.Before, productDiff.After);
        Assert.Contains("no product name", productDiff.Before, StringComparison.Ordinal);
        Assert.Contains("Chat.exe", productDiff.After, StringComparison.Ordinal);
    }

    [Fact]
    public void Incoming_profile_and_incoming_hotkey_differences_are_worded_clearly()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var p1 = new Profile("p1", "Apex", Language.Japanese, Language.English, "");
        var p2 = new Profile("p2", "Apex", Language.MandarinChinese, Language.English, "");
        var saved = defaults with { Profiles = [p1, p2], SelectedProfileId = "p1" };
        var file = saved with
        {
            IncomingProfileId = "p2",
            Hotkeys = saved.Hotkeys.SetItem(HotkeyAction.Incoming, Hotkey.FromScanCode(0x44, false, HotkeyModifiers.None)),
        };

        var lines = Rows(saved, file);

        Assert.Contains("Profiles | Incoming profile | Same as outgoing | Apex (Mandarin Chinese to English)", lines);
        Assert.Contains("Hotkeys | Incoming hotkey | Not assigned | key 68/0/None", lines);
    }

    [Fact]
    public void A_file_holding_one_profile_in_both_selections_is_said_to_end_a_separate_incoming_profile()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var apex = new Profile("p1", "Apex", Language.Japanese, Language.English, "");
        var banter = new Profile("p2", "Banter", Language.MandarinChinese, Language.English, "");
        var saved = defaults with { Profiles = [apex, banter], SelectedProfileId = "p1", IncomingProfileId = "p2" };

        var lines = Rows(saved, saved with { SelectedProfileId = "p2" });

        Assert.Equal(
            ["Profiles | Selected profile | Apex (Japanese to English) | Banter (Mandarin Chinese to English)",
             "Profiles | Incoming profile | Banter (Mandarin Chinese to English) | Same as outgoing"],
            lines);
        Assert.DoesNotContain(
            SettingsComparison.Differences(saved with { IncomingProfileId = null }, saved with { IncomingProfileId = "p1" }, Say),
            row => row.Label == "Incoming profile");
    }

    [Fact]
    public void Names_holding_an_arrow_read_verbatim_and_language_pairs_are_said_in_words()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var kept = new Profile("k", "Work → Home", Language.English, Language.Japanese, "a");
        var gone = new Profile("g", "A→B", Language.Japanese, Language.Japanese, "");
        var saved = defaults with
        {
            Profiles = [kept, gone],
            SelectedProfileId = "k",
            Microphone = new("mic-1", "Mic → USB"),
            CallApp = new CallAppChoice(@"C:\Apps\Chat → Pro\chat.exe", "Chat → Pro", "Maker"),
        };
        var file = saved with
        {
            Profiles = [kept with { Name = "Home → Work", UserLanguage = Language.Japanese, CallLanguage = Language.English, Context = "b" },
                new Profile("n", "New → One", Language.MandarinChinese, Language.English, "")],
            SelectedProfileId = "n",
            Microphone = new("mic-2", "Headset → Arctis"),
            CallApp = new CallAppChoice(@"C:\Apps\Talk\talk.exe", "Talk → Now", "Maker"),
        };

        Assert.Equal(
            ["Profiles | Work → Home | Named “Work → Home” · English to Japanese · This PC's context | Named “Home → Work” · Japanese to English · The file's context",
             "Profiles | A→B | Japanese to Japanese | Deleted",
             "Profiles | New → One | Not on this PC | Added, Mandarin Chinese to English",
             "Profiles | Selected profile | Work → Home (English to Japanese) | New → One (Mandarin Chinese to English)",
             "Devices and call app | Microphone | Mic → USB | Headset → Arctis",
             "Devices and call app | Call app | Chat → Pro | Talk → Now"],
            Rows(saved, file));
    }

    [Fact]
    public void Edits_to_one_of_two_alike_named_profiles_are_told_from_edits_to_both()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var first = new Profile("a", "Work", Language.Japanese, Language.English, "one");
        var second = new Profile("b", "Work", Language.Japanese, Language.English, "two");
        var saved = defaults with { Profiles = [first, second], SelectedProfileId = "a" };

        var oneProfile = Rows(saved, saved with { Profiles = [first with { Name = "Play", Context = "new" }, second] });
        var twoProfiles = Rows(saved, saved with { Profiles = [first with { Name = "Play" }, second with { Context = "new" }] });

        // Profiles sharing both name and language pair carry saved-order numbers so the preview tells which one changes (G31).
        Assert.Equal(["Profiles | Work #1 | Named “Work” · This PC's context | Named “Play” · The file's context"], oneProfile);
        Assert.Equal(["Profiles | Work #1 | Named “Work” | Named “Play”", "Profiles | Work #2 | This PC's context | The file's context"], twoProfiles);
    }

    [Fact]
    public void Every_row_falls_in_one_of_the_five_groups_in_the_table_order()
    {
        using var data = new ScratchFolder();
        var settings = SettingsStore.Open(data.Path);
        var changed = SettingsExportTests.ChangeEveryField(settings);
        string[] order = ["Profiles", "Hotkeys", "Devices and call app", "Voices", "Settings"];

        var groups = SettingsComparison.Differences(SettingsDocument.Defaults(SettingsStore.BuildVersion), changed, Say).Select(row => row.Group).ToList();

        Assert.All(groups, group => Assert.Contains(group, order));
        Assert.Equal(groups.OrderBy(group => Array.IndexOf(order, group)), groups);
        Assert.Equal(order, groups.Distinct());
    }

    [Fact]
    public void An_import_changing_Geminis_voice_for_Korean_shows_one_row_naming_Korean_and_none_for_the_local_engine()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var saved = defaults with { Voices = defaults.Voices.Add(new VoiceSlot(EngineName.Gemini, Language.BrazilianPortuguese), "Puck") };
        var file = saved with { Voices = saved.Voices.Add(new VoiceSlot(EngineName.Gemini, Language.Korean), "Leda") };

        Assert.Equal(["Voices | Gemini voice for Korean | The engine's default | Leda"], Rows(saved, file));
        Assert.Equal(["Voices | Gemini voice for Brazilian Portuguese | Puck | The engine's default"], Rows(saved, defaults));
    }

    [Fact]
    public void Local_voices_read_as_Voices_names_them_and_differing_voice_ids_sharing_a_shown_name_stay_distinct()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var alloy = defaults with { Voices = defaults.Voices.SetItem(new VoiceSlot(EngineName.Local, Language.English), "af_alloy") };
        var heart = defaults with { Voices = defaults.Voices.SetItem(new VoiceSlot(EngineName.Local, Language.English), "af_heart") };
        var japanese = defaults with { Voices = defaults.Voices.SetItem(new VoiceSlot(EngineName.Local, Language.Japanese), "jf_gongitsune") };
        var mandarin = defaults with { Voices = defaults.Voices.SetItem(new VoiceSlot(EngineName.Local, Language.MandarinChinese), "zm_yunyang") };

        Assert.Equal(["Voices | Local engine voice for English | The engine's default | Alloy"], Rows(defaults, alloy));
        Assert.Equal(["Voices | Local engine voice for English | Alloy | Heart"], Rows(alloy, heart));
        Assert.Equal(["Voices | Local engine voice for Japanese | The engine's default | Gongitsune"], Rows(defaults, japanese));
        Assert.Equal(["Voices | Local engine voice for Mandarin Chinese | The engine's default | Yunyang"], Rows(defaults, mandarin));

        // Two distinct stored voice ids that map to the same display name keep their row, stay distinct in HTML, and use Voices' readable detail (G31).
        var rawAlloy = defaults with { Voices = defaults.Voices.SetItem(new VoiceSlot(EngineName.Local, Language.English), "Alloy") };
        var sameDisplay = Assert.Single(SettingsComparison.Differences(alloy, rawAlloy, Say));
        Assert.Equal("Alloy (American · female)", sameDisplay.Before);
        Assert.Equal("Alloy", sameDisplay.After);
        Assert.NotEqual(sameDisplay.Before, sameDisplay.After);

        // Whitespace that HTML collapses ("Alloy" vs "Alloy ") still renders visibly distinct cells.
        var trailingSpace = defaults with { Voices = defaults.Voices.SetItem(new VoiceSlot(EngineName.Local, Language.English), "Alloy ") };
        var spaceCollision = Assert.Single(SettingsComparison.Differences(alloy, trailingSpace, Say));
        Assert.Equal("Alloy (American · female)", spaceCollision.Before);
        Assert.Equal("“Alloy\u00A0”", spaceCollision.After);

        var twoSpaces = defaults with { Voices = defaults.Voices.SetItem(new VoiceSlot(EngineName.Local, Language.English), "Alloy  ") };
        var twoSpaceCollision = Assert.Single(SettingsComparison.Differences(trailingSpace, twoSpaces, Say));
        Assert.NotEqual(twoSpaceCollision.Before, twoSpaceCollision.After);

        // A stored voice literally named "The engine's default" is still distinguished from an unset slot.
        var literalDefault = defaults with { Voices = defaults.Voices.SetItem(new VoiceSlot(EngineName.Local, Language.English), "The engine's default") };
        var defaultCollision = Assert.Single(SettingsComparison.Differences(defaults, literalDefault, Say));
        Assert.Equal("The engine's default", defaultCollision.Before);
        Assert.NotEqual(defaultCollision.Before, defaultCollision.After);
    }

    [Fact]
    public void Volumes_lengths_and_lag_limits_match_Settings_readouts_and_differing_values_never_read_the_same()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);

        // Volumes match Settings' percentage readouts (no space, "0%" rather than Session's "Off") and keep full precision.
        Assert.Equal(["Settings | Outgoing translated voice | 100% | 75%"], Rows(defaults, defaults with { OutgoingVoiceVolume = 0.75 }));
        Assert.Equal(["Settings | Your mic in the call | 0% | 29%"], Rows(defaults, defaults with { OutgoingOriginalVolume = 0.29 }));
        Assert.Equal(["Settings | Hear the translation | 0% | 7%"], Rows(defaults, defaults with { MonitorVolume = 0.07 }));
        Assert.Equal(["Settings | Outgoing translated voice | 12% | 12.3456%"],
            Rows(defaults with { OutgoingVoiceVolume = 0.12 }, defaults with { OutgoingVoiceVolume = 0.123456 }));

        // Binary multiplication by 100 collapses 0.7 and 0.7000000000000001 to 70; base-10 shift keeps them apart.
        var ulp = Assert.Single(SettingsComparison.Differences(
            defaults with { OutgoingVoiceVolume = 0.7 },
            defaults with { OutgoingVoiceVolume = 0.7000000000000001 },
            Say));
        Assert.Equal("70%", ulp.Before);
        Assert.Equal("70.00000000000001%", ulp.After);
        Assert.NotEqual(ulp.Before, ulp.After);

        // Lengths match Settings' stepper numbers with "s", and lag limits match Settings' dropdown ("None" / "N seconds").
        Assert.Equal(["Settings | Open mic pause length | 0.8 s | 1 s"], Rows(defaults, defaults with { OpenMicPauseMilliseconds = 1000 }));
        Assert.Equal(["Settings | Open mic maximum utterance length | 15 s | 12.5 s"], Rows(defaults, defaults with { OpenMicMaximumMilliseconds = 12500 }));
        Assert.Equal(["Settings | Incoming pause length | 0.8 s | 1.205 s"], Rows(defaults, defaults with { IncomingPauseMilliseconds = 1205 }));
        Assert.Equal(["Settings | Outgoing lag limit | None | 10 seconds"], Rows(defaults, defaults with { OutgoingLagLimitMilliseconds = 10000 }));
        Assert.Equal(["Settings | Incoming lag limit | None | 2.5 seconds"], Rows(defaults, defaults with { IncomingLagLimitMilliseconds = 2500 }));
    }

    [Fact]
    public void A_file_differing_only_in_what_no_named_row_words_still_shows_Other_saved_details()
    {
        var defaults = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        var profile = new Profile("p1", "Apex", Language.Japanese, Language.English, "");
        var saved = defaults with { Profiles = [profile], SelectedProfileId = "p1", IncomingProfileId = null };
        var file = saved with { IncomingProfileId = "p1" };

        Assert.Equal(["Settings | Other saved details | As saved here | As in the file"], Rows(saved, file));
    }

    [Fact]
    public void Every_import_row_label_voice_and_readout_matches_its_control_in_the_built_page()
    {
        using var app = new AppRig(local: new ScriptedEngine(EngineName.Local)
        {
            NamedVoices = new Dictionary<Language, IReadOnlyList<string>>
            {
                [Language.English] = LocalVoices.Of(Language.English),
                [Language.Japanese] = LocalVoices.Of(Language.Japanese),
                [Language.MandarinChinese] = LocalVoices.Of(Language.MandarinChinese),
            },
        });
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseVoice(EngineName.Local, Language.English, "af_alloy").IsSaved);
        Assert.True(app.Settings.SetOutgoingVoiceVolume(0.75).IsSaved);
        Assert.True(app.Settings.SetOpenMicPauseMilliseconds(1500).IsSaved);
        Assert.True(app.Settings.SetOutgoingLagLimitMilliseconds(10000).IsSaved);
        app.PageLoaded();

        var page = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", session =>
            session.Evaluate<PageSettingWords>("""
                (() => {
                  const text = (selector) => document.querySelector(selector)?.textContent.trim() ?? '';
                  const forId = (id) => text(`label[for="${id}"]`);
                  const closeLabel = document.getElementById('close-to-tray-label');
                  const closeCard = closeLabel?.closest('section.card')?.querySelector('h2')?.textContent.trim() ?? '';
                  const alloyName = document.querySelector('#use-voice-en-af_alloy, #in-use-voice-en-af_alloy')
                    ?.closest('.voice-row')?.querySelector('.voice-name')?.textContent.trim() ?? '';
                  const outVol = document.getElementById('outgoing-voice-volume').value + '%';
                  const pause = document.getElementById('open-mic-pause').value + ' ' + document.querySelector('#open-mic-pause + .stepper-unit').textContent.trim();
                  const lag = document.getElementById('outgoing-lag-limit').selectedOptions[0].textContent.trim();
                  return {
                    capture: text('#capture-title'),
                    openMicPause: forId('open-mic-pause'),
                    openMicMax: forId('open-mic-maximum'),
                    outgoingVoice: forId('outgoing-voice-volume'),
                    yourMic: forId('outgoing-original-volume'),
                    hearTranslation: forId('monitor-volume'),
                    outgoingLag: forId('outgoing-lag-limit'),
                    incomingPause: forId('incoming-pause'),
                    incomingMax: forId('incoming-maximum'),
                    incomingVoice: forId('incoming-voice-volume'),
                    incomingLag: forId('incoming-lag-limit'),
                    listening: forId('listening'),
                    soundEffects: text('#sound-effects-label'),
                    cueVolume: text('#cue-volume-label'),
                    modeSounds: text('#mode-sounds-label'),
                    pressSound: text('#press-sound-label'),
                    warningSounds: text('#warning-sounds-label'),
                    tapTwice: text('#push-to-talk-taps-label'),
                    textSize: text('#text-size-label'),
                    memoryLength: document.querySelector('#recent-conversation-length').closest('[role="group"]').getAttribute('aria-label'),
                    closeToTray: text('#close-to-tray-label'),
                    closeCard,
                    closeInOnThisPc: Boolean(closeLabel?.closest('.on-this-pc-card')),
                    alloyName,
                    outVol,
                    pause,
                    lag,
                  };
                })()
                """));

        var saved = SettingsDocument.Defaults(SettingsStore.BuildVersion);
        string LabelFor(SettingsDocument file) => Assert.Single(SettingsComparison.Differences(saved, file, Say)).Label;
        string AfterFor(SettingsDocument file) => Assert.Single(SettingsComparison.Differences(saved, file, Say)).After;

        Assert.Equal(page.Capture, LabelFor(saved with { OutgoingCaptureStyle = OutgoingCaptureStyle.OpenMic }));
        Assert.Equal(page.OpenMicPause, LabelFor(saved with { OpenMicPauseMilliseconds = 1500 }));
        Assert.Equal(page.OpenMicMax, LabelFor(saved with { OpenMicMaximumMilliseconds = 9000 }));
        Assert.Equal($"Outgoing {page.OutgoingVoice.ToLowerInvariant()}", LabelFor(saved with { OutgoingVoiceVolume = 0.75 }));
        Assert.Equal(page.YourMic, LabelFor(saved with { OutgoingOriginalVolume = 0.25 }));
        Assert.Equal(page.HearTranslation, LabelFor(saved with { MonitorVolume = 0.5 }));
        Assert.Equal($"Outgoing {page.OutgoingLag.ToLowerInvariant()}", LabelFor(saved with { OutgoingLagLimitMilliseconds = 10000 }));
        Assert.Equal($"Incoming {page.IncomingPause.ToLowerInvariant()}", LabelFor(saved with { IncomingPauseMilliseconds = 1500 }));
        Assert.Equal($"Incoming {page.IncomingMax.ToLowerInvariant()}", LabelFor(saved with { IncomingMaximumMilliseconds = 9000 }));
        Assert.Equal($"Incoming {page.IncomingVoice.ToLowerInvariant()}", LabelFor(saved with { IncomingVoiceVolume = 0.5 }));
        Assert.Equal($"Incoming {page.IncomingLag.ToLowerInvariant()}", LabelFor(saved with { IncomingLagLimitMilliseconds = 10000 }));
        Assert.Equal(page.Listening, LabelFor(saved with { Listening = true }));
        Assert.Equal(page.SoundEffects, LabelFor(saved with { SoundEffectsSilenced = true }));
        Assert.Equal(page.CueVolume, LabelFor(saved with { CueVolume = 0.75 }));
        Assert.Equal(page.ModeSounds, LabelFor(saved with { ModeSoundsSilenced = true }));
        Assert.Equal(page.PressSound, LabelFor(saved with { PressSoundSilenced = true }));
        Assert.Equal(page.WarningSounds, LabelFor(saved with { WarningSoundsSilenced = true }));
        Assert.Equal(page.TapTwice, LabelFor(saved with { PushToTalkTapsCancel = false }));
        Assert.Equal(page.TextSize, LabelFor(saved with { TextSize = TextSize.Larger }));
        Assert.Equal(page.MemoryLength, LabelFor(saved with { RecentConversationLength = 4 }));
        Assert.Equal("Window", page.CloseCard);
        Assert.False(page.CloseInOnThisPc);
        Assert.Equal(page.CloseToTray, LabelFor(saved with { CloseToTray = true }));

        Assert.Equal(page.AlloyName, AfterFor(saved with { Voices = saved.Voices.SetItem(new VoiceSlot(EngineName.Local, Language.English), "af_alloy") }));
        Assert.Equal(page.OutVol, AfterFor(saved with { OutgoingVoiceVolume = 0.75 }));
        Assert.Equal(page.Pause, AfterFor(saved with { OpenMicPauseMilliseconds = 1500 }));
        Assert.Equal(page.Lag, AfterFor(saved with { OutgoingLagLimitMilliseconds = 10000 }));
    }

    private sealed record PageSettingWords(
        string Capture, string OpenMicPause, string OpenMicMax, string OutgoingVoice, string YourMic, string HearTranslation,
        string OutgoingLag, string IncomingPause, string IncomingMax, string IncomingVoice, string IncomingLag, string Listening,
        string SoundEffects, string CueVolume, string ModeSounds, string PressSound, string WarningSounds, string TapTwice,
        string TextSize, string MemoryLength, string CloseToTray, string CloseCard, bool CloseInOnThisPc,
        string AlloyName, string OutVol, string Pause, string Lag);

    private const string ProfileOrder = "Profiles | Order of the profiles | This PC's order | The file's order";

    private static List<string> Rows(SettingsDocument saved, SettingsDocument file, Func<Hotkey, string>? say = null) =>
        [.. SettingsComparison.Differences(saved, file, say ?? Say).Select(row => $"{row.Group} | {row.Label} | {row.Before} | {row.After}")];

    private static string Say(Hotkey hotkey) => $"key {hotkey.ScanCode}/{hotkey.VirtualKey}/{hotkey.Modifiers}";
}
