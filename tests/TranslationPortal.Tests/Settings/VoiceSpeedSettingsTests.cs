using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Settings;

/// <summary>
/// The outgoing and incoming voice speeds as saved (G7, G13, G23, G31): one of five stops each, normal until the user
/// changes it, kept across a restart and carried by an export; absent in an earlier build's file, where each reads as
/// normal; any other value refused as a file this build cannot read. The build that adds them refuses nothing earlier and
/// is refused by the build before it.
/// </summary>
public sealed class VoiceSpeedSettingsTests : IDisposable
{
    private readonly ScratchFolder data = new();
    private readonly ScratchFolder elsewhere = new();

    public void Dispose()
    {
        data.Dispose();
        elsewhere.Dispose();
    }

    [Theory]
    [InlineData(VoiceSpeed.Slowest, "0.8", VoiceSpeed.Fastest, "1.3")]
    [InlineData(VoiceSpeed.Slower, "0.9", VoiceSpeed.Faster, "1.15")]
    [InlineData(VoiceSpeed.Normal, "1", VoiceSpeed.Slowest, "0.8")]
    [InlineData(VoiceSpeed.Fastest, "1.3", VoiceSpeed.Normal, "1")]
    public void Each_directions_speed_survives_a_restart_as_its_stop(VoiceSpeed outgoing, string outgoingStored, VoiceSpeed incoming, string incomingStored)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.Equal((VoiceSpeed.Normal, VoiceSpeed.Normal), (settings.Current.OutgoingVoiceSpeed, settings.Current.IncomingVoiceSpeed));
        Assert.True(settings.SetOutgoingVoiceSpeed(outgoing).IsSaved);
        Assert.True(settings.SetIncomingVoiceSpeed(incoming).IsSaved);

