using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Headless Edge layout, interaction, rollback, focus retention, and Used-now checks for Settings → Outgoing,
/// Incoming, and Voices across dark/light themes and window sizes (G7–G10, G13–G16, G23, G25–G29, G32, P2–P4, R2,
/// State: Settings).
/// </summary>
public sealed class DirectionAndVoiceSettingsPageTests
{
    private static readonly AudioFormat Mono16k = new(CapturedBlock.SampleRate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    private static List<JsonObject> ParsedIntents(PageRun page) =>
        [.. page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == WindowMessages.IntentType)];

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 560, ThemeChoice.Dark)]
    [InlineData(800, 560, ThemeChoice.Light)]
    public void Outgoing_and_incoming_fit_without_overflow_and_render_icons_across_sizes_and_themes(
        int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.Settle();
        app.PageLoaded();

        var outgoing = RunAtSize(width, height, [
            .. app.Sent.Select(Deliver),
            Click(Outgoing),
            NoHorizontalOverflow(),
            FullViewWidth("outgoing-view"),
            IconRendered("#outgoing-view .icon"),
            Reveal(StylePushToTalk), WithinViewport(StylePushToTalk),
            Reveal(StyleOpenMic), WithinViewport(StyleOpenMic),
            Reveal(Pause), WithinViewport(Pause),
            Reveal(Maximum), WithinViewport(Maximum),
            Reveal(Voice), WithinViewport(Voice),
            Reveal(Original), WithinViewport(Original),
            Reveal(LagLimit), WithinViewport(LagLimit),
            Reveal(MonitorVolume), WithinViewport(MonitorVolume),
        ]);
        Assert.Equal("push-to-talk", SelectedCaptureStyle(outgoing));
        Assert.Contains("<kbd class=\"kbd\">F8</kbd>", outgoing.Dom, StringComparison.Ordinal);

        var incoming = RunAtSize(width, height, [
            .. app.Sent.Select(Deliver),
            Click("nav-incoming"),
            NoHorizontalOverflow(),
            FullViewWidth("incoming-view"),
            IconRendered("#incoming-view .icon"),
            Reveal("incoming-voice-volume"), WithinViewport("incoming-voice-volume"),
            Reveal("incoming-pause"), WithinViewport("incoming-pause"),
            Reveal("incoming-maximum"), WithinViewport("incoming-maximum"),
            Reveal("incoming-lag-limit"), WithinViewport("incoming-lag-limit"),
            Reveal("listening"), WithinViewport("listening"),
        ]);
        Assert.DoesNotContain("id=\"call-app-choice\"", incoming.Dom.Split("id=\"incoming-view\"")[1].Split("id=\"audio-devices-view\"")[0], StringComparison.Ordinal);
        Assert.Contains("call app's own sound always plays unchanged", incoming.TextOf("call-app-unchanged-note"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("incoming-original-volume", incoming.Dom, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("call-app-volume", incoming.Dom, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Steppers_preserve_uncommitted_focused_edits_across_views_and_never_duplicate_blur_and_step_click()
    {
        using var app = new AppRig();
        app.PageLoaded();
        var initial = app.Sent.Select(Deliver).ToArray();

        // Outgoing: focus #open-mic-pause, type an uncommitted value, deliver a newer view, then click '+' stepper and blur.
        Assert.True(app.Settings.SetOpenMicPauseMilliseconds(600).IsSaved);
        app.Settle();
        var laterView = Deliver(app.View.ToJsonString());

        var outgoingStep = Run([
            .. initial,
            Click(Outgoing),
            FocusId(Pause),
            TypeIn(Pause, "0.4"),
            laterView,
            PointerClick("[data-step-target='open-mic-pause'][data-step-dir='1']"),
            CommitValue(Pause),
        ]);
        var outgoingIntent = Assert.Single(ParsedIntents(outgoingStep));
        Assert.Equal("set-open-mic-pause", (string?)outgoingIntent["name"]);
        Assert.Equal("500", (string?)outgoingIntent["arguments"]!["value"]);

        // Incoming: focus #incoming-pause, type an uncommitted value, deliver a newer view, then click '+' stepper and blur.
        Assert.True(app.Settings.SetIncomingPauseMilliseconds(700).IsSaved);
        app.Settle();
        var laterIncomingView = Deliver(app.View.ToJsonString());

        var incomingStep = Run([
            .. initial,
            Click("nav-incoming"),
            FocusId("incoming-pause"),
            TypeIn("incoming-pause", "0.5"),
            laterIncomingView,
            PointerClick("[data-step-target='incoming-pause'][data-step-dir='1']"),
            CommitValue("incoming-pause"),
        ]);
        var incomingIntent = Assert.Single(ParsedIntents(incomingStep));
        Assert.Equal("set-incoming-pause", (string?)incomingIntent["name"]);
        Assert.Equal("600", (string?)incomingIntent["arguments"]!["value"]);

        // Lag-limit '+' stepper moves from None to the shortest finite choice (2000 ms) in one intent.
        var lagStep = Run([
            .. initial,
            Click(Outgoing),
            PointerClick("[data-lag-target='outgoing-lag-limit'][data-step-dir='1']"),
        ]);
        var lagIntent = Assert.Single(ParsedIntents(lagStep));
        Assert.Equal("set-outgoing-lag-limit", (string?)lagIntent["name"]);
        Assert.Equal("2000", (string?)lagIntent["arguments"]!["value"]);
    }

    [Fact]
    public void Refused_saves_roll_back_visual_controls_with_feedback_and_accepted_saves_sync_with_session()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var initial = app.Sent.Select(Deliver).ToArray();

        // 1. Accepted saves from Settings → Outgoing and Incoming synchronize with Session quick controls.
        var acceptOutgoing = Run([
            .. initial,
            Click(Outgoing),
            ChooseCaptureStyle("open-mic"),
            ChangeValue(Original, "35"),
            ChangeValue(MonitorVolume, "45"),
        ]);
        Assert.Equal(3, SendIntents(app, acceptOutgoing, firstId: 1));
        var acceptIncoming = Run([.. app.Sent.Select(Deliver), Click("nav-incoming"), Click("listening")]);
        Assert.Equal(1, SendIntents(app, acceptIncoming, firstId: 10));

        var syncedSession = Run([.. app.Sent.Select(Deliver)]);
        Assert.Contains("id=\"session-capture-open-mic\" data-session-capture-style=\"open-mic\" aria-pressed=\"true\"", syncedSession.Dom, StringComparison.Ordinal);
        Assert.Equal("35", syncedSession.FieldValues["session-original-volume"]);
        Assert.Equal("45", syncedSession.FieldValues["session-monitor-volume"]);
        // Session's Incoming card and Settings → Incoming stay in sync on the saved Listening value (G25).
        Assert.Equal("true", syncedSession.FieldValues["listening"]);
        Assert.Equal("true", syncedSession.FieldValues["session-listening"]);

        // 2. Refused saves keep both native and visual controls at confirmed values and surface #save-feedback.
        var beforeRefusal = app.Sent.Count;
        var confirmedView = app.Sent.Select(Deliver).ToArray();
        var attempt = Run([
            .. confirmedView,
            Click(Outgoing),
            ChooseCaptureStyle("push-to-talk"),
            ChangeValue(Original, "80"),
            PointerClick("[data-lag-target='outgoing-lag-limit'][data-step-dir='1']"),
            Click("nav-incoming"),
            Click("listening"),
        ]);
        var posted = ParsedIntents(attempt);
        Assert.Equal(4, posted.Count);
        using (app.DenyCreatingSettingsFiles())
        {
            long id = 20;
            foreach (var intent in posted)
            {
                intent["id"] = id++;
                app.PageSays(intent.ToJsonString());
            }
        }

        var replies = app.Sent.Skip(beforeRefusal).Select(Deliver).ToArray();
        var afterRefusal = Run([
            .. confirmedView,
            Click(Outgoing),
            ChooseCaptureStyle("push-to-talk"),
            ChangeValue(Original, "80"),
            PointerClick("[data-lag-target='outgoing-lag-limit'][data-step-dir='1']"),
            Click("nav-incoming"),
            Click("listening"),
            .. replies,
            Click(Outgoing),
        ]);
        Assert.Equal("open-mic", SelectedCaptureStyle(afterRefusal));
        Assert.Equal("35", afterRefusal.FieldValues[Original]);
        Assert.Equal("35", afterRefusal.FieldValues["slider-outgoing-original-volume"]);
        Assert.Equal("none", afterRefusal.SelectedValues[LagLimit]);
        Assert.Equal("true", afterRefusal.FieldValues["listening"]);
        Assert.False(afterRefusal.IsHidden("save-feedback"));
        Assert.Contains("could not be saved", afterRefusal.TextOf("save-feedback"), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 560, ThemeChoice.Dark)]
    [InlineData(800, 560, ThemeChoice.Light)]
    public void Voices_with_30_voices_per_language_scrolls_as_one_pane_without_overflow_across_sizes_and_themes(
        int width, int height, ThemeChoice theme)
    {
        var gemini30 = new ScriptedEngine(EngineName.Gemini) { VoiceCount = 30 };
        gemini30.SetReady(true);
        using var app = new AppRig(gemini: gemini30);
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
        var created = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "Call context");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.Settle();
        app.PageLoaded();
        app.WaitForView(view => (string?)view["voices"]!["engine"] == "gemini");

        var page = RunAtSize(width, height, [
            .. app.Sent.Select(Deliver),
            Click("nav-voices"),
            NoHorizontalOverflow(),
            FullViewWidth("voices-view"),
            IconRendered("#voices-view .icon"),
            PaneScrollsAsOne("voices-view"),
        ]);
        Assert.Equal("These are Gemini's voices; each engine has its own. Samples play in your headphones only. Choose headphones first.",
            page.TextOf("voices-used-now-engine"));
        Assert.Equal("Used now, with Apex – Japanese", page.TextOf("voices-used-now-title"));
        Assert.Equal("English · en-voice-1", VoicesPage.WordsOf(page, "voices-used-outgoing"));
        Assert.Equal("Japanese · ja-voice-1", VoicesPage.WordsOf(page, "voices-used-incoming"));
        Assert.True(page.Has("use-voice-en-en-voice-30"));
        Assert.True(page.Has("use-voice-ja-ja-voice-30"));
        Assert.True(page.Has("use-voice-zh-zh-voice-30"));
    }

    [Fact]
    public void Voices_retains_keyboard_focus_across_choose_and_sample_updates_and_resolves_used_now_for_separate_profiles()
    {
        using var app = new AppRig();
        app.MakeHeadphonesPresent();
        app.Local.SetReady(true);
        var outgoingProfile = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "Game call");
        var incomingProfile = app.Settings.CreateProfile("Mandarin Call", Language.MandarinChinese, Language.English, "Friends");
        Assert.True(app.Settings.SelectProfile(outgoingProfile.ProfileId!).IsSaved);
        app.Settle();
        app.PageLoaded();

        // 1. Sample voice: keyboard focus remains on the operated Sample button across preparing and playing updates.
        var initial = app.Sent.Select(Deliver).ToArray();
        var askSample = Run([.. initial, Click("nav-voices"), FocusId("sample-voice-en-en-voice-2"), Click("sample-voice-en-en-voice-2")]);
        var sampleIntent = Assert.Single(ParsedIntents(askSample));
        app.PageSays(sampleIntent.ToJsonString());
        var preparingView = Deliver(app.View.ToJsonString());
        app.Steps.EndSynthesize();
        var playingView = Deliver(app.View.ToJsonString());

        var afterSample = Run([
            .. initial,
            Click("nav-voices"),
            FocusId("sample-voice-en-en-voice-2"),
            Click("sample-voice-en-en-voice-2"),
            preparingView,
            playingView,
        ]);
        Assert.Equal("sample-voice-en-en-voice-2", afterSample.FocusedId);
        Assert.Equal(("playing", "Playing a sample of en-voice-2 in English in your headphones"),
            VoicesPage.SampleState(afterSample, "sample-voice-en-en-voice-2"));

        // 2. Choose voice: in-place DOM update moves focus cleanly from Use, which gives way to the words In use, to its row's Sample button (never body).
        var beforeChoose = app.Sent.Select(Deliver).ToArray();
        var askChoose = Run([.. beforeChoose, Click("nav-voices"), FocusId("use-voice-en-en-voice-2"), Click("use-voice-en-en-voice-2")]);
        var chooseIntent = Assert.Single(ParsedIntents(askChoose));
        chooseIntent["id"] = 2;
        app.PageSays(chooseIntent.ToJsonString());
        var chosenView = Deliver(app.View.ToJsonString());

        var afterChoose = Run([
            .. beforeChoose,
            Click("nav-voices"),
            FocusId("use-voice-en-en-voice-2"),
            Click("use-voice-en-en-voice-2"),
            chosenView,
        ]);
        Assert.Equal("sample-voice-en-en-voice-2", afterChoose.FocusedId);
        Assert.True(afterChoose.IsHidden("use-voice-en-en-voice-2"));
        Assert.False(afterChoose.IsHidden("in-use-voice-en-en-voice-2"));
        Assert.Equal("English · en-voice-2", VoicesPage.WordsOf(afterChoose, "voices-used-outgoing"));
        Assert.Equal("Japanese · ja-voice-1", VoicesPage.WordsOf(afterChoose, "voices-used-incoming"));

        // 3. Separate incoming profile: Used now resolves outgoing callLanguage and incoming userLanguage from each governing profile.
        Assert.True(app.Settings.SelectIncomingProfile(incomingProfile.ProfileId!).IsSaved);
        app.Settle();
        var separate = Run([.. app.Sent.Select(Deliver), Click("nav-voices")]);
        Assert.Equal("Used now", separate.TextOf("voices-used-now-title"));
        Assert.Equal("English · en-voice-2 (Apex – Japanese)", VoicesPage.WordsOf(separate, "voices-used-outgoing"));
        Assert.Equal("Mandarin Chinese · zh-voice-1 (Mandarin Call)", VoicesPage.WordsOf(separate, "voices-used-incoming"));
    }

    [Fact]
    public void First_view_enables_timing_steppers_custom_lag_limit_steps_in_order_and_long_profile_name_wraps_on_voices()
    {
        using var app = new AppRig();
        var longName = new string('A', 96);
        var created = app.Settings.CreateProfile(longName, Language.Japanese, Language.English, "Context");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        Assert.True(app.Settings.SetOutgoingLagLimitMilliseconds(2500).IsSaved);
        app.Settle();
        app.PageLoaded();
        var singleView = Deliver(app.View.ToJsonString());

        // 1. On the very first view, timing steppers are enabled and step cleanly.
        var firstOutgoing = Run(singleView, Click(Outgoing), PointerClick("[data-step-target='open-mic-pause'][data-step-dir='1']"));
        var pauseIntent = Assert.Single(ParsedIntents(firstOutgoing));
        Assert.Equal("set-open-mic-pause", (string?)pauseIntent["name"]);
        Assert.Equal("900", (string?)pauseIntent["arguments"]!["value"]);

        var firstIncoming = Run(singleView, Click("nav-incoming"), PointerClick("[data-step-target='incoming-pause'][data-step-dir='1']"));
        var incomingPauseIntent = Assert.Single(ParsedIntents(firstIncoming));
        Assert.Equal("set-incoming-pause", (string?)incomingPauseIntent["name"]);
        Assert.Equal("900", (string?)incomingPauseIntent["arguments"]!["value"]);

        // 2. A saved custom 2.5s lag limit sits between 2s and 3s, so '-' requests 2000 and '+' requests 3000.
        var customMinus = Run(singleView, Click(Outgoing), PointerClick("[data-lag-target='outgoing-lag-limit'][data-step-dir='-1']"));
        Assert.Equal("2000", (string?)Assert.Single(ParsedIntents(customMinus))["arguments"]!["value"]);
        var customPlus = Run(singleView, Click(Outgoing), PointerClick("[data-lag-target='outgoing-lag-limit'][data-step-dir='1']"));
        Assert.Equal("3000", (string?)Assert.Single(ParsedIntents(customPlus))["arguments"]!["value"]);

        // 3. A 96-character unbroken profile name in Used now wraps without horizontal overflow at 1280x800 and 800x560.
        RunAtSize(1280, 800, singleView, Click("nav-voices"), NoHorizontalOverflow());
        RunAtSize(800, 560, singleView, Click("nav-voices"), NoHorizontalOverflow());
    }
}
