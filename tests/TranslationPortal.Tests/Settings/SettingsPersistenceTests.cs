using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>What was saved is in effect when Settings is made again over the same folder, as after a kill (G23).</summary>
public sealed class SettingsPersistenceTests : IDisposable
{
    private readonly ScratchFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void With_no_settings_file_the_document_is_the_defaults_and_nothing_is_written()
    {
        var document = SettingsStore.Open(folder.Path).Current;

        Assert.Empty(document.Profiles);
        Assert.Null(document.SelectedProfileId);
        Assert.Null(document.SelectedProfile);
        Assert.Equal(0.0, document.OutgoingOriginalVolume);
        Assert.True(document.OutgoingVoiceVolume > 0.0);
        Assert.False(document.ModeSoundsSilenced);
        Assert.Equal(0.0, document.MonitorVolume);
        Assert.Null(document.HotkeyFor(HotkeyAction.Off));
        Assert.Null(document.HotkeyFor(HotkeyAction.Cancel));
        Assert.NotNull(document.HotkeyFor(HotkeyAction.PushToTalk));
        Assert.NotNull(document.HotkeyFor(HotkeyAction.PassThrough));
        Assert.NotEqual(document.HotkeyFor(HotkeyAction.PushToTalk), document.HotkeyFor(HotkeyAction.PassThrough));
        Assert.Null(document.Microphone);
        Assert.Null(document.Headphones);
        Assert.Empty(document.Voices);
        Assert.False(File.Exists(folder.File(SettingsStore.FileName)));
    }

