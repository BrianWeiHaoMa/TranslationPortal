using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Composed <see cref="AppRig"/> + headless Edge checks for outgoing-only call-context discovery, Session and
/// Translation context Listening and call-app controls, G25 first-switch standby and Gemini turn-taking grace,
/// refused-save rollback, prerequisite remedies (<c>offeredBy</c> included), local versus cloud disclosures across
/// views, and Light/Dark layout, target-size, contrast, and uncovered docked-transcript invariants (G1, G2, G3, G13,
/// G14, G16, G17, G18, G21, G23, G24, G25, G32, P2, P7, R3, R4, R8, Composition Window, State: Settings).
/// </summary>
public sealed class ConversationListeningDiscoveryPageTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly AudioFormat Mono16k = new(Rate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private static readonly CallAppChoice Meet = new(@"C:\Apps\Meet\Meet.exe", "Meet", "Meet Ltd.");

    [Fact]
    public void Outgoing_only_user_enables_Listening_from_Session_and_Translation_context_sees_standby_then_gets_Gemini_caller_turn_with_grace()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine()) { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        Assert.True(app.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        app.Settle();
        app.PageLoaded();
        app.PageSays(AppRig.EnterGeminiKey(900, "synthetic-key-only-for-tests-DISC"));
        app.PageChoosesEngine(EngineName.Gemini, 901);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var relayed = 0;

            // Initially Listening is off and no call app is chosen: Translation context states only voiced outgoing
            // speech can add new turns (while Outgoing is off).
            page.ClickId("conversation-context-open");
            Assert.Contains("nothing from a call app is captured right now", page.TextOf("context-capture-listen"), StringComparison.Ordinal);
            Assert.Contains("Only your voiced outgoing speech (spoken or typed, headphone tests excluded) can add new turns", page.TextOf("context-capture-memory"), StringComparison.Ordinal);
            Assert.Contains("own sound always reaches you unchanged", page.TextOf("context-capture-unchanged"), StringComparison.Ordinal);

            // Setting memory length to Off (0) discloses that nothing new is retained right now.
            page.ClickId("conversation-context-close");
            page.Evaluate<bool>("""
                (() => {
                  const select = document.getElementById('session-conversation-length');
                  select.value = '0';
                  select.dispatchEvent(new Event('change', { bubbles: true }));
                  return true;
                })()
                """);
            relayed = page.Relay(app, relayed);
            Assert.Equal(0, app.Settings.Current.RecentConversationLength);
            page.ClickId("conversation-context-open");
            Assert.Contains("Conversation memory is Off (0), so no new turns are kept right now.", page.TextOf("context-capture-memory"), StringComparison.Ordinal);

            // Restore memory length to 8 before enabling Listening.
            page.ClickId("conversation-context-close");
            page.Evaluate<bool>("""
                (() => {
                  const select = document.getElementById('session-conversation-length');
                  select.value = '8';
                  select.dispatchEvent(new Event('change', { bubbles: true }));
                  return true;
                })()
                """);
            relayed = page.Relay(app, relayed);
            Assert.Equal(8, app.Settings.Current.RecentConversationLength);

            // Pick a running call app directly in Translation context: choosing a call app does NOT count as G25's
            // first direction switch.
            page.ClickId("conversation-context-open");
            SelectValue(page, "context-call-app-choice", Discord.Path);
            relayed = page.Relay(app, relayed);
            Assert.Equal(Discord.Path, app.Settings.Current.CallApp?.Path);
            Assert.False((bool)app.View["incoming"]!["listeningActive"]!);
            Assert.Contains("Discord's own sound always reaches you unchanged.", page.TextOf("context-capture-unchanged"), StringComparison.Ordinal);

            // Turn Listening on directly from Translation context -> G25 first-switch standby until a direction switch commits.
            page.ClickId("context-listening");
            relayed = page.Relay(app, relayed);
            Assert.True(app.Settings.Current.Listening);
            Assert.False((bool)app.View["incoming"]!["listeningActive"]!);
            Assert.True(page.Evaluate<bool>("document.getElementById('context-listening').checked"));
            Assert.True(page.Evaluate<bool>("document.getElementById('session-listening').checked"));
            Assert.True(page.Evaluate<bool>("document.getElementById('listening').checked"));
            Assert.Contains("waits for your first direction switch this run", page.TextOf("context-capture-listen"), StringComparison.Ordinal);
            Assert.Contains("Until that first switch commits", page.TextOf("context-capture-memory"), StringComparison.Ordinal);

            // Close Translation context and toggle Listening off then back on directly from Session's Incoming card.
            page.ClickId("conversation-context-close");
            Assert.Equal("Off · listening after first switch", page.TextOf("incoming-summary-activity"));
            page.ClickId("session-listening");
            relayed = page.Relay(app, relayed);
            Assert.False(app.Settings.Current.Listening);
            Assert.Equal("Off", page.TextOf("incoming-summary-activity"));
            page.ClickId("session-listening");
            relayed = page.Relay(app, relayed);
            Assert.True(app.Settings.Current.Listening);
            Assert.Equal("Off · listening after first switch", page.TextOf("incoming-summary-activity"));
            Assert.False((bool)app.View["incoming"]!["listeningActive"]!);

            // Commit the run's first direction switch (Outgoing -> Translating): Listening activates with Incoming off.
            page.ClickId("outgoing-translating");
            relayed = page.Relay(app, relayed);
            app.WaitForView(view => (bool)view["incoming"]!["listeningActive"]!);
            page.Deliver(app.View.ToJsonString());
            Assert.False(page.Evaluate<bool>("document.getElementById('listening-indicator').hidden"));
            Assert.Equal("Listening · conversation memory", page.TextOf("incoming-summary-activity"));

            page.ClickId("conversation-context-open");
            Assert.Contains("Listening is active for Discord", page.TextOf("context-capture-listen"), StringComparison.Ordinal);
            Assert.Contains("Both sides add new turns to memory right now", page.TextOf("context-capture-memory"), StringComparison.Ordinal);
            var cloudPrivacy = page.Evaluate<string>("document.querySelector('#conversation-context .context-engine').textContent");
            Assert.Contains("microphone audio, recognized and translated text", cloudPrivacy, StringComparison.Ordinal);
            Assert.Contains("profile context and voice style", cloudPrivacy, StringComparison.Ordinal);
            Assert.Contains("caller audio is sent to Gemini for recognition while Incoming or Listening is on", cloudPrivacy, StringComparison.Ordinal);
            return relayed;
        });

        // With Gemini selected and Listening active, hold caller Recognize across outgoing Translate readiness then
        // complete it within the pre-translation grace: the caller's turn enters RecentConversation and reaches outgoing Translate.
        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        app.Advance(TimeSpan.FromMilliseconds(1500));
        var callerRecognize = ConversationCallHelper.OpenRecognize(app.Gemini, Language.English);

        app.Hold();
        var outgoingRecognize = ConversationCallHelper.OpenRecognize(app.Gemini, Language.Japanese);
        outgoingRecognize.Succeed("もう出たよ");
        app.Settle();

        // Outgoing Translate waits inside the 1,000 ms pre-translation grace for the earlier-captured caller recognition.
        Assert.Empty(ConversationCallHelper.OpenTranslates(app.Gemini));
        app.Clock.Advance(TimeSpan.FromMilliseconds(300));
        app.Settle();
        Assert.Empty(ConversationCallHelper.OpenTranslates(app.Gemini));

        // Caller recognition finishes within grace -> enters RecentConversation and releases outgoing Translate with it.
        callerRecognize.Succeed("Did your brother leave yet?");
        app.Settle();
        var translate = app.Steps.EndTranslate("He's already left.");
        Assert.Equal([new ConversationTurn(Direction.Incoming, "Did your brother leave yet?", null)], translate.Conversation);
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));

        var latestContext = app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == ConversationContextMessages.ContextType);
        Assert.Equal(["Did your brother leave yet?", "もう出たよ"],
            latestContext["items"]!.AsArray().Select(item => (string)item!["recognizedText"]!).ToArray());
    }

    [Fact]
    public void Refused_saves_exited_call_apps_remedies_detection_failure_and_retained_turns_stay_honest()
    {
        using var storage = new ScratchFolder();
        using var app = new AppRig(storage: storage, gemini: new ScriptedGeminiEngine()) { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        var meet = app.Edge.AddProcess(101, 0, 201, Meet.Path, Meet.ProductName, Meet.CompanyName, format: Mono16k);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        Assert.True(app.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        app.Settle();
        app.PageLoaded();
        var settingsPath = storage.File(SettingsStore.FileName);

        // 1. Refused set-listening saves from Session and from Translation context roll back cleanly and show feedback.
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var relayed = 0;
            using (new FileStream(settingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                page.ClickId("session-listening");
                // Before the host answers, the checkbox must already stay at its confirmed saved state (State: Settings).
                Assert.False(page.Evaluate<bool>("document.getElementById('session-listening').checked"));
                relayed = page.Relay(app, relayed);
            }

            Assert.False(app.Settings.Current.Listening);
            Assert.False(page.Evaluate<bool>("document.getElementById('session-listening').checked"));
            Assert.False(page.Evaluate<bool>("document.getElementById('listening').checked"));
            Assert.False(page.Evaluate<bool>("document.getElementById('save-feedback').hidden"));
            Assert.Contains("Not saved", page.TextOf("save-feedback"), StringComparison.Ordinal);

            // Dismiss save-feedback so the Translation context refusal proves it sends its own intent and shows a fresh refusal.
            page.Evaluate<bool>("(document.querySelector('#save-feedback .message-close').click(), true)");
            Assert.True(page.Evaluate<bool>("document.getElementById('save-feedback').hidden"));
            var intentsBeforeDialog = page.Intents().Length;

            page.ClickId("conversation-context-open");
            using (new FileStream(settingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                page.ClickId("context-listening");
                Assert.False(page.Evaluate<bool>("document.getElementById('context-listening').checked"));
                Assert.Equal(intentsBeforeDialog + 1, page.Intents().Length);
                relayed = page.Relay(app, relayed);
            }

            Assert.False(app.Settings.Current.Listening);
            Assert.False(page.Evaluate<bool>("document.getElementById('context-listening').checked"));
            Assert.False(page.Evaluate<bool>("document.getElementById('save-feedback').hidden"));
            Assert.Contains("Not saved", page.TextOf("save-feedback"), StringComparison.Ordinal);

            // 2. Picking an exited call app in Translation context rolls back to Discord and shows save-feedback once (not note).
            SelectValue(page, "context-call-app-choice", Meet.Path);
            Assert.Equal(Discord.Path, page.Evaluate<string>("document.getElementById('context-call-app-choice').value"));
            app.Edge.RemoveProcess(meet);
            app.Settle();
            relayed = page.Relay(app, relayed);
            Assert.Equal(Discord.Path, app.Settings.Current.CallApp?.Path);
            Assert.Equal(Discord.Path, page.Evaluate<string>("document.getElementById('context-call-app-choice').value"));
            Assert.Contains("no longer running", page.TextOf("save-feedback"), StringComparison.Ordinal);
            Assert.True(page.Evaluate<bool>("document.getElementById('note').hidden"));
            return relayed;
        });

        // 3. Retained caller turns survive Listening turning off, and Translation context separates current route from retained turns.
        using var retainedApp = new AppRig(gemini: new ScriptedGeminiEngine()) { AcknowledgeEachEntry = true };
        retainedApp.MakeEverythingPresent();
        retainedApp.MakeHeadphonesPresent();
        var retainedDiscord = retainedApp.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        Assert.True(retainedApp.Settings.ChooseCallApp(Discord).IsSaved);
        Assert.True(retainedApp.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        Assert.True(retainedApp.Settings.SetListening(true).IsSaved);
        retainedApp.Settle();
        retainedApp.PageLoaded();
        Assert.True((bool)retainedApp.PageAsks("pass-through", id: 910)["accepted"]!);
        retainedApp.WaitForView(view => (bool)view["incoming"]!["listeningActive"]!);
        retainedDiscord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(12_288), .. new float[8_000]]);
        retainedApp.Advance(TimeSpan.FromMilliseconds(1500));
        retainedApp.Steps.EndRecognize("Did you see the update?");
        retainedApp.Settle();

        OperateAtCssViewport(1280, 800, [.. retainedApp.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("conversation-context-open");
            Assert.Equal(["Did you see the update?"],
                page.Evaluate<string[]>("Array.from(document.querySelectorAll('#conversation-context .context-turn-text:not(.is-translated)'), e => e.textContent)"));
            Assert.True(page.Evaluate<bool>("document.getElementById('context-retained-note').hidden"));

            // While Listening is active and Outgoing is in pass-through (not translating), only Heard speech adds new turns.
            Assert.Contains("Only Heard speech from Discord adds new turns", page.TextOf("context-capture-memory"), StringComparison.Ordinal);

            // While Listening is active and Incoming is pending preparation, active Listening stays disclosed.
            var pendingIncoming = retainedApp.View.DeepClone().AsObject();
            pendingIncoming["incoming"]!["pending"] = true;
            pendingIncoming["incoming"]!["listeningActive"] = true;
            page.Deliver(pendingIncoming.ToJsonString());
            Assert.Contains("Listening is active for Discord while Incoming starts", page.TextOf("context-capture-listen"), StringComparison.Ordinal);
            Assert.Contains("Only Heard speech from Discord adds new turns", page.TextOf("context-capture-memory"), StringComparison.Ordinal);
            page.Deliver(retainedApp.View.ToJsonString());

            // Turn Listening off while the caller turn remains in memory.
            page.ClickId("context-listening");
            page.Relay(retainedApp, 0);
            Assert.False(retainedApp.Settings.Current.Listening);
            Assert.Contains("Incoming and Listening are off", page.TextOf("context-capture-listen"), StringComparison.Ordinal);
            Assert.Contains("Only your voiced outgoing speech", page.TextOf("context-capture-memory"), StringComparison.Ordinal);
            Assert.False(page.Evaluate<bool>("document.getElementById('context-retained-note').hidden"));
            Assert.Contains("Earlier caller turns already in memory stay available", page.TextOf("context-retained-note"), StringComparison.Ordinal);
            Assert.Equal(["Did you see the update?"],
                page.Evaluate<string[]>("Array.from(document.querySelectorAll('#conversation-context .context-turn-text:not(.is-translated)'), e => e.textContent)"));

            // 4. speechDetectionFailure halts caller recognition while Listening is on -> disclosed and visible across views.
            var failed = retainedApp.View.DeepClone().AsObject();
            failed["outgoing"]!["mode"] = "translating";
            failed["incoming"]!["listeningActive"] = true;
            failed["incoming"]!["settings"]!["listening"] = true;
            failed["incoming"]!["speechDetectionFailure"] = "Speech detection failed.";
            page.Deliver(failed.ToJsonString());
            Assert.Contains("speech detection stopped", page.TextOf("context-capture-listen"), StringComparison.Ordinal);
            Assert.Contains("not being recognized or added to memory", page.TextOf("context-capture-listen"), StringComparison.Ordinal);
            Assert.Contains("While caller speech detection is stopped, only your voiced outgoing speech", page.TextOf("context-capture-memory"), StringComparison.Ordinal);
            page.ClickId("conversation-context-close");
            page.ClickId("nav-general");
            Assert.True(IsVisible(page, "recent-conversation-state"));
            Assert.Contains("speech detection is stopped", page.TextOf("recent-conversation-state"), StringComparison.Ordinal);
            page.ClickId("nav-incoming");
            Assert.True(IsVisible(page, "listening-state-note"));
            Assert.Contains("speech detection stopped", page.TextOf("listening-state-note"), StringComparison.Ordinal);

            // 5. Memory length 0 while Listening is active distinguishes transcript Heard entries from empty memory.
            var memOff = retainedApp.View.DeepClone().AsObject();
            memOff["incoming"]!["listeningActive"] = true;
            memOff["incoming"]!["settings"]!["listening"] = true;
            memOff["recentConversation"]!["length"] = 0;
            memOff["recentConversation"]!["count"] = 0;
            page.Deliver(memOff.ToJsonString());
            Assert.True(IsVisible(page, "listening-state-note"));
            Assert.Contains("conversation memory is Off (0)", page.TextOf("listening-state-note"), StringComparison.Ordinal);
            Assert.Contains("Heard", page.TextOf("listening-state-note"), StringComparison.Ordinal);
            page.ClickId("nav-general");
            Assert.True(IsVisible(page, "recent-conversation-state"));
            Assert.Contains("Conversation memory is Off (0)", page.TextOf("recent-conversation-state"), StringComparison.Ordinal);
            Assert.Contains("Heard entries in the transcript", page.TextOf("recent-conversation-state"), StringComparison.Ordinal);
            page.ClickId("nav-session");
            page.ClickId("conversation-context-open");
            Assert.Contains("Conversation memory is Off (0), so no new turns are kept right now—Listening still shows Heard entries in the transcript.", page.TextOf("context-capture-memory"), StringComparison.Ordinal);
            return 0;
        });

        // 6. G25 listeningBlocked remedies inside Translation context: call-app fix opens Audio; engine-language with
        // offeredBy opens Engines and reveals Gemini.
        using var blockedApp = new AppRig(gemini: new ScriptedGeminiEngine());
        blockedApp.MakeEverythingPresent();
        blockedApp.MakeHeadphonesPresent();
        var koreanId = blockedApp.Settings.CreateProfile("Korean Call", Language.English, Language.Korean, "").ProfileId!;
        Assert.True(blockedApp.Settings.SelectProfile(koreanId).IsSaved);
        Assert.True(blockedApp.Settings.SetListening(true).IsSaved);
        blockedApp.Settle();
        blockedApp.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. blockedApp.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("conversation-context-open");
            Assert.False(page.Evaluate<bool>("document.getElementById('context-listening-blocked').hidden"));
            Assert.Contains("No call app is chosen.", page.TextOf("context-listening-blocked-items"), StringComparison.Ordinal);
            Assert.Contains("does not offer Korean", page.TextOf("context-listening-blocked-items"), StringComparison.Ordinal);

            // offeredBy = gemini routes engine-language to Engines and reveals Gemini's card.
            Assert.Equal("gemini", page.Evaluate<string>("document.querySelector('#context-listening-blocked-items button[data-fix-lack=\"engine-language\"]').dataset.offeredBy"));
            page.Evaluate<bool>("(document.querySelector('#context-listening-blocked-items button[data-fix-lack=\"engine-language\"]').click(), true)");
            Assert.True(page.Evaluate<bool>("document.getElementById('conversation-context').hidden"));
            Assert.False(page.Evaluate<bool>("document.getElementById('engines-view').hidden"));
            Assert.False(page.Evaluate<bool>("document.getElementById('gemini-engine-card').hidden"));

            // Reopen Translation context from Session and follow call-app-not-chosen to Audio.
            page.ClickId("nav-session");
            page.ClickId("conversation-context-open");
            page.Evaluate<bool>("(document.querySelector('#context-listening-blocked-items button[data-fix-lack=\"call-app-not-chosen\"]').click(), true)");
            Assert.True(page.Evaluate<bool>("document.getElementById('conversation-context').hidden"));
            Assert.False(page.Evaluate<bool>("document.getElementById('audio-devices-view').hidden"));
            return 0;
        });
    }

    [Fact]
    public void Local_and_cloud_disclosures_agree_across_Translation_context_Engines_General_and_Incoming()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.Settle();
        app.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            // Local engine: Engines card and Translation context name caller voices during Incoming/Listening and
            // conversation memory staying on this PC, plus stamped in-flight utterances.
            page.ClickId("nav-engines");
            page.ClickId("local-engine-row");
            var localAbout = page.Evaluate<string>("document.querySelector('#local-engine-card .engine-about').textContent");
            var localPrivacy = page.Evaluate<string>("document.querySelector('#local-engine-card [data-engine-row=\"privacy\"]').textContent");
            Assert.Contains("Incoming or Listening", localAbout, StringComparison.Ordinal);
            Assert.Contains("conversation memory", localAbout, StringComparison.Ordinal);
            Assert.Contains("Incoming or Listening", localPrivacy, StringComparison.Ordinal);
            Assert.Contains("conversation memory", localPrivacy, StringComparison.Ordinal);
            Assert.Contains("voice style stay on this PC", localPrivacy, StringComparison.Ordinal);

            page.ClickId("nav-session");
            page.ClickId("conversation-context-open");
            var localContextPrivacy = page.Evaluate<string>("document.querySelector('#conversation-context .context-engine').textContent");
            Assert.Contains("other callers' voices while Incoming or Listening is on", localContextPrivacy, StringComparison.Ordinal);
            Assert.Contains("remembered turns stay on this PC", localContextPrivacy, StringComparison.Ordinal);
            Assert.Contains("utterances already started finish on the engine they began with", localContextPrivacy, StringComparison.Ordinal);

            // Preparing another engine (`savedName` != `name`) names both the takeover and stamped in-flight behavior.
            var preparing = app.View.DeepClone().AsObject();
            preparing["engine"]!["savedName"] = "gemini";
            page.Deliver(preparing.ToJsonString());
            var preparingWords = page.Evaluate<string>("document.querySelector('#conversation-context .context-engine').textContent");
            Assert.Contains("Gemini takes over once its preparation ends", preparingWords, StringComparison.Ordinal);
            Assert.Contains("utterances already started finish on Local engine", preparingWords, StringComparison.Ordinal);

            // Settings → General and Settings → Incoming state guidance when Listening is off (visible on their views).
            page.ClickId("conversation-context-close");
            page.ClickId("nav-general");
            Assert.EndsWith("Default: 8.", page.TextOf("recent-conversation-hint"), StringComparison.Ordinal);
            Assert.True(IsVisible(page, "recent-conversation-state"));
            Assert.Contains("Only your voiced outgoing speech", page.TextOf("recent-conversation-state"), StringComparison.Ordinal);
            page.ClickId("nav-incoming");
            Assert.True(IsVisible(page, "incoming-timing-scope"));
            Assert.Contains("apply to Incoming and Listening", page.TextOf("incoming-timing-scope"), StringComparison.Ordinal);
            Assert.Contains("Lag limit applies to voiced Incoming translations only", page.TextOf("incoming-timing-scope"), StringComparison.Ordinal);
            Assert.True(IsVisible(page, "listening-state-note"));
            Assert.Contains("Listening is off", page.TextOf("listening-state-note"), StringComparison.Ordinal);
            return 0;
        });

        // Switch to Gemini and verify cloud disclosure in Translation context.
        app.PageSays(AppRig.EnterGeminiKey(920, "synthetic-key-only-for-tests-CLD1"));
        app.PageChoosesEngine(EngineName.Gemini, 921);
        app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("conversation-context-open");
            var cloudPrivacy = page.Evaluate<string>("document.querySelector('#conversation-context .context-engine').textContent");
            Assert.Contains("microphone audio, recognized and translated text", cloudPrivacy, StringComparison.Ordinal);
            Assert.Contains("profile context and voice style, and remembered turns are sent to Gemini", cloudPrivacy, StringComparison.Ordinal);
            Assert.Contains("caller audio is sent to Gemini for recognition while Incoming or Listening is on", cloudPrivacy, StringComparison.Ordinal);
            return 0;
        });
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void Operated_call_context_controls_pass_fit_contrast_targets_and_uncovered_dock_across_sizes_and_themes(
        int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine()) { AcknowledgeEachEntry = true };
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.Settle();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 930)["accepted"]!);
        app.Hold();
        app.Steps.EndRecognize("テスト");
        app.Steps.EndTranslate("Test");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));

        var faults = OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)],
            ControlCensus.Inspection + ContrastInspection.Script + DialogInspection, page =>
        {
            var found = new List<string>();
            var where = $"{theme} {width}x{height}";

            // Session's #session-listening switch: >= 24px target at >= 800px, no overlap, >= 3:1 knob contrast (off & on).
            var require24 = width >= 800 ? "true" : "false";
            found.AddRange(page.Evaluate<List<string>>($"checkSwitch('#session-listening', {require24})")
                .Select(fault => $"{where} session: {fault}"));

            // Open Translation context with both listeningBlocked remedies and a running call-app chooser present.
            page.ClickId("conversation-context-open");
            found.AddRange(page.Evaluate<List<string>>($"checkDialog({require24})")
                .Select(fault => $"{where} dialog: {fault}"));
            return found;
        });

        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    private static bool IsVisible(PointerSession page, string id) =>
        page.Evaluate<bool>($$"""
            (() => {
              const el = document.getElementById({{System.Text.Json.JsonSerializer.Serialize(id)}});
              return Boolean(el) && !el.hidden && el.getClientRects().length > 0 && getComputedStyle(el).visibility === 'visible';
            })()
            """);

    private static void SelectValue(PointerSession page, string selectId, string value)
    {
        page.Evaluate<bool>($$"""
            (() => {
              const select = document.getElementById({{System.Text.Json.JsonSerializer.Serialize(selectId)}});
              select.scrollIntoView({ block: 'nearest' });
              select.value = {{System.Text.Json.JsonSerializer.Serialize(value)}};
              select.dispatchEvent(new Event('change', { bubbles: true }));
              return true;
            })()
            """);
    }

    private const string DialogInspection = """
        function checkSwitch(selector, require24) {
          const faults = [];
          const input = document.querySelector(selector);
          if (!input) return ['missing ' + selector];
          input.scrollIntoView({ block: 'nearest' });
          const track = input.nextElementSibling;
          const box = track.getBoundingClientRect();
          if (require24 && (box.width < 23.5 || box.height < 23.5)) faults.push(selector + ' target ' + box.width + 'x' + box.height);
          const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
          if (!hit || (hit !== input && hit !== track && !input.parentElement.contains(hit))) faults.push(selector + ' covered by ' + hit?.id);
          const knob = tpContrast.knobs().find(item => item.key === selector);
          if (!knob) faults.push(selector + ' not measured by tpContrast.knobs()');
          else if (knob.off < 3.0 || knob.on < 3.0) faults.push(selector + ' knob contrast off=' + knob.off.toFixed(2) + ' on=' + knob.on.toFixed(2));
          return faults;
        }
        function checkDialog(require24) {
          const faults = [];
          const dialog = document.getElementById('conversation-context');
          const box = dialog.getBoundingClientRect();
          if (dialog.scrollWidth > dialog.clientWidth + 1) faults.push('dialog overflows sideways');
          const body = dialog.querySelector('.dialog-body');
          if (body.scrollWidth > body.clientWidth + 1) faults.push('dialog body overflows sideways');
          if (box.right > innerWidth + 0.5 || box.bottom > innerHeight + 0.5) faults.push('dialog leaves viewport');
          const main = document.querySelector('main');
          if (main.scrollWidth > main.clientWidth + 1) faults.push('main overflows sideways');

          // Docked transcript must remain visible, non-inert, and uncovered by the dialog (G18).
          const pane = document.getElementById('session-view');
          if (pane.parentElement.id !== 'live-transcript-dock' || pane.closest('[inert]')) faults.push('transcript not docked and interactive');
          const dockBox = pane.getBoundingClientRect();
          const overlapX = Math.min(dockBox.right, box.right) - Math.max(dockBox.left, box.left);
          const overlapY = Math.min(dockBox.bottom, box.bottom) - Math.max(dockBox.top, box.top);
          if (dockBox.height <= 0 || (overlapX > 0.5 && overlapY > 0.5)) faults.push('dialog overlaps docked transcript');

          faults.push(...checkSwitch('#context-listening', require24));

          // Check call-app select, remedy buttons, and Close button: target bounds, hit-test, and >= 4.5:1 text contrast.
          const controlsSelector = '#context-call-app-choice, #context-listening-blocked-items button, #conversation-context-close';
          for (const el of dialog.querySelectorAll(controlsSelector)) {
            el.scrollIntoView({ block: 'nearest' });
            const r = el.getBoundingClientRect();
            if (require24 && (r.width < 23.5 || r.height < 23.5)) faults.push((el.id || el.textContent) + ' target ' + r.width + 'x' + r.height);
            const hit = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2);
            if (!hit || !(hit === el || el.contains(hit))) faults.push((el.id || el.textContent) + ' hit returned ' + hit?.id);
          }
          for (const reading of tpContrast.words(controlsSelector + ', #context-capture-listen, #context-capture-memory, #context-capture-unchanged, .context-engine, #context-listening-blocked-title, #context-listening-blocked-items .says, #context-listening-blocked-items .remedy')) {
            if (reading.ratio < 4.5) faults.push(reading.key + ' text contrast ' + reading.ratio.toFixed(2));
          }
          // Check remedy button resting border stands >= 3:1 against its tinted blocked surface.
          for (const button of dialog.querySelectorAll('#context-listening-blocked-items button')) {
            const border = getComputedStyle(button).borderTopColor;
            const probe = document.createElement('span');
            probe.textContent = 'x';
            probe.style.color = border;
            button.parentElement.append(probe);
            const [reading] = tpContrast.words('#' + button.parentElement.closest('[id]').id + ' span:last-child');
            probe.remove();
            if (!reading || reading.ratio < 3.0) faults.push('remedy button edge contrast ' + (reading ? reading.ratio.toFixed(2) : 'missing'));
          }
          return faults;
        }
        """;
}
