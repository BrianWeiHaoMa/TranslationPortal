using System.Text.Json;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>The outgoing lag limit is none until the user sets it, and a saved choice is in effect at the next start (G23, G27).</summary>
public sealed class LagLimitSettingsTests
{
    [Fact]
    public void A_fresh_document_has_no_limit_and_writes_none_explicitly()
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        Assert.Null(settings.Current.OutgoingLagLimitMilliseconds);

        Assert.True(settings.SetMonitorVolume(0.5).IsSaved);

        using var document = JsonDocument.Parse(File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("outgoingLagLimitMilliseconds").ValueKind);
        Assert.Null(SettingsStore.Open(folder.Path).Current.OutgoingLagLimitMilliseconds);
    }

    [Fact]
    public void An_earlier_document_reads_as_none_and_keeps_its_other_choices()
    {
        using var folder = new ScratchFolder();
        File.WriteAllText(folder.File(SettingsStore.FileName), """
            {
                "version": "0.0.1",
                "profiles": [{"id": "garden", "name": "Garden", "userLanguage": "ja", "callLanguage": "en", "context": "We are planting herbs."}],
                "selectedProfile": "garden",
                "engine": "gemini",
                "openMicPauseMilliseconds": 321,
                "monitorVolume": 0.25,
                "recentConversationLength": 3
            }
            """);
        var settings = SettingsStore.Open(folder.Path);
        var earlier = settings.Current;
        Assert.Null(earlier.OutgoingLagLimitMilliseconds);
        Assert.Equal(new Profile("garden", "Garden", Language.Japanese, Language.English, "We are planting herbs."), earlier.SelectedProfile);
        Assert.Equal(EngineName.Gemini, earlier.Engine);
        Assert.Equal(321, earlier.OpenMicPauseMilliseconds);
        Assert.Equal(0.25, earlier.MonitorVolume);
        Assert.Equal(3, earlier.RecentConversationLength);

        Assert.True(settings.SetOutgoingLagLimitMilliseconds(3000).IsSaved);

        var expected = earlier with { Version = SettingsStore.BuildVersion, OutgoingLagLimitMilliseconds = 3000 };
        Assert.Equivalent(expected, SettingsStore.Open(folder.Path).Current, strict: true);
    }

    [Theory]
    [InlineData(SettingsRules.MinOutgoingLagLimitMilliseconds)]
    [InlineData(4500)]
    [InlineData(SettingsRules.MaxOutgoingLagLimitMilliseconds)]
    public void A_finite_limit_and_then_none_each_survive_reopening(int milliseconds)
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        var handed = new List<SettingsDocument>();
        using var subscription = settings.Subscribe(handed.Add);

        Assert.True(settings.SetOutgoingLagLimitMilliseconds(milliseconds).IsSaved);
        Assert.Equal(milliseconds, handed[^1].OutgoingLagLimitMilliseconds);
        Assert.Equal(milliseconds, SettingsStore.Open(folder.Path).Current.OutgoingLagLimitMilliseconds);
        using (var document = JsonDocument.Parse(File.ReadAllBytes(folder.File(SettingsStore.FileName))))
        {
            Assert.Equal(milliseconds, document.RootElement.GetProperty("outgoingLagLimitMilliseconds").GetInt32());
        }

        Assert.True(settings.SetOutgoingLagLimitMilliseconds(null).IsSaved);
        Assert.Null(handed[^1].OutgoingLagLimitMilliseconds);
        Assert.Null(SettingsStore.Open(folder.Path).Current.OutgoingLagLimitMilliseconds);
    }

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(SettingsRules.MinOutgoingLagLimitMilliseconds - 1)]
    [InlineData(SettingsRules.MaxOutgoingLagLimitMilliseconds + 1)]
    [InlineData(int.MaxValue)]
    public void A_limit_outside_the_range_is_refused_and_changes_nothing(int milliseconds)
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetOutgoingLagLimitMilliseconds(5000).IsSaved);
        var previous = settings.Current;
        var saved = File.ReadAllBytes(folder.File(SettingsStore.FileName));
        var handed = new List<SettingsDocument>();
        using var subscription = settings.Subscribe(handed.Add);

        Assert.Equal(SettingsOutcome.Refused, settings.SetOutgoingLagLimitMilliseconds(milliseconds).Outcome);

        Assert.Same(previous, Assert.Single(handed));
        Assert.Same(previous, settings.Current);
        Assert.Equal(saved, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1999")]
    [InlineData("60001")]
    [InlineData("1.5")]
    [InlineData("\"5000\"")]
    [InlineData("true")]
    [InlineData("2147483648")]
    public void A_present_invalid_limit_makes_the_whole_file_unreadable(string json)
    {
        using var folder = new ScratchFolder();
        var path = folder.File(SettingsStore.FileName);
        var text = $$"""{"version":"0.1.0","outgoingLagLimitMilliseconds":{{json}}}""";
        File.WriteAllText(path, text);

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(folder.Path));
        Assert.Equal(text, File.ReadAllText(path));
    }

    [Fact]
    public void A_refused_replacement_keeps_the_saved_limit_on_disk_and_in_effect()
    {
        using var folder = new ScratchFolder();
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetOutgoingLagLimitMilliseconds(5000).IsSaved);
        var previous = settings.Current;
        var saved = File.ReadAllBytes(folder.File(SettingsStore.FileName));
        var handed = new List<SettingsDocument>();
        using var subscription = settings.Subscribe(handed.Add);

        using (folder.DenyCreatingFiles())
        {
            Assert.Equal(SettingsOutcome.NotSaved, settings.SetOutgoingLagLimitMilliseconds(null).Outcome);
            Assert.Equal(SettingsOutcome.NotSaved, settings.SetOutgoingLagLimitMilliseconds(8000).Outcome);
        }

        Assert.Same(previous, Assert.Single(handed));
        Assert.Same(previous, settings.Current);
        Assert.Equal(saved, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
        Assert.Equal(5000, SettingsStore.Open(folder.Path).Current.OutgoingLagLimitMilliseconds);
    }
}
