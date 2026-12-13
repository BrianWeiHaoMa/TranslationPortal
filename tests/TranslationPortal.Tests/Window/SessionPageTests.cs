using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Session view layout, scrollable transcript with all outcomes and long entries, second headphone test with history,
/// mid-call quick controls with confirmed-setting rollback, and simultaneous refusal banners across sizes and themes
/// (G6–G15, G18, G19, G24–G29, G32, G33, R2, State: Settings).
/// </summary>
public sealed class SessionPageTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly AudioFormat Mono16k = new(Rate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Fact]
    public void A_restored_pass_through_refusal_resumes_pass_through_without_a_ready_engine()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        app.Local.SetReady(false);
        microphone.Remove();
        app.Settle();
        app.PageLoaded();
        Assert.False((bool)app.PageAsks("pass-through", id: 40)["accepted"]!);
        microphone.Return();
        app.Settle();

        var retry = Run(Deliver(app.View.ToJsonString()), PointerClick("#refusal .message-retry:not([hidden])"));
        var intent = Assert.Single(OutgoingControlsPage.Intents(retry));
        Assert.Contains("Switch to Pass-through", retry.TextOf("refusal"), StringComparison.Ordinal);
        app.PageSays(intent);
        Assert.Equal("pass-through", app.Mode);
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 560, ThemeChoice.Dark)]
    [InlineData(800, 560, ThemeChoice.Light)]
    public void Session_empty_and_capturing_states_fit_without_overflow_or_clipped_controls_across_sizes_and_themes(
        int width, int height, ThemeChoice theme)
    {
        using var rig = new AppRig();
        var mic = rig.MakeEverythingPresent();
        mic.Sound = _ => 0.65f;
        var headphones = rig.MakeHeadphonesPresent();
        rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        rig.PageLoaded();
        rig.Settle();

        var empty = RunAtSize(
            width,
            height,
            [
                .. rig.Sent.Select(Deliver),
                NoHorizontalOverflow(),
                ControlsFit(".pane-head", ".btn"),
                ControlsFit(".side", ".seg, input[type='range'], .btn"),
                IconRendered(".transcript-pane .icon"),
                IconRendered(".side .icon"),
                WithinViewport("start-headphone-test"),
                WithinViewport("empty-conversation"),
            ]);
        Assert.True(empty.IsShown("start-headphone-test"));
        Assert.False(empty.IsHidden("transcript-empty"));
        Assert.True(empty.IsHidden("transcript"));
        Assert.Contains("class=\"kbd\"", empty.TextOf("session-outgoing-keys"), StringComparison.Ordinal);
        Assert.Contains("Translate on/off", empty.TextOf("session-outgoing-keys"), StringComparison.Ordinal);
        Assert.Contains(AppRig.MicrophoneName, empty.TextOf("microphone-name"), StringComparison.Ordinal);
        Assert.Contains(headphones.Endpoint.Name, empty.TextOf("session-headphones-name"), StringComparison.Ordinal);
        Assert.Equal("0 of", empty.TextOf("recent-conversation-count"));
        Assert.True(empty.IsHidden("conversation-feedback"));
        Assert.Equal("Discord", empty.TextOf("incoming-summary-call-app-name"));
        Assert.Contains("· sound unchanged", empty.TextOf("incoming-summary-sound"), StringComparison.Ordinal);
        Assert.False(empty.IsHidden("incoming-summary-sound"));
        Assert.False(empty.IsDisabled("session-incoming-voice-volume"));
        Assert.DoesNotContain("incoming-original-volume", empty.Dom, StringComparison.OrdinalIgnoreCase);

        // Capturing state with live capture meter hosted inside Outgoing's .speak box.
        Assert.True((bool)rig.PageAsks("translating", id: 10)["accepted"]!);
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(150));

        var capturing = RunAtSize(
            width,
            height,
            [
                .. rig.Sent.Select(Deliver),
                NoHorizontalOverflow(),
                ControlsFit(".pane-head", ".btn"),
                ControlsFit("#session-outgoing-speak", "#session-microphone-level"),
            ]);
        Assert.True(capturing.IsShown("session-microphone-reading"));
        Assert.True(capturing.IsShown("session-microphone-level"));
        Assert.Equal("Capturing", capturing.TextOf("session-outgoing-speak-title"));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void Conversation_memory_count_limit_and_clear_share_one_row(int width, int height)
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var view = rig.View;
        view["recentConversation"]!["count"] = 20;
        view["recentConversation"]!["length"] = 20;
        var page = RunAtCssViewport(width, height, [Deliver(view.ToJsonString()), RevealNearest("empty-conversation"),
            ControlsFit(".recent-row", "button, select"), Inspect("recent-conversation-count")], """
            function inspectPage(id) {
              const count = document.getElementById(id);
              const heading = count.closest('.side-card').querySelector('h2');
              const range = document.createRange();
              range.selectNodeContents(heading.querySelector('button') ?? heading); // The heading's words, which open the Translation context.
              if (range.getClientRects().length !== 1) throw new Error('Recent conversation heading wrapped');
              const title = heading.getBoundingClientRect();
              const number = count.getBoundingClientRect();
              const limit = document.getElementById('session-conversation-length').getBoundingClientRect();
              const empty = document.getElementById('empty-conversation').getBoundingClientRect();
              if (title.right > number.left || number.right > limit.left || limit.right > empty.left ||
                  [number, limit, empty].some(box => box.top >= title.bottom || box.bottom <= title.top)) {
                throw new Error('Conversation memory heading, count, limit and Clear must share one row');
              }
            }
            """);
        Assert.Equal("20 of", page.TextOf("recent-conversation-count"));
    }

    [Fact]
    public void Narrow_session_keeps_the_microphone_meter_visible_when_capturing_beside_transcript_history()
    {
        using var rig = new AppRig { AcknowledgeEachEntry = true };
        var microphone = rig.MakeEverythingPresent();
        microphone.Sound = _ => 0.65f;
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating")["accepted"]!);
        rig.Hold();
        rig.Steps.EndRecognize("こんにちは");
        rig.Steps.EndTranslate("Hello");
        rig.Steps.EndSynthesize();
        rig.Advance(TimeSpan.FromSeconds(1));
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(150));

        var page = RunInFrame(699, 580, [.. rig.Sent.Select(Deliver),
            ControlsFit("#session-microphone-reading", "#session-microphone-level")]);
        Assert.True(page.IsShown("entry-1-outcome"));
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 560)]
    public void Long_mixed_cjk_transcript_and_taller_than_viewport_entry_scroll_and_acknowledge_cleanly(int width, int height)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating", id: 1)["accepted"]!);

        var entries = new List<TranscriptEntry>();
        for (var i = 1; i <= 14; i++)
        {
            var dir = i % 2 == 1 ? Direction.Outgoing : Direction.Incoming;
            var recognized = dir == Direction.Outgoing ? $"右に敵が{i}人いる、気をつけて" : $"Enemy #{i} moving on the left flank";
            var translated = dir == Direction.Outgoing ? $"Enemy #{i} on the right, watch out" : $"左側から敵{i}が移動している";
            entries.Add(new(i, 3, dir, recognized, translated, UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(1200 + (i * 50))));
        }

        entries.Add(new(15, 3, Direction.Outgoing, "回復するから援護して", "I am healing, cover me", UtteranceOutcome.CutShort, null, TimeSpan.FromMilliseconds(1800)));
        entries.Add(new(16, 2, Direction.Incoming, "Wait, third party behind us", "待って、後ろから漁夫が来た", UtteranceOutcome.NotVoiced, null));
        entries.Add(new(17, 2, Direction.Incoming, "Where did Wraith go?", null, UtteranceOutcome.Heard, null));
        entries.Add(new(18, 2, Direction.Outgoing, "テストです", "This is a test", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(950), IsTest: true));
        entries.Add(new(19, 2, Direction.Outgoing, "左の建物に入った", null, UtteranceOutcome.Failed, new StepFailure(FailureCause.ProviderUnreachable, "Gemini could not be reached.")));
        entries.Add(new(20, 1, Direction.Outgoing, "今向かってる", null, null, null));

        var steps = new List<PageStep>(rig.Sent.Select(Deliver));
        steps.AddRange(entries.Select(entry => Deliver(WindowMessages.Entry(entry))));
        steps.Add(NoHorizontalOverflow());
        steps.Add(TranscriptScrollsCleanly("entry-1-recognized"));
        steps.Add(IconRendered(".transcript .icon"));

        var page = RunAtSize(width, height, [.. steps]);
        Assert.Equal(Enumerable.Range(1, 20).ToList(), page.RowNumbers());
        Assert.Equal("Voiced", page.TextOf("entry-1-outcome"));
        Assert.Equal("Cut short", page.TextOf("entry-15-outcome"));
        Assert.Equal("Not voiced", page.TextOf("entry-16-outcome"));
        Assert.Equal("Heard", page.TextOf("entry-17-outcome"));
        Assert.Equal("Test", page.TextOf("entry-18-test"));
        Assert.Equal("Failed", page.TextOf("entry-19-outcome"));
        Assert.Equal("Gemini could not be reached.", page.TextOf("entry-19-cause"));
        Assert.Equal("Translating", page.TextOf("entry-20-outcome"));

        // Entry taller than the entire viewport: mounted whole without truncation and acknowledged without stalling.
        var hugeTranslation = string.Join(" ", Enumerable.Range(1, 45).Select(n => $"Segment {n}: gather at the north entrance and keep the line clear."));
        var hugeEntry = new TranscriptEntry(21, 2, Direction.Outgoing, "とても長い発話のテスト", hugeTranslation, null, null);
        var hugePage = RunAtSize(
            width,
            height,
            [
                .. rig.Sent.Select(Deliver),
                Deliver(WindowMessages.Entry(hugeEntry)),
                NoHorizontalOverflow(),
            ]);
        Assert.Equal(hugeTranslation, hugePage.TextOf("entry-21-translated"));
        var ackIndex = hugePage.AcknowledgmentIndex(21, 2);
        Assert.Contains("Segment 1:", hugePage.ShownWhenPosted[ackIndex], StringComparison.Ordinal);
        Assert.Contains("Segment 45:", hugePage.ShownWhenPosted[ackIndex], StringComparison.Ordinal);
    }

    [Fact]
    public void Second_headphone_test_with_populated_history_stays_reachable_and_cancellable_on_session_and_dock()
    {
        using var rig = new AppRig { AcknowledgeEachEntry = true };
        rig.MakeEverythingPresent();
        var headphones = rig.MakeHeadphonesPresent();
        rig.PageLoaded();

        // Populate transcript with a voiced utterance, then switch back to off.
        Assert.True((bool)rig.PageAsks("translating", id: 1)["accepted"]!);
        rig.Hold();
        rig.Steps.EndRecognize("最初の発話");
        rig.Steps.EndTranslate("First utterance");
        rig.Steps.EndSynthesize();
        rig.Advance(TimeSpan.FromSeconds(1));
        Assert.True((bool)rig.PageAsks("off", id: 2)["accepted"]!);

        // In off with populated transcript, the head's "Test in headphones" switch is visible and operable (G29).
        var offWithHistory = RunAtSize(
            800,
            560,
            [
                .. rig.Sent.Select(Deliver),
                NoHorizontalOverflow(),
                WithinViewport("headphone-test-switch"),
                Click("headphone-test-switch"),
            ]);
        Assert.True(offWithHistory.IsShown("headphone-test-switch"));
        RunInFrame(384, 384, [.. rig.Sent.Select(Deliver), RevealNearest("headphone-test-switch"),
            ControlsFit("#session-pane-actions", "#headphone-test-switch")]);
        Assert.True(offWithHistory.IsHidden("transcript-empty"));
        var startIntent = Assert.Single(Intents(offWithHistory));
        Assert.Equal("start-headphone-test", (string?)startIntent["name"]);
        startIntent["id"] = 3;
        rig.PageSays(startIntent.ToJsonString());

        // Idle, the second test holds nothing a cancel could stop (G12); a test hold being captured can be cancelled, and
        // its prompt and #cancel are reachable on Session AND in #live-transcript-dock on Profiles.
        Assert.True(Run([.. rig.Sent.Select(Deliver)]).IsDisabled("cancel"));
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(200));
        var onSession = RunAtSize(
            800,
            560,
            [
                .. rig.Sent.Select(Deliver),
                NoHorizontalOverflow(),
                WithinViewport("headphone-test-status"),
                WithinViewport("cancel"),
            ]);
        Assert.False(onSession.IsShown("start-headphone-test"));
        Assert.True(onSession.IsShown("headphone-test-status"));
        Assert.False(onSession.IsDisabled("cancel"));
        RunInFrame(384, 310, [.. rig.Sent.Select(Deliver), RevealNearest("cancel"),
            ControlsFit(".side-card.out", "#cancel")]);

        var onProfilesDock = RunAtSize(
            800,
            560,
            [
                .. rig.Sent.Select(Deliver),
                Click("nav-profiles"),
                NoHorizontalOverflow(),
                WithinViewport("headphone-test-status"),
                WithinViewport("cancel"),
                Click("cancel"),
            ]);
        Assert.False(onProfilesDock.IsHidden("live-transcript-dock"));
        Assert.True(onProfilesDock.IsHidden("incoming-summary"));
        var cancelIntent = Assert.Single(Intents(onProfilesDock));
        Assert.Equal("cancel", (string?)cancelIntent["name"]);
        cancelIntent["id"] = 4;
        rig.PageSays(cancelIntent.ToJsonString());
        // A cancel leaves the test on (G12); losing the headphones ends it (G29).
        Assert.True((bool)rig.View["headphoneTest"]!["active"]!);
        Assert.False((bool)rig.View["outgoing"]!["cancelCanAct"]!);
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();

        headphones.Remove();
        rig.Settle();
        Assert.False((bool)rig.View["headphoneTest"]!["active"]!);
        var missingOutput = Run([.. rig.Sent.Select(Deliver)]);
        Assert.True(missingOutput.IsHidden("transcript-empty"));
        Assert.False(missingOutput.IsShown("start-headphone-test"));
    }

    [Fact]
    public void Mid_call_quick_controls_sync_with_settings_on_accept_and_roll_back_on_refused_save()
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();

        // 1. Accepted saves through each Session quick control synchronize with Settings.
        var acceptedRun = RunAtSize(
            1280,
            800,
            [
                .. app.Sent.Select(Deliver),
                Click("session-capture-open-mic"),
                ChangeValue("session-original-volume", "40"),
                ChangeValue("session-monitor-volume", "50"),
                ChangeValue("session-outgoing-voice-volume", "60"),
            ]);
        var posted = Intents(acceptedRun);
        Assert.Equal(
            ["set-outgoing-capture-style", "set-outgoing-original-volume", "set-monitor-volume", "set-outgoing-voice-volume"],
            posted.Select(i => (string)i["name"]!));
        var nextId = 10;
        foreach (var intent in posted)
        {
            intent["id"] = nextId++;
            app.PageSays(intent.ToJsonString());
        }

        Assert.Equal(OutgoingCaptureStyle.OpenMic, app.Settings.Current.OutgoingCaptureStyle);
        Assert.Equal(0.4, app.Settings.Current.OutgoingOriginalVolume);
        Assert.Equal(0.5, app.Settings.Current.MonitorVolume);
        Assert.Equal(0.6, app.Settings.Current.OutgoingVoiceVolume);

        var syncedSession = RunAtSize(1280, 800, [.. app.Sent.Select(Deliver)]);
        Assert.Equal("40", syncedSession.FieldValues["session-original-volume"]);
        Assert.Equal("40%", syncedSession.TextOf("session-original-volume-value"));
        Assert.Equal("50", syncedSession.FieldValues["session-monitor-volume"]);
        Assert.Equal("50%", syncedSession.TextOf("session-monitor-volume-value"));
        Assert.Equal("60", syncedSession.FieldValues["session-outgoing-voice-volume"]);
        Assert.Contains("id=\"session-capture-open-mic\" data-session-capture-style=\"open-mic\" aria-pressed=\"true\"", syncedSession.Dom, StringComparison.Ordinal);

        var syncedSettings = RunAtSize(1280, 800, [.. app.Sent.Select(Deliver), Click("nav-outgoing")]);
        Assert.Equal("open-mic", OutgoingControlsPage.SelectedCaptureStyle(syncedSettings));
        Assert.Equal("40", syncedSettings.FieldValues["outgoing-original-volume"]);
        Assert.Equal("50", syncedSettings.FieldValues["monitor-volume"]);
        Assert.Equal("60", syncedSettings.FieldValues["outgoing-voice-volume"]);

        // 2. Refused saves (settings.json replacement denied) keep confirmed values on Session and Settings and show #save-feedback.
        var beforeRefusal = app.Sent.Count;
        PageRun refusedAttempt;
        using (app.DenyCreatingSettingsFiles())
        {
            refusedAttempt = RunAtSize(
                1280,
                800,
                [
                    .. app.Sent.Select(Deliver),
                    Click("session-capture-push-to-talk"),
                    ChangeValue("session-original-volume", "85"),
                    ChangeValue("session-monitor-volume", "90"),
                    ChangeValue("session-outgoing-voice-volume", "95"),
                ]);
            // Immediately after interaction (before any reply), Session still displays confirmed values (no optimistic drift).
            Assert.Equal("40", refusedAttempt.FieldValues["session-original-volume"]);
            Assert.Equal("50", refusedAttempt.FieldValues["session-monitor-volume"]);
            Assert.Equal("60", refusedAttempt.FieldValues["session-outgoing-voice-volume"]);

            foreach (var intent in Intents(refusedAttempt))
            {
                intent["id"] = nextId++;
                app.PageSays(intent.ToJsonString());
            }
        }

        var afterRefusal = RunAtSize(
            1280,
            800,
            [
                .. app.Sent.Take(beforeRefusal).Select(Deliver),
                .. app.Sent.Skip(beforeRefusal).Select(Deliver),
            ]);
        Assert.Equal("40", afterRefusal.FieldValues["session-original-volume"]);
        Assert.Equal("40%", afterRefusal.TextOf("session-original-volume-value"));
        Assert.Equal("50", afterRefusal.FieldValues["session-monitor-volume"]);
        Assert.Equal("50%", afterRefusal.TextOf("session-monitor-volume-value"));
        Assert.Equal("60", afterRefusal.FieldValues["session-outgoing-voice-volume"]);
        Assert.Equal("60%", afterRefusal.TextOf("session-outgoing-voice-volume-value"));
        Assert.Contains("id=\"session-capture-open-mic\" data-session-capture-style=\"open-mic\" aria-pressed=\"true\"", afterRefusal.Dom, StringComparison.Ordinal);
        Assert.False(afterRefusal.IsHidden("save-feedback"));
        Assert.Contains("could not be saved", afterRefusal.TextOf("save-feedback"), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(ThemeChoice.Dark)]
    [InlineData(ThemeChoice.Light)]
    public void Multiple_simultaneous_refusal_banners_fit_without_overflow_at_800x560(ThemeChoice theme)
    {
        using var rig = new AppRig(withCable: false);
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.PageLoaded();

        Assert.False((bool)rig.PageAsks("translating", id: 1)["accepted"]!);
        Assert.False((bool)rig.PageAsksIncoming("on", id: 2)["accepted"]!);
        rig.PageSays("""{"type":"intent","id":3,"name":"start-headphone-test","arguments":{}}""");
        rig.Settle();

        var page = RunAtSize(
            800,
            560,
            [
                .. rig.Sent.Select(Deliver),
                NoHorizontalOverflow(),
                ControlsFit(".status", ".seg, .chip"),
                ControlsFit(".pane-head", ".btn"),
                WithinViewport("setbacks"),
                RevealNearest("setup-profile"),
                ControlsFit("#transcript-empty", "#setup-profile"),
                RevealNearest("setup-virtual-microphone"),
                ControlsFit("#transcript-empty", "#setup-virtual-microphone"),
            ]);
        Assert.False(page.IsHidden("refusal"));
        Assert.False(page.IsHidden("incoming-refusal"));
        // Listening lacks only what Incoming's refusal names: "a cause that Incoming and Listening share is said once".
        Assert.True(page.IsHidden("listening-missing"));
        Assert.False(page.IsHidden("headphone-test-refusal"));
        Assert.False(page.IsShown("start-headphone-test"));
    }

    [Fact]
    public void Empty_prompt_fractional_volumes_and_long_hotkey_chords_stay_accurate_without_overflow()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.004).IsSaved);
        Assert.True(rig.Settings.SetMonitorVolume(0.004).IsSaved);
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsks("translating", id: 1)["accepted"]!);

        var longHotkeys = """
            {"type":"hotkeys","rows":[
              {"hotkey":"push-to-talk","label":"Push-to-talk","words":"F8","clearable":false},
              {"hotkey":"pass-through","label":"Pass-through","words":"Ctrl + Alt + Shift + Win + Num Enter","clearable":false},
              {"hotkey":"off","label":"Off","words":"Ctrl + Alt + Shift + Win + Key 47 (extended)","clearable":true},
              {"hotkey":"cancel","label":"Cancel","words":"Ctrl + Alt + Shift + Win + F10","clearable":true},
              {"hotkey":"incoming","label":"Incoming","words":"Ctrl + Alt + Shift + Win + F6","clearable":true}
            ],"waiting":null,"feedback":null,"modeSoundsSilenced":false}
            """;

        var page = RunAtSize(
            800,
            560,
            [
                .. rig.Sent.Select(Deliver),
                Deliver(longHotkeys),
                NoHorizontalOverflow(),
            ]);

        // While already translating, the empty prompt never directs the user to press pass-through (G11).
        Assert.True(page.IsShown("transcript-empty-hint"));
        Assert.DoesNotContain("to start translating", page.TextOf("transcript-empty-hint"), StringComparison.OrdinalIgnoreCase);
        // Fractional nonzero volumes never display as Silent or Off (G26, G28).
        Assert.Equal("0.4%", page.TextOf("session-original-volume-value"));
        Assert.Equal("0.4%", page.TextOf("session-monitor-volume-value"));
    }

    private static List<JsonObject> Intents(PageRun page) =>
        [.. page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == WindowMessages.IntentType)];
}
