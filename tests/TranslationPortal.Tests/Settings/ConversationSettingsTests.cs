using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

public sealed class ConversationSettingsTests
{
    [Fact]
    public void Earlier_documents_keep_their_choices_and_default_to_eight_turns()
    {
        using var folder = new ScratchFolder();
        File.WriteAllText(folder.File(SettingsStore.FileName), """
            {
                "version": "0.1.0",
                "profiles": [{"id": "garden", "name": "Garden", "userLanguage": "ja", "callLanguage": "en", "context": "We are planting herbs."}],
                "selectedProfile": "garden",
                "microphone": {"id": "mic", "name": "USB Microphone"},
                "engine": "gemini",
                "openMicPauseMilliseconds": 321,
                "modeSoundsSilenced": true
            }
            """);
        var settings = SettingsStore.Open(folder.Path);
        var earlier = settings.Current;
        Assert.Equal(8, earlier.RecentConversationLength);
        Assert.Equal(new Profile("garden", "Garden", Language.Japanese, Language.English, "We are planting herbs."), earlier.SelectedProfile);
        Assert.Equal(new DeviceChoice("mic", "USB Microphone"), earlier.Microphone);
        Assert.Equal(EngineName.Gemini, earlier.Engine);
        Assert.Equal(321, earlier.OpenMicPauseMilliseconds);
        Assert.True(earlier.ModeSoundsSilenced);

        Assert.True(settings.SetRecentConversationLength(20).IsSaved);

        var expected = earlier with { Version = SettingsStore.BuildVersion, RecentConversationLength = 20 };
        Assert.Equivalent(expected, SettingsStore.Open(folder.Path).Current, strict: true);
    }

    [Fact]
    public void Every_count_from_zero_through_twenty_saves_and_hands_out_the_whole_replacement()
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        Assert.Equal(8, settings.Current.RecentConversationLength);
        Assert.True(settings.ChooseEngine(EngineName.Gemini).IsSaved);
        var before = settings.Current;
        var handedOut = new List<(SettingsDocument Handed, SettingsDocument OnDisk)>();
        using var subscription = settings.Subscribe(document => handedOut.Add((document, SettingsStore.Open(folder.Path).Current)));
        handedOut.Clear();
        var path = folder.File(SettingsStore.FileName);

        for (var length = 0; length <= 20; length++)
        {
            Assert.True(settings.SetRecentConversationLength(length).IsSaved);
            var expected = before with { RecentConversationLength = length };
            Assert.Equivalent(expected, settings.Current, strict: true);
            Assert.Same(settings.Current, handedOut[length].Handed);
            Assert.Equivalent(expected, handedOut[length].OnDisk, strict: true);
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            Assert.Equal(length, document.RootElement.GetProperty("recentConversationLength").GetInt32());
        }

        Assert.Equal(21, handedOut.Count);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(21)]
    public void Setting_a_count_outside_the_range_leaves_the_document_and_subscribers_alone(int length)
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetRecentConversationLength(4).IsSaved);
        var previous = settings.Current;
        var path = folder.File(SettingsStore.FileName);
        var saved = File.ReadAllBytes(path);
        var published = new List<SettingsDocument>();
        using var subscription = settings.Subscribe(published.Add);

        Assert.Equal(SettingsOutcome.Refused, settings.SetRecentConversationLength(length).Outcome);

        Assert.Same(previous, Assert.Single(published));
        Assert.Same(previous, settings.Current);
        Assert.Equal(saved, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("21")]
    [InlineData("1.5")]
    [InlineData("\"8\"")]
    [InlineData("null")]
    [InlineData("2147483648")]
    public void A_present_invalid_count_makes_the_whole_file_unreadable(string json)
    {
        using var folder = new ScratchFolder();
        var path = folder.File(SettingsStore.FileName);
        var text = $$"""{"version":"0.1.0","recentConversationLength":{{json}}}""";
        File.WriteAllText(path, text);

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(folder.Path));
        Assert.Equal(text, File.ReadAllText(path));
    }
}
