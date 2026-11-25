using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Hotkeys;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

public sealed class MicrophoneLevelPageTests
{
    private const string ChooserMeter = "chooser-microphone-level";
    private const string SessionMeter = "session-microphone-level";
    private static readonly TimeSpan ReadingPeriod = TimeSpan.FromMilliseconds(100);

    [Fact]
    public void The_chooser_shows_the_chosen_microphones_raw_peak_in_every_mode_and_stops_when_closed()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        rig.PageLoaded();
        microphone.Sound = _ => -0.5f;
        rig.Advance(ReadingPeriod);
        Assert.Empty(Levels(rig));

        var open = HeadlessPage.Run(HeadlessPage.Click("nav-audio-devices"));
        rig.PageSays(Assert.Single(Posts(open, "microphone-chooser")));
        var view = rig.Sent.Last(IsView);
        var views = rig.ViewsSent.Count;
        rig.Advance(ReadingPeriod);

        Assert.Equal(0.5f, Peak(Levels(rig)[^1]));
        Assert.Equal(views, rig.ViewsSent.Count);
        Assert.Empty(rig.ClipFrames());
        var shown = HeadlessPage.Run(HeadlessPage.Click("nav-audio-devices"), HeadlessPage.Deliver(view), HeadlessPage.Deliver(Levels(rig)[^1]));
        Assert.True(shown.IsShown(ChooserMeter));
        Assert.Equal("0.5", MeterValue(shown, ChooserMeter));

        foreach (var (mode, input, expected) in new[] { ("pass-through", 1f, 1f), ("translating", 0f, 0f) })
        {
            Assert.True((bool)rig.PageAsks(mode, id: rig.ViewsSent.Count)["accepted"]!);
            microphone.Sound = _ => input;
            rig.Advance(ReadingPeriod);
            Assert.Equal(expected, Peak(Levels(rig)[^1]));
        }

