using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.OperatedPageSession;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Operated headless Edge checks for pending outgoing Translating switches: while engine preparation runs, the prior
/// mode stays selected with zero new cues, "starting" shows across the header, Session Outgoing status, Start button,
/// and empty-transcript hint, Pass-through keeps its live own-voice disclosure visible, cancellation or G21 loss
/// restores the prior mode, and prepare() completion (including failure while G21 prerequisites hold) commits
/// Translating (G5, G6, G17, G21, G26, G30).
/// </summary>
public sealed class PendingOutgoingPageTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private static readonly StepFailure Unreachable = new(FailureCause.ProviderUnreachable, "Could not reach the engine.");

    private static void SelectSameLanguageProfile(AppRig app)
    {
        Assert.True(app.Settings.CreateProfile("English re-voice", Language.English, Language.English, "Same language").IsSaved);
        var id = app.Settings.Current.Profiles.Single(profile => profile.Name == "English re-voice").Id;
        Assert.True(app.Settings.SelectProfile(id).IsSaved);
        app.Settle();
    }

    [Theory]
    [InlineData("off", "header", false, false, 1280, 800)]
    [InlineData("off", "f9", true, false, 800, 580)]
    [InlineData("off", "header", false, true, 1280, 800)]
    [InlineData("pass-through", "header", false, false, 1280, 800)]
    [InlineData("pass-through", "f9", true, false, 800, 580)]
    [InlineData("pass-through", "f9", false, true, 1280, 800)]
    public async Task Operating_Translating_or_F9_while_preparing_shows_starting_preserves_prior_mode_and_own_voice_and_commits_on_finish(
        string startMode, string trigger, bool sameLanguage, bool prepareFails, int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        if (sameLanguage)
        {
            SelectSameLanguageProfile(app);
        }

        if (startMode == "pass-through")
        {
            Assert.True((bool)app.PageAsks("pass-through", 900)["accepted"]!);
            app.Advance(TimeSpan.FromMilliseconds(500));
        }

        app.PageLoaded();
        app.Settle();
        var sentCursor = app.Sent.Count;
        var intentCursor = 0;
        var expectedStarting = sameLanguage ? "Starting…" : "Starting translation…";
        var priorButtonId = startMode == "pass-through" ? "outgoing-pass-through" : "outgoing-off";

        using var preparation = app.Local.HoldPreparation();
        var seen = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var cueStart = headphones.HandedToEveryStream.Length;
            if (trigger == "f9")
            {
                app.Tap(KeyboardKey.F9);
                DeliverNew(app, page, ref sentCursor);
            }
            else
            {
                page.ClickId("outgoing-translating");
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            }

            app.Advance(TimeSpan.FromMilliseconds(200));
            DeliverNew(app, page, ref sentCursor);

            // Prior mode stays selected and zero new cues play while engine preparation is pending (G5, G6, G30).
            var cuesWhilePending = Signals.NonSilent(headphones.HandedToEveryStream[cueStart..]);
            var priorPressed = page.Evaluate<string>($"document.getElementById('{priorButtonId}').getAttribute('aria-pressed')");
            var translatingPressed = page.Evaluate<string>("document.getElementById('outgoing-translating').getAttribute('aria-pressed')");
            var outgoingNow = page.TextOf("outgoing-now");
            var outgoingNowHasOwnVoiceClass = page.Evaluate<bool>("document.getElementById('outgoing-now').classList.contains('is-own-voice')");
            var speakTitle = page.TextOf("session-outgoing-speak-title");
            var speakSub = page.TextOf("capture-style-status");
            var speakSpare = page.TextOf("session-outgoing-push-to-talk");
            var speakSpareHidden = page.Evaluate<bool>("document.getElementById('session-outgoing-push-to-talk').hidden");
            var speakSpareOwnVoice = page.Evaluate<bool>("document.getElementById('session-outgoing-push-to-talk').classList.contains('is-own-voice')");
            var speakIsPass = page.Evaluate<bool>("document.getElementById('session-outgoing-speak').classList.contains('is-pass')");
            var speakFits = page.Evaluate<bool>("""
                (() => {
                  const box = document.getElementById('session-outgoing-speak');
                  const bounds = box.getBoundingClientRect();
                  const lines = ['session-outgoing-speak-title', 'capture-style-status', 'session-outgoing-push-to-talk']
                    .map(id => document.getElementById(id)).filter(el => !el.hidden);
                  return lines.every(el => el.getBoundingClientRect().bottom <= bounds.bottom + 0.5);
                })()
                """);
            var emptyHint = page.TextOf("transcript-empty-hint");
            var startCallDisabled = page.Evaluate<bool>("document.getElementById('start-call').disabled");
            var startCallLabel = page.TextOf("start-call-label");

            var intentsBeforeDup = page.Intents().Length;
            if (startMode == "off")
            {
                // Clicking disabled #start-call while pending must not send duplicate intents.
                page.ClickId("start-call");
            }

            var dupIntents = page.Intents().Length - intentsBeforeDup;

            var commitCueStart = headphones.HandedToEveryStream.Length;
            preparation.Finish(prepareFails ? Unreachable : null);
            app.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating");
            app.Advance(TimeSpan.FromMilliseconds(500));
            DeliverNew(app, page, ref sentCursor);

            var committedCue = headphones.HandedToEveryStream[commitCueStart..];
            var committedPressed = page.Evaluate<string>("document.getElementById('outgoing-translating').getAttribute('aria-pressed')");
            var priorPressedAfter = page.Evaluate<string>($"document.getElementById('{priorButtonId}').getAttribute('aria-pressed')");
            var outgoingNowAfter = page.TextOf("outgoing-now");
            var emptyHintAfter = page.TextOf("transcript-empty-hint");
            var startCallHiddenAfter = page.Evaluate<bool>("document.getElementById('start-call').hidden");

            return (
                cuesWhilePending, priorPressed, translatingPressed, outgoingNow, outgoingNowHasOwnVoiceClass,
                speakTitle, speakSub, speakSpare, speakSpareHidden, speakSpareOwnVoice, speakIsPass, speakFits,
                emptyHint, startCallDisabled, startCallLabel, dupIntents,
                committedCue, committedPressed, priorPressedAfter, outgoingNowAfter, emptyHintAfter, startCallHiddenAfter);
        });

        await preparation.Entered.WaitAsync(EventWait.Limit);
        Assert.Empty(seen.cuesWhilePending);
        Assert.Equal("true", seen.priorPressed);
        Assert.Equal("false", seen.translatingPressed);
        Assert.Contains("starting…", seen.outgoingNow, StringComparison.Ordinal);
        Assert.True(seen.speakFits);
        Assert.Contains(expectedStarting, seen.emptyHint, StringComparison.Ordinal);
        Assert.DoesNotContain("in any program to start translating", seen.emptyHint, StringComparison.Ordinal);
        Assert.Equal(0, seen.dupIntents);

        if (startMode == "pass-through")
        {
            Assert.Contains("own voice live", seen.outgoingNow, StringComparison.Ordinal);
            Assert.True(seen.outgoingNowHasOwnVoiceClass);
            Assert.True(seen.speakIsPass);
            Assert.Equal("Pass-through", seen.speakTitle);
            Assert.Equal(expectedStarting, seen.speakSub);
            Assert.False(seen.speakSpareHidden);
            Assert.True(seen.speakSpareOwnVoice);
            Assert.Equal("Call hears your own voice", seen.speakSpare);
        }
        else
        {
            Assert.Equal("· starting…", seen.outgoingNow);
            Assert.Equal(expectedStarting, seen.speakTitle);
            Assert.Equal("Off · call hears nothing", seen.speakSub);
            Assert.True(seen.startCallDisabled);
            Assert.Equal(expectedStarting, seen.startCallLabel);
        }

        // Finishing prepare() (even in failure while G21 prerequisites hold) commits Translating and plays its cue (G5, G30).
        Assert.Equal("true", seen.committedPressed);
        Assert.Equal("false", seen.priorPressedAfter);
        Assert.Equal("· call hears the translation", seen.outgoingNowAfter);
        Assert.Equal("Hold F8 and speak.", seen.emptyHintAfter);
        Assert.True(seen.startCallHiddenAfter);
        HeardCues.AssertCue(ProductSound.EnteredTranslating, seen.committedCue, tolerance: 1e-4f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Operating_start_call_from_Off_including_combined_Incoming_shows_starting_and_blocks_duplicate_clicks(bool withIncomingReady)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        if (withIncomingReady)
        {
            Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
            app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName,
                format: new AudioFormat(Rate, 1));
        }

        app.PageLoaded();
        app.Settle();
        var sentCursor = app.Sent.Count;
        var intentCursor = 0;

        using var preparation = app.Local.HoldPreparation();
        using var stillHeld = app.Local.HoldPreparation();
        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var cueStart = headphones.HandedToEveryStream.Length;
            page.ClickId("start-call");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            app.Advance(TimeSpan.FromMilliseconds(200));
            DeliverNew(app, page, ref sentCursor);

            var cuesWhilePending = Signals.NonSilent(headphones.HandedToEveryStream[cueStart..]);
            var offPressed = page.Evaluate<string>("document.getElementById('outgoing-off').getAttribute('aria-pressed')");
            var outgoingNow = page.TextOf("outgoing-now");
            var speakTitle = page.TextOf("session-outgoing-speak-title");
            var startCallDisabled = page.Evaluate<bool>("document.getElementById('start-call').disabled");
            var startCallLabel = page.TextOf("start-call-label");
            var emptyHint = page.TextOf("transcript-empty-hint");
            var incomingOffPressed = page.Evaluate<string>("document.getElementById('incoming-off').getAttribute('aria-pressed')");
            var incomingNow = page.TextOf("incoming-now");
            var incomingActivity = page.TextOf("incoming-summary-activity");

            var intentsBeforeDup = page.Intents().Length;
            page.ClickId("start-call");
            var dupIntents = page.Intents().Length - intentsBeforeDup;

            preparation.Finish();
            app.WaitForView(view => (string?)view["outgoing"]!["mode"] == "translating"
                && (!withIncomingReady || (bool)view["incoming"]!["on"]!));
            DeliverNew(app, page, ref sentCursor);

            var startCallHiddenAfter = page.Evaluate<bool>("document.getElementById('start-call').hidden");
            return (
                cuesWhilePending, offPressed, outgoingNow, speakTitle, startCallDisabled, startCallLabel,
                emptyHint, incomingOffPressed, incomingNow, incomingActivity, dupIntents, startCallHiddenAfter);
        });

        await preparation.Entered.WaitAsync(EventWait.Limit);
        Assert.Empty(seen.cuesWhilePending);
        Assert.Equal("true", seen.offPressed);
        Assert.Equal("· starting…", seen.outgoingNow);
        Assert.Equal("Starting translation…", seen.speakTitle);
        Assert.True(seen.startCallDisabled);
        Assert.Equal(withIncomingReady ? "Starting call…" : "Starting translation…", seen.startCallLabel);
        Assert.DoesNotContain("in any program to start translating", seen.emptyHint, StringComparison.Ordinal);
        Assert.Contains("Starting translation…", seen.emptyHint, StringComparison.Ordinal);
        Assert.Equal(0, seen.dupIntents);
        if (withIncomingReady)
        {
            Assert.Equal("true", seen.incomingOffPressed);
            Assert.Equal("· starting…", seen.incomingNow);
            Assert.Equal("Starting translation…", seen.incomingActivity);
        }

        Assert.True(seen.startCallHiddenAfter);
        Assert.Equal("translating", app.Mode);
        Assert.Equal(withIncomingReady, (bool)app.View["incoming"]!["on"]!);
    }

    [Theory]
    [InlineData(false, "cancel")]
    [InlineData(true, "cancel")]
    [InlineData(false, "lose-prerequisite")]
    [InlineData(true, "lose-prerequisite")]
    public async Task Cancelling_pending_Translating_or_losing_a_prerequisite_restores_prior_mode_display(
        bool startInPassThrough, string cause)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        if (startInPassThrough)
        {
            Assert.True((bool)app.PageAsks("pass-through", 900)["accepted"]!);
            app.Advance(TimeSpan.FromMilliseconds(500));
        }

        app.PageLoaded();
        app.Settle();
        var sentCursor = app.Sent.Count;
        var intentCursor = 0;
        var priorButtonId = startInPassThrough ? "outgoing-pass-through" : "outgoing-off";

        using var preparation = app.Local.HoldPreparation();
        var seen = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var cueStart = headphones.HandedToEveryStream.Length;
            page.ClickId("outgoing-translating");
            AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
            Assert.Contains("starting…", page.TextOf("outgoing-now"), StringComparison.Ordinal);

            if (cause == "cancel")
            {
                page.ClickId(priorButtonId);
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
                app.Advance(TimeSpan.FromMilliseconds(300));
                DeliverNew(app, page, ref sentCursor);
            }
            else
            {
                // Losing engine readiness refuses Translating under G21 while keeping Pass-through valid.
                app.Local.SetReady(false);
                app.WaitForView(view => !(bool)view["outgoing"]!["translatingPending"]! && view["outgoing"]!["setback"] is not null);
                app.Advance(TimeSpan.FromMilliseconds(500));
                DeliverNew(app, page, ref sentCursor);
            }

            return (
                Cues: headphones.HandedToEveryStream[cueStart..],
                PriorPressed: page.Evaluate<string>($"document.getElementById('{priorButtonId}').getAttribute('aria-pressed')"),
                OutgoingNow: page.TextOf("outgoing-now"),
                SpeakTitle: page.TextOf("session-outgoing-speak-title"),
                SpeakSub: page.TextOf("capture-style-status"),
                StartCallDisabled: page.Evaluate<bool>("document.getElementById('start-call').disabled"),
                StartCallLabel: page.TextOf("start-call-label"),
                EmptyHint: page.TextOf("transcript-empty-hint"),
                RefusalHidden: page.Evaluate<bool>("document.getElementById('refusal').hidden"));
        });

        await preparation.Entered.WaitAsync(EventWait.Limit);
        Assert.Equal("true", seen.PriorPressed);
        Assert.DoesNotContain("starting", seen.OutgoingNow, StringComparison.OrdinalIgnoreCase);

        if (cause == "cancel")
        {
            Assert.Empty(Signals.NonSilent(seen.Cues));
            Assert.True(seen.RefusalHidden);
            Assert.Contains("in any program to start translating", seen.EmptyHint, StringComparison.Ordinal);
            if (!startInPassThrough)
            {
                Assert.False(seen.StartCallDisabled);
                Assert.Equal("Start translating", seen.StartCallLabel);
                Assert.Equal("Off", seen.SpeakTitle);
                Assert.Equal("Call hears nothing", seen.SpeakSub);
            }
            else
            {
                Assert.Equal("Pass-through", seen.SpeakTitle);
                Assert.Equal("Call hears your own voice", seen.SpeakSub);
            }
        }
        else
        {
            HeardCues.AssertCue(ProductSound.Warning, seen.Cues, tolerance: 1e-4f);
            Assert.False(seen.RefusalHidden);
            Assert.Equal(startInPassThrough ? "Pass-through" : "Engine not ready", seen.SpeakTitle);
        }
    }

    [Fact]
    public async Task Pending_Translating_keeps_unused_cable_warning_unclipped_and_active_headphone_test_visible()
    {
        // 1. Pass-through with no app recording from VB-CABLE: unused-cable warning stays unclipped in Session at 800 x 580.
        using (var app = new AppRig())
        {
            app.MakeEverythingPresent();
            app.MakeHeadphonesPresent();
            app.Edge.CableRecording!.Sessions = [];
            Assert.True((bool)app.PageAsks("pass-through", 900)["accepted"]!);
            app.PageLoaded();
            app.Advance(TimeSpan.FromSeconds(1));
            var sentCursor = app.Sent.Count;
            var intentCursor = 0;

            using var preparation = app.Local.HoldPreparation();
            var unused = OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], "", page =>
            {
                page.ClickId("outgoing-translating");
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
                return (
                    OutgoingNow: page.TextOf("outgoing-now"),
                    Spare: page.TextOf("session-outgoing-push-to-talk"),
                    SpareUnclipped: page.Evaluate<bool>("(() => { const el = document.getElementById('session-outgoing-push-to-talk'); return !el.hidden && el.scrollWidth <= el.clientWidth + 0.5; })()"));
            });

            await preparation.Entered.WaitAsync(EventWait.Limit);
            Assert.Equal("· own voice live · starting…", unused.OutgoingNow);
            Assert.Contains("No app listening on", unused.Spare, StringComparison.Ordinal);
            Assert.True(unused.SpareUnclipped);
        }

        // 2. Active headphone test with pending Translating: both header and Session keep identifying the test until commit.
        using (var app = new AppRig())
        {
            app.MakeEverythingPresent();
            app.MakeHeadphonesPresent();
            app.PageLoaded();
            app.Settle();
            var sentCursor = app.Sent.Count;
            var intentCursor = 0;

            using var preparation = app.Local.HoldPreparation();
            using var stillHeld = app.Local.HoldPreparation();
            var testPending = OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
            {
                page.ClickId("start-headphone-test");
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
                page.ClickId("outgoing-translating");
                AnswerLatestIntents(app, page, ref intentCursor, ref sentCursor);
                return (
                    OutgoingNow: page.TextOf("outgoing-now"),
                    SpeakTitle: page.TextOf("session-outgoing-speak-title"),
                    SpeakSub: page.TextOf("capture-style-status"));
            });

            await preparation.Entered.WaitAsync(EventWait.Limit);
            Assert.Equal("· headphone test · starting…", testPending.OutgoingNow);
            Assert.Equal("Starting translation…", testPending.SpeakTitle);
            Assert.Equal("Headphone test · only you hear", testPending.SpeakSub);
        }
    }
}
