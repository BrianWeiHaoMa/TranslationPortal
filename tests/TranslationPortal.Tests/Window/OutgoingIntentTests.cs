using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

public sealed class OutgoingIntentTests
{
    [Theory]
    [InlineData("set-outgoing-capture-style", "{}")]
    [InlineData("set-outgoing-capture-style", """{"value":"OpenMic"}""")]
    [InlineData("set-outgoing-capture-style", """{"value":"open-mic","extra":"1"}""")]
    [InlineData("set-open-mic-pause", """{"value":201}""")]
    [InlineData("set-open-mic-pause", """{"value":"0.201"}""")]
    [InlineData("set-open-mic-pause", """{"value":"99"}""")]
    [InlineData("set-open-mic-maximum", """{"value":"2147483648"}""")]
    [InlineData("set-open-mic-maximum", """{"value":"60001"}""")]
    [InlineData("set-outgoing-voice-volume", """{"value":"0"}""")]
    [InlineData("set-outgoing-voice-volume", """{"value":"0.009"}""")]
    [InlineData("set-outgoing-original-volume", """{"value":"NaN"}""")]
    [InlineData("set-outgoing-original-volume", """{"value":"-0.5"}""")]
    [InlineData("set-monitor-volume", """{"value":"Infinity"}""")]
    [InlineData("set-monitor-volume", """{"value":"1,000"}""")]
    [InlineData("set-monitor-volume", """{"value":"1.01"}""")]
    public void Bad_page_arguments_leave_the_saved_document_and_view_alone(string name, string arguments)
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        app.MakeEverythingPresent();
        app.PageLoaded();
        var path = storage.File(SettingsStore.FileName);
        var before = File.ReadAllBytes(path);
        var viewCount = app.ViewsSent.Count;

        app.PageSays($$$"""{"type":"intent","id":1,"name":"{{{name}}}","arguments":{{{arguments}}}}""");
        Assert.False((bool)Answer(app, 1)["accepted"]!);
        Assert.False(string.IsNullOrWhiteSpace((string?)Answer(app, 1)["reason"]));
        Assert.Equal(viewCount, app.ViewsSent.Count);
        Assert.Equal(before, File.ReadAllBytes(path));

        app.PageSays("""{"type":"intent","id":2,"name":"set-open-mic-pause","arguments":{"value":"201"}}""");
        Assert.True((bool)Answer(app, 2)["accepted"]!, Answer(app, 2).ToJsonString());
        Assert.Equal(201, app.Settings.Current.OpenMicPauseMilliseconds);
        Assert.Equal(201, (int)app.View["outgoingSettings"]!["pauseMilliseconds"]!);
    }
}
