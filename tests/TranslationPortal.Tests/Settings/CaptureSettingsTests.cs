using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

public sealed class CaptureSettingsTests : IDisposable
{
    private readonly ScratchFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Fact]
    public void A_populated_earlier_document_keeps_its_choices_through_capture_saves_and_reopen()
    {
        var settings = OpenEarlierDocument();
        var earlier = settings.Current;
        Assert.Equal(OutgoingCaptureStyle.PushToTalk, earlier.OutgoingCaptureStyle);
        Assert.Equal(800, earlier.OpenMicPauseMilliseconds);
        Assert.Equal(15000, earlier.OpenMicMaximumMilliseconds);
        Assert.Equal("apex", earlier.SelectedProfileId);
        Assert.Equal(new Profile("apex", "Apex – Japanese", Language.Japanese, Language.English, "A game with friends."),
            Assert.Single(earlier.Profiles));
        Assert.Equal(Hotkey.FromScanCode(46, false, HotkeyModifiers.Ctrl), earlier.HotkeyFor(HotkeyAction.PushToTalk));
        Assert.Equal(new DeviceChoice("mic", "USB Microphone"), earlier.Microphone);
        Assert.Equal(new DeviceChoice("phones", "USB Headphones"), earlier.Headphones);
        Assert.Equal(EngineName.Gemini, earlier.Engine);
        Assert.Equal("Kore", earlier.VoiceFor(EngineName.Gemini, Language.English));
        Assert.Equal((0.75, 0.4, true, 0.5),
            (earlier.OutgoingVoiceVolume, earlier.OutgoingOriginalVolume, earlier.ModeSoundsSilenced, earlier.MonitorVolume));

        var saved = new List<(SettingsDocument Published, SettingsDocument Current, SettingsDocument OnDisk)>();
        using var subscription = settings.Subscribe(document => saved.Add((document, settings.Current, Reopen())));
        saved.Clear();

        Assert.True(settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        var openMic = earlier with { Version = SettingsStore.BuildVersion, OutgoingCaptureStyle = OutgoingCaptureStyle.OpenMic };
        Assert.True(openMic.Version > earlier.Version);
        using var openMicJson = JsonDocument.Parse(File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        Assert.Equal("open-mic", openMicJson.RootElement.GetProperty("outgoingCaptureStyle").GetString());

        Assert.True(settings.SetOpenMicPauseMilliseconds(650).IsSaved);
        var shorterPause = openMic with { OpenMicPauseMilliseconds = 650 };
        Assert.True(settings.SetOpenMicMaximumMilliseconds(8750).IsSaved);
        var shorterMaximum = shorterPause with { OpenMicMaximumMilliseconds = 8750 };
        Assert.True(settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.PushToTalk).IsSaved);
        var pushToTalk = shorterMaximum with { OutgoingCaptureStyle = OutgoingCaptureStyle.PushToTalk };

        SettingsDocument[] expected = [openMic, shorterPause, shorterMaximum, pushToTalk];
        Assert.Equal(expected.Length, saved.Count);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equivalent(expected[i], saved[i].Published, strict: true);
            Assert.Same(saved[i].Published, saved[i].Current);
            Assert.Equivalent(expected[i], saved[i].OnDisk, strict: true);
        }

        Assert.Same(settings.Current, saved[^1].Published);
        Assert.Equivalent(pushToTalk, Reopen(), strict: true);
        using var json = JsonDocument.Parse(File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        Assert.Equal("push-to-talk", json.RootElement.GetProperty("outgoingCaptureStyle").GetString());
        Assert.Equal(650, json.RootElement.GetProperty("openMicPauseMilliseconds").GetInt32());
        Assert.Equal(8750, json.RootElement.GetProperty("openMicMaximumMilliseconds").GetInt32());
    }

    [Theory]
    [InlineData("\"openMicPauseMilliseconds\": 650, \"openMicMaximumMilliseconds\": 8750", OutgoingCaptureStyle.PushToTalk, 650, 8750)]
    [InlineData("\"outgoingCaptureStyle\": \"open-mic\", \"openMicMaximumMilliseconds\": 8750", OutgoingCaptureStyle.OpenMic, 800, 8750)]
    [InlineData("\"outgoingCaptureStyle\": \"open-mic\", \"openMicPauseMilliseconds\": 650", OutgoingCaptureStyle.OpenMic, 650, 15000)]
    public void An_absent_capture_field_defaults_independently(string savedFields, OutgoingCaptureStyle style, int pause, int maximum)
    {
        File.WriteAllText(folder.File(SettingsStore.FileName), $$"""{"version": "0.0.1", {{savedFields}}}""");

        var document = Reopen();

        Assert.Equal(style, document.OutgoingCaptureStyle);
        Assert.Equal(pause, document.OpenMicPauseMilliseconds);
        Assert.Equal(maximum, document.OpenMicMaximumMilliseconds);
    }

    [Theory]
    [InlineData(SettingsRules.MinOpenMicPauseMilliseconds, SettingsRules.MinOpenMicMaximumMilliseconds)]
    [InlineData(SettingsRules.MaxOpenMicPauseMilliseconds, SettingsRules.MaxOpenMicMaximumMilliseconds)]
    public void Both_inclusive_timing_bounds_are_saved_and_reopen(int pause, int maximum)
    {
        var settings = SettingsStore.Open(folder.Path);

        Assert.True(settings.SetOpenMicPauseMilliseconds(pause).IsSaved);
        Assert.True(settings.SetOpenMicMaximumMilliseconds(maximum).IsSaved);

        var document = Reopen();
        Assert.Equal(OutgoingCaptureStyle.PushToTalk, document.OutgoingCaptureStyle);
        Assert.Equal(pause, document.OpenMicPauseMilliseconds);
        Assert.Equal(maximum, document.OpenMicMaximumMilliseconds);
    }

    [Fact]
    public void Invalid_typed_choices_leave_the_file_the_document_and_subscribers_as_they_were()
    {
        var settings = OpenEarlierDocument();
        Assert.True(settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        var before = File.ReadAllBytes(folder.File(SettingsStore.FileName));
        var documentBefore = settings.Current;
        var published = new List<SettingsDocument>();
        using var subscription = settings.Subscribe(published.Add);

        Assert.Equal(SettingsOutcome.Refused, settings.SetOutgoingCaptureStyle((OutgoingCaptureStyle)(-1)).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetOpenMicPauseMilliseconds(SettingsRules.MinOpenMicPauseMilliseconds - 1).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetOpenMicPauseMilliseconds(SettingsRules.MaxOpenMicPauseMilliseconds + 1).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetOpenMicMaximumMilliseconds(SettingsRules.MinOpenMicMaximumMilliseconds - 1).Outcome);
        Assert.Equal(SettingsOutcome.Refused, settings.SetOpenMicMaximumMilliseconds(SettingsRules.MaxOpenMicMaximumMilliseconds + 1).Outcome);

        AssertUnchanged(settings, documentBefore, before, published);
    }

    [Theory]
    [InlineData("\"outgoingCaptureStyle\": \"automatic\"")]
    [InlineData("\"outgoingCaptureStyle\": 1")]
    [InlineData("\"outgoingCaptureStyle\": 1, \"outgoingCaptureStyle\": \"open-mic\"")]
    [InlineData("\"openMicPauseMilliseconds\": \"650\"")]
    [InlineData("\"openMicPauseMilliseconds\": 650.5")]
    [InlineData("\"openMicPauseMilliseconds\": 0")]
    [InlineData("\"openMicPauseMilliseconds\": 0, \"openMicPauseMilliseconds\": 650")]
    [InlineData("\"openMicMaximumMilliseconds\": null")]
    [InlineData("\"openMicMaximumMilliseconds\": 2147483648")]
    [InlineData("\"openMicMaximumMilliseconds\": 60001")]
    public void An_invalid_capture_field_makes_the_document_unreadable(string field)
    {
        var text = $$"""{"version": "0.1.0", "outgoingVoiceVolume": 0.7, {{field}}}""";
        File.WriteAllText(folder.File(SettingsStore.FileName), text);

        Assert.Throws<SettingsUnreadableException>(() => Reopen());

        Assert.Equal(text, File.ReadAllText(folder.File(SettingsStore.FileName)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_failed_create_or_move_keeps_the_whole_saved_and_published_document(bool denyCreate)
    {
        var settings = OpenEarlierDocument();
        Assert.True(settings.SetOpenMicPauseMilliseconds(650).IsSaved);
        Assert.True(settings.SetOpenMicMaximumMilliseconds(8750).IsSaved);
        var path = folder.File(SettingsStore.FileName);
        var before = File.ReadAllBytes(path);
        var documentBefore = settings.Current;
        var published = new List<SettingsDocument>();
        using var subscription = settings.Subscribe(published.Add);

        SettingsResult result;
        using (denyCreate
            ? folder.DenyCreatingFiles()
            : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic);
        }

        Assert.Equal(SettingsOutcome.NotSaved, result.Outcome);
        AssertUnchanged(settings, documentBefore, before, published);

        Assert.True(settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.Equal(2, published.Count);
        Assert.Equivalent(documentBefore with { OutgoingCaptureStyle = OutgoingCaptureStyle.OpenMic }, Reopen(), strict: true);
    }

    private void AssertUnchanged(SettingsStore store, SettingsDocument expected, byte[] bytes, List<SettingsDocument> published)
    {
        Assert.Same(expected, Assert.Single(published));
        Assert.Same(expected, store.Current);
        Assert.Equal(bytes, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        Assert.Equivalent(expected, Reopen(), strict: true);
    }

    private SettingsDocument Reopen() => SettingsStore.Open(folder.Path).Current;

    private SettingsStore OpenEarlierDocument()
    {
        File.WriteAllText(folder.File(SettingsStore.FileName), """
            {
                "version": "0.0.1",
                "profiles": [{"id": "apex", "name": "Apex – Japanese", "userLanguage": "ja", "callLanguage": "en", "context": "A game with friends."}],
                "selectedProfile": "apex",
                "hotkeys": {"pushToTalk": {"scanCode": 46, "extended": false, "modifiers": ["ctrl"]}, "off": null},
                "microphone": {"id": "mic", "name": "USB Microphone"},
                "headphones": {"id": "phones", "name": "USB Headphones"},
                "engine": "gemini",
                "voices": {"gemini": {"en": "Kore"}},
                "outgoingVoiceVolume": 0.75,
                "outgoingOriginalVolume": 0.4,
                "modeSoundsSilenced": true,
                "monitorVolume": 0.5
            }
            """);
        return SettingsStore.Open(folder.Path);
    }
}
