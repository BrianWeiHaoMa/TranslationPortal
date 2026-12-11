using System.Text.Json.Nodes;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session's status lines say only what is true now: the Outgoing card's last outcome lasts until the next utterance or
/// a change of mode, outgoing profile or engine (G16, G1), the push-to-talk key shows only where it captures (G8, G29),
/// the call app's sound line only while it runs (G14), the monitor line only while the headphones are present (G28),
/// and a row whose sound is still being captured says so, as the card does, until its release.
/// </summary>
public sealed class SessionStatusLinesPageTests
{
    private const string Card = "capture-style-status";

    [Fact]
    public void The_last_outcome_is_cleared_by_a_mode_change_and_no_earlier_utterance_brings_it_back()
    {
        using var rig = Ready(out var translating);
        var passThrough = translating.DeepClone();
        passThrough["outgoing"]!["mode"] = "pass-through";

        var page = Run([
            .. rig.Sent.Select(Deliver), Deliver(translating.ToJsonString()), Deliver(Failed(1, 3)),
            Deliver(passThrough.ToJsonString()), Deliver(translating.ToJsonString()),
        ]);

        Assert.DoesNotContain("Failed", page.TextOf(Card), StringComparison.Ordinal);
        Assert.Contains("call hears the translation", page.TextOf(Card), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("profile")]
    [InlineData("engine")]
    public void A_change_of_profile_or_engine_clears_the_last_outcome_and_a_late_revision_from_before_stays_away(string change)
    {
        using var rig = Ready(out var translating);
        var changed = translating.DeepClone();
        if (change == "profile")
        {
            changed["profiles"]!["selectedId"] = "another-profile";
        }
        else
        {
            changed["engine"]!["name"] = "gemini";
        }

        PageStep[] before = [.. rig.Sent.Select(Deliver), Deliver(translating.ToJsonString()), Deliver(Voiced(1, 4, "First"))];
        var shown = Run(before);
        Assert.Contains("First", shown.TextOf(Card), StringComparison.Ordinal);

        // Entry 2 began before the change and finishes after it; entry 3 begins after it.
        var cleared = Run([.. before, Deliver(Waiting(2, 1)), Deliver(changed.ToJsonString()), Deliver(Voiced(2, 4, "Second"))]);
        Assert.DoesNotContain("First", cleared.TextOf(Card), StringComparison.Ordinal);
        Assert.DoesNotContain("Second", cleared.TextOf(Card), StringComparison.Ordinal);

        var next = Run([.. before, Deliver(Waiting(2, 1)), Deliver(changed.ToJsonString()), Deliver(Voiced(2, 4, "Second")), Deliver(Voiced(3, 4, "Third"))]);
        Assert.Contains("Third", next.TextOf(Card), StringComparison.Ordinal);
    }

    [Fact]
    public void An_entry_replayed_to_a_recovered_page_never_stands_as_the_last_outcome()
    {
        using var rig = Ready(out var translating);
        var replayed = WindowMessages.Entry(new TranscriptEntry(
            1, 4, Direction.Outgoing, "認識", "First", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900),
            RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local), replayed: true);

        var page = Run([.. rig.Sent.Select(Deliver), Deliver(translating.ToJsonString()), Deliver(replayed)]);

        Assert.Equal("Voiced", page.TextOf("entry-1-outcome"));
        Assert.DoesNotContain("First", page.TextOf(Card), StringComparison.Ordinal);
    }

    [Fact]
    public void The_own_voice_line_stays_with_and_without_a_last_outcome()
    {
        using var rig = Ready(out var translating);
        var ownVoice = translating.DeepClone();
        ownVoice["outgoing"]!["carriesOwnVoice"] = true;
        var passThrough = ownVoice.DeepClone();
        passThrough["outgoing"]!["mode"] = "pass-through";

        var withEntry = Run([.. rig.Sent.Select(Deliver), Deliver(ownVoice.ToJsonString()), Deliver(Voiced(1, 4, "First"))]);
        Assert.Contains("also hears your own voice", withEntry.TextOf("session-outgoing-push-to-talk"), StringComparison.Ordinal);
        var cleared = Run([
            .. rig.Sent.Select(Deliver), Deliver(ownVoice.ToJsonString()), Deliver(Voiced(1, 4, "First")),
            Deliver(passThrough.ToJsonString()), Deliver(ownVoice.ToJsonString()),
        ]);
        Assert.Contains("also hears your own voice", cleared.TextOf(Card), StringComparison.Ordinal);
    }

