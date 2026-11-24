using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>The outgoing voice volume is never silent (G7); the original (G26) and monitor (G28) volumes run from silent to full.</summary>
public sealed class VolumeTests : IDisposable
{
    private readonly ScratchFolder folder = new();

    public void Dispose() => folder.Dispose();

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.005)]
    [InlineData(-0.1)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    public void A_voice_volume_of_silent_or_outside_full_is_refused_and_nothing_changes(double volume)
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetOutgoingVoiceVolume(0.4).IsSaved);
        var before = File.ReadAllBytes(folder.File(SettingsStore.FileName));

        Assert.Equal(SettingsOutcome.Refused, settings.SetOutgoingVoiceVolume(volume).Outcome);

        Assert.Equal(0.4, settings.Current.OutgoingVoiceVolume);
        Assert.Equal(before, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void An_original_volume_outside_silent_to_full_is_refused_and_nothing_changes(double volume)
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetOutgoingOriginalVolume(0.3).IsSaved);
        var before = File.ReadAllBytes(folder.File(SettingsStore.FileName));

        Assert.Equal(SettingsOutcome.Refused, settings.SetOutgoingOriginalVolume(volume).Outcome);

        Assert.Equal(0.3, settings.Current.OutgoingOriginalVolume);
        Assert.Equal(before, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void The_original_volume_reaches_both_silent_and_full(double volume)
    {
        var settings = SettingsStore.Open(folder.Path);

        Assert.True(settings.SetOutgoingOriginalVolume(volume).IsSaved);

        Assert.Equal(volume, SettingsStore.Open(folder.Path).Current.OutgoingOriginalVolume);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_monitor_volume_outside_silent_to_full_is_refused_and_nothing_changes(double volume)
    {
        var settings = SettingsStore.Open(folder.Path);
        Assert.True(settings.SetMonitorVolume(0.3).IsSaved);
        var before = File.ReadAllBytes(folder.File(SettingsStore.FileName));

        Assert.Equal(SettingsOutcome.Refused, settings.SetMonitorVolume(volume).Outcome);

        Assert.Equal(0.3, settings.Current.MonitorVolume);
        Assert.Equal(before, File.ReadAllBytes(folder.File(SettingsStore.FileName)));
    }

    [Fact]
    public void The_monitor_volume_can_be_turned_up_to_full_and_back_to_silent()
    {
        var settings = SettingsStore.Open(folder.Path);

        Assert.True(settings.SetMonitorVolume(1.0).IsSaved);
        Assert.Equal(1.0, SettingsStore.Open(folder.Path).Current.MonitorVolume);

        Assert.True(settings.SetMonitorVolume(0.0).IsSaved);
        Assert.Equal(0.0, SettingsStore.Open(folder.Path).Current.MonitorVolume);
    }

    [Fact]
    public void The_voice_volume_reaches_full()
    {
        var settings = SettingsStore.Open(folder.Path);

        Assert.True(settings.SetOutgoingVoiceVolume(0.01).IsSaved);
        Assert.True(settings.SetOutgoingVoiceVolume(1.0).IsSaved);

        Assert.Equal(1.0, SettingsStore.Open(folder.Path).Current.OutgoingVoiceVolume);
    }
}