    [Fact]
    public void Every_choice_survives_making_settings_again_over_the_same_folder()
    {
        var settings = SettingsStore.Open(folder.Path);
        var apex = settings.CreateProfile("Apex", Language.Japanese, Language.English, "We are playing Apex Legends.").ProfileId!;
        var chat = settings.CreateProfile("Chat", Language.MandarinChinese, Language.English, "A chat with friends.").ProfileId!;
        Assert.True(settings.EditProfile(apex, "Apex – Japanese", Language.Japanese, Language.English, "My friend ミカ is always called Captain M in English.").IsSaved);
        Assert.True(settings.SelectProfile(apex).IsSaved);
        var pushToTalk = Hotkey.FromScanCode(0x1D, true, HotkeyModifiers.None);
        var passThrough = Hotkey.FromScanCode(0x21, false, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift);
        var off = Hotkey.FromVirtualKey(0x91, HotkeyModifiers.Alt);
        var cancel = Hotkey.FromScanCode(0x2E, false, HotkeyModifiers.Win | HotkeyModifiers.Alt);
        Assert.True(settings.AssignHotkey(HotkeyAction.PushToTalk, pushToTalk).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.PassThrough, passThrough).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Off, off).IsSaved);
        Assert.True(settings.AssignHotkey(HotkeyAction.Cancel, cancel).IsSaved);
        Assert.True(settings.ChooseMicrophone(new DeviceChoice("{0.0.1.00000000}.{4b1c}", "Microphone (USB Audio)")).IsSaved);
        Assert.True(settings.ChooseHeadphones(new DeviceChoice("{0.0.0.00000000}.{9d2e}", "Headphones (USB Audio)")).IsSaved);
        Assert.True(settings.ChooseEngine(EngineName.Gemini).IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Gemini, Language.English, "Kore").IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Local, Language.English, "af_heart").IsSaved);
        Assert.True(settings.SetOutgoingVoiceVolume(0.6).IsSaved);
        Assert.True(settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        Assert.True(settings.SetModeSoundsSilenced(true).IsSaved);
        Assert.True(settings.SetMonitorVolume(0.75).IsSaved);

        var reopened = SettingsStore.Open(folder.Path).Current;

        Assert.Equal(
            [
                new Profile(apex, "Apex – Japanese", Language.Japanese, Language.English, "My friend ミカ is always called Captain M in English."),
                new Profile(chat, "Chat", Language.MandarinChinese, Language.English, "A chat with friends."),
            ],
            reopened.Profiles);
        Assert.Equal(apex, reopened.SelectedProfileId);
        Assert.Equal(pushToTalk, reopened.HotkeyFor(HotkeyAction.PushToTalk));
        Assert.Equal(passThrough, reopened.HotkeyFor(HotkeyAction.PassThrough));
        Assert.Equal(off, reopened.HotkeyFor(HotkeyAction.Off));
        Assert.Equal(cancel, reopened.HotkeyFor(HotkeyAction.Cancel));
        Assert.Equal(new DeviceChoice("{0.0.1.00000000}.{4b1c}", "Microphone (USB Audio)"), reopened.Microphone);
        Assert.Equal(new DeviceChoice("{0.0.0.00000000}.{9d2e}", "Headphones (USB Audio)"), reopened.Headphones);
        Assert.Equal(EngineName.Gemini, reopened.Engine);
        Assert.Equal("Kore", reopened.VoiceFor(EngineName.Gemini, Language.English));
        Assert.Equal("af_heart", reopened.VoiceFor(EngineName.Local, Language.English));
        Assert.Null(reopened.VoiceFor(EngineName.Gemini, Language.Japanese));
        Assert.Equal(0.6, reopened.OutgoingVoiceVolume);
        Assert.Equal(0.5, reopened.OutgoingOriginalVolume);
        Assert.True(reopened.ModeSoundsSilenced);
        Assert.Equal(0.75, reopened.MonitorVolume);
    }

    [Fact]
    public void The_saved_document_carries_the_version_of_the_build_that_wrote_it()
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetOutgoingOriginalVolume(0.5).IsSaved);

        using var saved = JsonDocument.Parse(File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        var buildVersion = typeof(SettingsStore).Assembly.GetName().Version!;

        Assert.Equal(new Version(buildVersion.Major, buildVersion.Minor, buildVersion.Build).ToString(), saved.RootElement.GetProperty("version").GetString());
        Assert.Equal(SettingsStore.BuildVersion, settings.Current.Version);
    }

    [Fact]
    public void A_document_from_an_older_build_is_saved_again_with_the_version_of_this_build()
    {
        File.WriteAllText(folder.File(SettingsStore.FileName), "{\"version\": \"0.0.1\"}");
        var settings = SettingsStore.Open(folder.Path);

        Assert.True(settings.SetOutgoingOriginalVolume(0.5).IsSaved);

        using var saved = JsonDocument.Parse(File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        Assert.Equal(SettingsStore.BuildVersion.ToString(), saved.RootElement.GetProperty("version").GetString());
    }

    [Fact]
    public void Engines_and_languages_are_stored_by_the_names_local_gemini_en_ja_and_zh()
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.CreateProfile("Apex", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(settings.CreateProfile("Chat", Language.MandarinChinese, Language.Japanese, "").IsSaved);
        Assert.True(settings.ChooseVoice(EngineName.Local, Language.MandarinChinese, "zf_xiaobei").IsSaved);
        Assert.True(settings.ChooseEngine(EngineName.Gemini).IsSaved);

        using var saved = JsonDocument.Parse(File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        var root = saved.RootElement;

        Assert.Equal("gemini", root.GetProperty("engine").GetString());
        Assert.Equal(
            ["ja", "en", "zh", "ja"],
            root.GetProperty("profiles").EnumerateArray()
                .SelectMany(profile => new[] { profile.GetProperty("userLanguage").GetString(), profile.GetProperty("callLanguage").GetString() }));
        Assert.Equal("zf_xiaobei", root.GetProperty("voices").GetProperty("local").GetProperty("zh").GetString());
        Assert.Equal(JsonValueKind.Object, root.GetProperty("voices").GetProperty("gemini").ValueKind);
    }

    [Fact]
    public void A_document_from_an_older_build_with_fields_missing_reads_them_as_their_defaults()
    {
        File.WriteAllText(folder.File(SettingsStore.FileName), "{\"version\": \"0.0.1\", \"outgoingOriginalVolume\": 0.25}");

        var document = SettingsStore.Open(folder.Path).Current;

        Assert.Equal(0.25, document.OutgoingOriginalVolume);
        Assert.False(document.ModeSoundsSilenced);
        Assert.Equal(0.0, document.MonitorVolume);
        Assert.Empty(document.Profiles);
        Assert.Equal(SettingsDocument.DefaultPushToTalk, document.HotkeyFor(HotkeyAction.PushToTalk));
        Assert.Null(document.HotkeyFor(HotkeyAction.Off));
    }

    [Fact]
    public void A_document_saved_before_headphones_could_be_chosen_reads_as_none_chosen_and_keeps_its_microphone()
    {
        File.WriteAllText(folder.File(SettingsStore.FileName), """
            {"version": "0.0.1", "microphone": {"id": "{0.0.1.00000000}.{4b1c}", "name": "Microphone (USB Audio)"}}
            """);

        var document = SettingsStore.Open(folder.Path).Current;

        Assert.Null(document.Headphones);
        Assert.Equal(new DeviceChoice("{0.0.1.00000000}.{4b1c}", "Microphone (USB Audio)"), document.Microphone);
    }

    [Theory]
    [InlineData("", "Headphones (USB Audio)")]
    [InlineData("{0.0.0.00000000}.{9d2e}", " ")]
    public void Headphones_without_windows_identifier_and_name_are_refused_and_nothing_is_written(string id, string name)
    {
        var settings = SettingsStore.Open(folder.Path);

        var result = settings.ChooseHeadphones(new DeviceChoice(id, name));

        Assert.False(result.IsSaved);
        Assert.Null(settings.Current.Headphones);
        Assert.False(File.Exists(folder.File(SettingsStore.FileName)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"version\": \"0.1")]
    [InlineData("{\"version\": \"0.1.0\", \"engine\": \"whisper\"}")]
    [InlineData("{\"version\": \"0.1.0\", \"outgoingVoiceVolume\": 0}")]
    [InlineData("{\"version\": \"0.1.0\", \"modeSoundsSilenced\": \"true\"}")]
    [InlineData("{\"version\": \"0.1.0\", \"monitorVolume\": 2}")]
    [InlineData("{\"version\": \"999.0.0\"}")]
    [InlineData("{\"outgoingVoiceVolume\": 0.5}")]
    public void A_settings_file_this_build_cannot_read_whole_is_refused_and_left_as_it_is(string text)
    {
        File.WriteAllText(folder.File(SettingsStore.FileName), text);

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(folder.Path));
        Assert.Equal(text, File.ReadAllText(folder.File(SettingsStore.FileName)));
    }
}