    [Fact]
    public void The_push_to_talk_key_shows_only_where_it_captures()
    {
        using var rig = Ready(out var translating);
        string Line(string mode, bool test)
        {
            var view = translating.DeepClone();
            view["outgoing"]!["mode"] = mode;
            view["headphoneTest"]!["active"] = test;
            view["headphoneTest"]!["awaitingHold"] = test;
            var page = Run([.. rig.Sent.Select(Deliver), Deliver(view.ToJsonString())]);
            return page.IsHidden("session-outgoing-push-to-talk") ? "" : page.TextOf("session-outgoing-push-to-talk");
        }

        Assert.Equal("", Line("pass-through", test: false));
        Assert.Equal("", Line("off", test: false));
        Assert.Equal("Push-to-talk: F8", Line("off", test: true));
    }

    [Fact]
    public void The_call_apps_sound_line_shows_only_while_it_runs()
    {
        using var rig = Ready(out _);
        rig.Edge.AddProcess(100, 0, 200, DirectionsRig.Discord.Path, DirectionsRig.Discord.ProductName, DirectionsRig.Discord.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(DirectionsRig.Discord).IsSaved);
        rig.Settle();
        Assert.Equal("present", (string?)rig.View["incoming"]!["callApp"]!["state"]);
        var notRunning = rig.View.DeepClone();
        notRunning["incoming"]!["callApp"]!["state"] = "not-running";

        Assert.False(Run([.. rig.Sent.Select(Deliver)]).IsHidden("incoming-summary-sound"));
        Assert.True(Run([.. rig.Sent.Select(Deliver), Deliver(notRunning.ToJsonString())]).IsHidden("incoming-summary-sound"));
    }

    [Fact]
    public void The_monitor_line_shows_only_while_the_headphones_are_present_and_keeps_its_place()
    {
        using var rig = Ready(out _);
        Assert.True((bool)rig.View["headphones"]!["present"]!);
        var missing = rig.View.DeepClone();
        missing["headphones"]!["present"] = false;

        var present = Run([.. rig.Sent.Select(Deliver), ReadStyle("#session-monitor-volume", "visibility")]);
        var absent = Run([.. rig.Sent.Select(Deliver), Deliver(missing.ToJsonString()), ReadStyle("#session-monitor-volume", "visibility")]);

        Assert.Equal("visible", present.Styles["#session-monitor-volume visibility"]);
        Assert.Equal("hidden", absent.Styles["#session-monitor-volume visibility"]);
        Assert.False(absent.IsHidden("session-monitor-volume"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_held_rows_stage_is_capture_until_the_release_then_recognizing(bool test)
    {
        using var rig = new AppRig(withCable: !test);
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)(test ? rig.PageAsks(1, "start-headphone-test") : rig.PageAsks("translating", 1))["accepted"]!);
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(200));

        var held = Run([.. rig.Sent.Select(Deliver)]);
        Assert.Equal("Capturing", held.TextOf("entry-1-outcome"));
        Assert.Equal("Capturing…", held.TextOf("entry-1-placeholder"));
        Assert.True(held.IsShown("session-microphone-level"));

        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(50));

        var released = Run([.. rig.Sent.Select(Deliver)]);
        Assert.Equal("Recognizing", released.TextOf("entry-1-outcome"));
        Assert.Equal("Recognizing…", released.TextOf("entry-1-placeholder"));
    }

    // Translating in push-to-talk with F8 assigned and headphones present; the page has the host's own messages.
    private static AppRig Ready(out JsonObject translating)
    {
        var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating", 1)["accepted"]!);
        translating = (JsonObject)rig.View.DeepClone();
        Assert.Equal("push-to-talk", (string?)translating["outgoingSettings"]!["captureStyle"]);
        return rig;
    }

    private static string Failed(int number, int revision) => WindowMessages.Entry(new TranscriptEntry(
        number, revision, Direction.Outgoing, null, null, UtteranceOutcome.Failed, new StepFailure(FailureCause.NoSpeech, "No speech was heard."),
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local));

    private static string Waiting(int number, int revision) => WindowMessages.Entry(new TranscriptEntry(
        number, revision, Direction.Outgoing, null, null, null, null,
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local));

    private static string Voiced(int number, int revision, string translated) => WindowMessages.Entry(new TranscriptEntry(
        number, revision, Direction.Outgoing, "認識", translated, UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(900),
        RecognizedLanguage: Language.Japanese, TranslatedLanguage: Language.English, Engine: EngineName.Local));
}