        var reopened = SettingsStore.Open(data.Path).Current;
        Assert.Equal((outgoing, incoming), (reopened.OutgoingVoiceSpeed, reopened.IncomingVoiceSpeed));
        var saved = JsonNode.Parse(File.ReadAllBytes(Path.Combine(data.Path, SettingsStore.FileName)))!;
        Assert.Equal(outgoingStored, (string?)saved["outgoingVoiceSpeed"]);
        Assert.Equal(incomingStored, (string?)saved["incomingVoiceSpeed"]);
    }

    [Fact]
    public void An_export_carries_both_speeds_to_another_pc_and_the_build_before_them_refuses_it()
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetOutgoingVoiceSpeed(VoiceSpeed.Faster).IsSaved);
        Assert.True(settings.SetIncomingVoiceSpeed(VoiceSpeed.Slowest).IsSaved);
        var file = elsewhere.File("paced.tpsettings");
        Assert.True(settings.Export(file).IsSaved);

        using var otherPc = new ScratchFolder();
        var other = SettingsStore.Open(otherPc.Path);
        Assert.True(other.SetOutgoingVoiceSpeed(VoiceSpeed.Slower).IsSaved);
        var reading = other.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(other.Import(reading.Import!).IsSaved);
        Assert.Equal((VoiceSpeed.Faster, VoiceSpeed.Slowest), (other.Current.OutgoingVoiceSpeed, other.Current.IncomingVoiceSpeed));
        var reopened = SettingsStore.Open(otherPc.Path).Current;
        Assert.Equal((VoiceSpeed.Faster, VoiceSpeed.Slowest), (reopened.OutgoingVoiceSpeed, reopened.IncomingVoiceSpeed));

        Assert.Equal(new Version(0, 10, 0), SettingsStore.BuildVersion);
        var refused = Assert.Throws<ImportRefusedException>(() => SettingsExportFile.Decode(File.ReadAllBytes(file), new Version(0, 7, 0)));
        Assert.Contains("later version", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0.7.0")]
    [InlineData("0.5.0")]
    public void An_earlier_builds_files_without_speeds_read_as_normal_in_both_directions(string version)
    {
        var earlier = new JsonObject { ["version"] = version, ["theme"] = "dark" };
        var decoded = SettingsExportFile.Decode(SettingsImportTests.Seal(earlier), SettingsStore.BuildVersion);
        Assert.Equal((VoiceSpeed.Normal, VoiceSpeed.Normal), (decoded.OutgoingVoiceSpeed, decoded.IncomingVoiceSpeed));

        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetOutgoingVoiceSpeed(VoiceSpeed.Fastest).IsSaved);
        Assert.True(settings.SetIncomingVoiceSpeed(VoiceSpeed.Slower).IsSaved);
        var file = elsewhere.File("earlier.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(earlier));
        var reading = settings.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(settings.Import(reading.Import!).IsSaved);
        Assert.Equal((VoiceSpeed.Normal, VoiceSpeed.Normal), (settings.Current.OutgoingVoiceSpeed, settings.Current.IncomingVoiceSpeed));
        Assert.Equal(ThemeChoice.Dark, settings.Current.Theme);

        File.WriteAllText(Path.Combine(data.Path, SettingsStore.FileName), earlier.ToJsonString());
        var opened = SettingsStore.Open(data.Path).Current;
        Assert.Equal((VoiceSpeed.Normal, VoiceSpeed.Normal), (opened.OutgoingVoiceSpeed, opened.IncomingVoiceSpeed));
    }

    [Theory]
    [InlineData("outgoingVoiceSpeed", "\"1.0\"")]
    [InlineData("outgoingVoiceSpeed", "\"0.85\"")]
    [InlineData("outgoingVoiceSpeed", "\"2\"")]
    [InlineData("outgoingVoiceSpeed", "\"NaN\"")]
    [InlineData("outgoingVoiceSpeed", "\"\"")]
    [InlineData("outgoingVoiceSpeed", "0.8")]
    [InlineData("outgoingVoiceSpeed", "null")]
    [InlineData("incomingVoiceSpeed", "\"0\"")]
    [InlineData("incomingVoiceSpeed", "\"-1\"")]
    [InlineData("incomingVoiceSpeed", "\"1.30\"")]
    [InlineData("incomingVoiceSpeed", "\" 1.3\"")]
    [InlineData("incomingVoiceSpeed", "\"Normal\"")]
    [InlineData("incomingVoiceSpeed", "1")]
    public void Any_other_speed_is_a_file_this_build_cannot_read_and_changes_nothing(string field, string value)
    {
        var settings = SettingsStore.Open(data.Path);
        Assert.True(settings.SetIncomingVoiceSpeed(VoiceSpeed.Slower).IsSaved);
        var path = Path.Combine(data.Path, SettingsStore.FileName);
        var damaged = JsonNode.Parse(File.ReadAllBytes(path))!.AsObject();
        damaged[field] = JsonNode.Parse(value);
        File.WriteAllText(path, damaged.ToJsonString());
        var before = File.ReadAllBytes(path);

        Assert.Throws<SettingsUnreadableException>(() => SettingsStore.Open(data.Path));
        Assert.Equal(before, File.ReadAllBytes(path));

        var file = elsewhere.File("damaged.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(damaged));
        var reading = settings.ReadImport(file);
        Assert.NotNull(reading.Refusal);
        Assert.Equal(VoiceSpeed.Slower, settings.Current.IncomingVoiceSpeed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(85)]
    [InlineData(200)]
    public void A_speed_that_is_not_offered_is_refused_and_saves_nothing(int percent)
    {
        var settings = SettingsStore.Open(data.Path);

        Assert.False(settings.SetOutgoingVoiceSpeed((VoiceSpeed)percent).IsSaved);
        Assert.False(settings.SetIncomingVoiceSpeed((VoiceSpeed)percent).IsSaved);
        Assert.False(File.Exists(Path.Combine(data.Path, SettingsStore.FileName)));
        Assert.Equal((VoiceSpeed.Normal, VoiceSpeed.Normal), (settings.Current.OutgoingVoiceSpeed, settings.Current.IncomingVoiceSpeed));
    }
}