        var close = HeadlessPage.Run(HeadlessPage.Click("nav-audio-devices"), HeadlessPage.Click("nav-session"));
        rig.PageSays(Posts(close, "microphone-chooser").Last());
        var sent = Levels(rig).Count;
        rig.Advance(ReadingPeriod);
        Assert.Equal(sent, Levels(rig).Count);
    }

    [Theory]
    [InlineData("release")]
    [InlineData("cancel")]
    [InlineData("leave translating")]
    [InlineData("unplug")]
    public void The_session_meter_moves_during_a_silent_original_hold_and_clears_when_it_ends(string end)
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating")["accepted"]!);
        rig.Advance(ReadingPeriod);
        Assert.Empty(Levels(rig));

        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        var start = rig.Sent.Last(IsView);
        microphone.Sound = _ => 0.25f;
        rig.Advance(ReadingPeriod);
        var quiet = Levels(rig)[^1];
        microphone.Sound = _ => -0.75f;
        rig.Advance(ReadingPeriod);
        var loud = Levels(rig)[^1];
        Assert.Equal(0.25f, Peak(quiet));
        Assert.Equal(0.75f, Peak(loud));
        Assert.Empty(rig.ClipFrames());
        var capturing = HeadlessPage.Run(HeadlessPage.Deliver(start), HeadlessPage.Deliver(quiet), HeadlessPage.Deliver(loud));
        Assert.True(capturing.IsShown(SessionMeter));
        Assert.Equal("0.75", MeterValue(capturing, SessionMeter));

        switch (end)
        {
            case "release": rig.Keyboard.Up(KeyboardKey.F8); break;
            case "cancel": rig.PageSays("""{"type":"intent","id":2,"name":"cancel"}"""); break;
            case "leave translating": rig.PageAsks("pass-through", id: 3); break;
            case "unplug": microphone.Remove(); break;
        }

        rig.Settle();
        var stop = rig.Sent.Last(IsView);
        var endCount = Levels(rig).Count;
        rig.Advance(ReadingPeriod);
        Assert.Equal(endCount, Levels(rig).Count);
        var ended = HeadlessPage.Run(HeadlessPage.Deliver(start), HeadlessPage.Deliver(loud), HeadlessPage.Deliver(stop), HeadlessPage.Deliver(loud));
        Assert.False(ended.IsShown(SessionMeter));
    }

    [Fact]
    public void The_chooser_clears_on_a_new_choice_and_on_replacement_by_name()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        rig.PageShowsMicrophoneChooser(1);
        var first = rig.Edge.AddMicrophone("first", "Primary microphone");
        var second = rig.Edge.AddMicrophone("second", "USB microphone");
        first.Sound = _ => 1f;
        second.Sound = _ => 0.25f;
        rig.Advance(ReadingPeriod);
        Assert.Empty(Levels(rig));

        Choose(rig, 1, "first");
        rig.Advance(ReadingPeriod);
        var firstView = rig.Sent.Last(IsView);
        var firstLevel = Levels(rig)[^1];
        Assert.Equal(1f, Peak(firstLevel));

        Choose(rig, 2, "second");
        var secondView = rig.Sent.Last(IsView);
        var cleared = HeadlessPage.Run(HeadlessPage.Click("nav-audio-devices"), HeadlessPage.Deliver(firstView),
            HeadlessPage.Deliver(firstLevel), HeadlessPage.Deliver(secondView), HeadlessPage.Deliver(firstLevel));
        Assert.False(cleared.IsShown(ChooserMeter));
        Assert.False(first.Stream!.IsRunning);
        rig.Advance(ReadingPeriod);
        Assert.Equal(0.25f, Peak(Levels(rig)[^1]));

        var replacement = rig.Edge.AddMicrophone("replacement", "USB microphone");
        replacement.Sound = _ => 0.75f;
        second.Remove();
        rig.Advance(ReadingPeriod);
        Assert.Equal(0.75f, Peak(Levels(rig)[^1]));
        var replacementView = rig.Sent.Last(IsView);
        var replacementLevel = Levels(rig)[^1];

        // Windows lists the saved endpoint again. It replaces the live fallback without unplugging it.
        second.Return();
        rig.Settle();
        var returned = HeadlessPage.Run(HeadlessPage.Click("nav-audio-devices"), HeadlessPage.Deliver(replacementView),
            HeadlessPage.Deliver(replacementLevel), HeadlessPage.Deliver(rig.Sent.Last(IsView)), HeadlessPage.Deliver(replacementLevel));
        Assert.False(returned.IsShown(ChooserMeter));
        Assert.False(replacement.Stream!.IsRunning);
        rig.Advance(ReadingPeriod);
        Assert.Equal(0.25f, Peak(Levels(rig)[^1]));

        replacement.Remove();
        second.Remove();
        rig.Settle();
        var count = Levels(rig).Count;
        rig.Advance(ReadingPeriod);
        Assert.Equal(count, Levels(rig).Count);
        var missing = HeadlessPage.Run(HeadlessPage.Click("nav-audio-devices"), HeadlessPage.Deliver(replacementView),
            HeadlessPage.Deliver(replacementLevel), HeadlessPage.Deliver(rig.Sent.Last(IsView)), HeadlessPage.Deliver(replacementLevel));
        Assert.False(missing.IsShown(ChooserMeter));
    }

    [Fact]
    public void Reload_clears_the_chooser_subscription_and_restores_level_during_an_existing_hold()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        microphone.Sound = _ => 0.5f;
        rig.PageLoaded();
        rig.PageShowsMicrophoneChooser(1);
        rig.Advance(ReadingPeriod);
        Assert.NotEmpty(Levels(rig));

        rig.PageFails();
        rig.PageLoaded();
        var count = Levels(rig).Count;
        rig.Advance(ReadingPeriod);
        Assert.Equal(count, Levels(rig).Count);

        rig.PageAsks("translating");
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Advance(ReadingPeriod);
        rig.PageFails();
        rig.PageLoaded();
        var replay = rig.Sent.Last(IsView);
        count = Levels(rig).Count;
        rig.Advance(ReadingPeriod);
        Assert.True(Levels(rig).Count > count);
        var recovered = HeadlessPage.Run(HeadlessPage.Deliver(replay), HeadlessPage.Deliver(Levels(rig)[^1]));
        Assert.True(recovered.IsShown(SessionMeter));
        Assert.Equal("0.5", MeterValue(recovered, SessionMeter));
    }

    [Fact]
    public void A_quick_reopen_cannot_show_a_reading_for_the_chooser_visit_that_closed()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.PageShowsMicrophoneChooser(1);
        microphone.Sound = _ => 1f;
        rig.Advance(ReadingPeriod);
        var firstView = rig.Sent.Last(IsView);
        var firstPeak = Levels(rig)[^1];

        var page = HeadlessPage.Run(HeadlessPage.Click("nav-audio-devices"), HeadlessPage.Deliver(firstView),
            HeadlessPage.Deliver(firstPeak), HeadlessPage.Click("nav-session"), HeadlessPage.Click("nav-audio-devices"),
            HeadlessPage.Deliver(firstPeak));
        Assert.False(page.IsShown(ChooserMeter));

        foreach (var visit in Posts(page, "microphone-chooser").Skip(1))
        {
            rig.PageSays(visit);
        }
        microphone.Sound = _ => 0.25f;
        rig.Advance(ReadingPeriod);
        var reopened = HeadlessPage.Run(HeadlessPage.Click("nav-audio-devices"), HeadlessPage.Click("nav-session"),
            HeadlessPage.Click("nav-audio-devices"), HeadlessPage.Deliver(rig.Sent.Last(IsView)), HeadlessPage.Deliver(Levels(rig)[^1]));
        Assert.True(reopened.IsShown(ChooserMeter));
        Assert.Equal("0.25", MeterValue(reopened, ChooserMeter));
    }

    [Fact]
    public void Leaving_the_chooser_during_a_hold_keeps_the_current_session_reading()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.PageAsks("translating");
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        var started = HeadlessPage.Run(HeadlessPage.Deliver(rig.Sent.Last(IsView)));
        Assert.True(started.IsShown("session-microphone-reading"));
        Assert.False(started.IsShown(SessionMeter));
        rig.PageShowsMicrophoneChooser(1);
        microphone.Sound = _ => 0.5f;
        rig.Advance(ReadingPeriod);
        var chooserView = rig.Sent.Last(IsView);
        var level = Levels(rig)[^1];

        rig.PageShowsMicrophoneChooser(null);
        var sessionView = rig.Sent.Last(IsView);
        var session = HeadlessPage.Run(HeadlessPage.Click("nav-audio-devices"), HeadlessPage.Deliver(chooserView),
            HeadlessPage.Deliver(level), HeadlessPage.Click("nav-session"), HeadlessPage.Deliver(sessionView));
        Assert.True(session.IsShown(SessionMeter));
        Assert.Equal("0.5", MeterValue(session, SessionMeter));
    }

    [Theory]
    [InlineData("nav-profiles", "profiles-view")]
    [InlineData("nav-engines", "engines-view")]
    [InlineData("nav-audio-devices", "audio-devices-view")]
    public void The_capture_level_stays_visible_in_other_views_until_the_hold_ends(string viewButton, string panel)
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        microphone.Sound = _ => 0.5f;
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating")["accepted"]!);
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(ReadingPeriod);
        PageStep[] hold =
        [
            HeadlessPage.Deliver(rig.Sent.Last(IsView)),
            HeadlessPage.Click(viewButton),
            HeadlessPage.Deliver(Levels(rig)[^1]),
        ];
        var capturing = HeadlessPage.RunAtSize(800, 560, hold);
        Assert.True(capturing.IsShown(panel));
        Assert.True(capturing.IsShown(SessionMeter));
        Assert.Equal("0.5", MeterValue(capturing, SessionMeter));

        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
        var released = HeadlessPage.RunAtSize(800, 560, [.. hold, HeadlessPage.Deliver(rig.Sent.Last(IsView))]);
        Assert.False(released.IsShown(SessionMeter));
    }

    private static List<string> Levels(AppRig rig) => rig.MicrophoneLevelsSent.Select(level => level.ToJsonString()).ToList();

    private static float Peak(string message) => (float)JsonNode.Parse(message)!["peak"]!;

    private static void Choose(AppRig rig, long id, string endpoint)
    {
        rig.PageSays($$$"""{"type":"intent","id":{{{id}}},"name":"choose-microphone","arguments":{"endpointId":"{{{endpoint}}}"}}""");
        rig.Settle();
        Assert.Equal(endpoint, (string?)rig.View["microphone"]!["endpointId"]);
    }

    private static IEnumerable<string> Posts(PageRun page, string type) => page.Posted.Where(post => Type(post) == type);

    private static string? Type(string json) => (string?)JsonNode.Parse(json)!["type"];

    private static bool IsView(string json) => Type(json) == "view";

    private static string MeterValue(PageRun page, string id)
    {
        var tag = Regex.Match(page.Dom, $"<meter[^>]+id=\"{id}\"[^>]*>");
        return Regex.Match(tag.Value, "\\bvalue=\"([^\"]+)\"").Groups[1].Value;
    }
}
