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
/// Status-header Incoming switch across views, Session Incoming summary, missing-prerequisite banners, Incoming view
/// running-program chooser and settings, G12 Cancel isolation, and G14/R2 absence of call-app volume controls.
/// </summary>
public sealed class IncomingPageTests
{
    private const string NavIncoming = "nav-incoming";
    private const string NavAudio = "nav-audio-devices";
    private const string CallAppSelect = "call-app-choice";
    private const string Pause = "incoming-pause";
    private const string Maximum = "incoming-maximum";
    private const string Voice = "incoming-voice-volume";
    private const string LagLimit = "incoming-lag-limit";
    private const int Rate = CapturedBlock.SampleRate;

    private static readonly AudioFormat Mono16k = new(Rate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private static readonly CallAppChoice WeChat = new(@"C:\Apps\WeChat\WeChat.exe", "WeChat", "Tencent");

    private static List<JsonObject> Intents(PageRun page) =>
        [.. page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == "intent")];

    private static JsonObject Answer(AppRig app, long id) =>
        app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == WindowMessages.AnswerType && (long)message["id"]! == id);

    private static JsonObject LatestSaveFeedback(AppRig app) =>
        app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == WindowMessages.SaveFeedbackType);

    private static int SendIntents(AppRig app, PageRun page, long firstId = 1)
    {
        var id = firstId;
        foreach (var intent in Intents(page))
        {
            intent["id"] = id++;
            app.PageSays(intent.ToJsonString());
        }

        return (int)(id - firstId);
    }

    private static (string Lack, string Says, string Remedy) RefusedFor(Action<AppRig> setup)
    {
        using var app = new AppRig();
        setup(app);
        app.PageLoaded();

        app.PageAsksIncoming("on", id: 1);
        var setback = app.View["incoming"]!["setback"]!.AsObject();
        var item = Assert.Single(setback["items"]!.AsArray())!.AsObject();
        return ((string)item["lack"]!, (string)item["says"]!, (string)item["remedy"]!);
    }

    private static StandInProcess PrepareIncoming(
        AppRig app,
        bool addCallApp = true,
        bool chooseCallApp = true,
        bool headphones = true,
        bool profile = true,
        bool engineReady = true)
    {
        var process = addCallApp
            ? app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k)
            : null!;
        if (chooseCallApp)
        {
            Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        }

        if (headphones)
        {
            app.MakeHeadphonesPresent();
        }

        if (profile)
        {
            var created = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "We are playing Apex Legends.");
            Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        }

        app.Local.SetReady(engineReady);
        app.Settle();
        return process;
    }

    [Fact]
    public void Header_incoming_switch_works_across_views_and_each_lack_has_its_own_words_and_remedy()
    {
        var said = new List<(string Lack, string Says, string Remedy)>
        {
            RefusedFor(app => PrepareIncoming(app, chooseCallApp: false)),
            RefusedFor(app => PrepareIncoming(app, addCallApp: false, chooseCallApp: true)),
            RefusedFor(app =>
            {
                PrepareIncoming(app, addCallApp: false, chooseCallApp: false);
                var launcher = new CallAppChoice(@"C:\Apps\Launcher\Launcher.exe", "Launcher", "Test");
                app.Edge.AddProcess(10, 0, 100, launcher.Path, launcher.ProductName, launcher.CompanyName, format: Mono16k);
                app.Edge.SetSelfProcess(app.Edge.CurrentProcessId, 10, 150);
                Assert.True(app.Settings.ChooseCallApp(launcher).IsSaved);
                app.Settle();
            }),
            RefusedFor(app =>
            {
                var process = PrepareIncoming(app);
                process.RefusesToOpen = true;
            }),
            RefusedFor(app => PrepareIncoming(app, headphones: false)),
            RefusedFor(app => PrepareIncoming(app, profile: false)),
            RefusedFor(app => PrepareIncoming(app, engineReady: false)),
            RefusedFor(app =>
            {
                PrepareIncoming(app);
                app.Local.SetLanguages(Language.English, Language.MandarinChinese);
            }),
        };

        Assert.Equal(
            [
                "call-app-not-chosen",
                "call-app-not-running",
                "call-app-started-translation-portal",
                "call-app-capture-failed",
                "headphones",
                "profile",
                "engine-not-ready",
                "engine-language",
            ],
            said.Select(item => item.Lack));
        Assert.Equal(said.Count, said.Select(item => item.Says).Distinct().Count());
        Assert.Equal(said.Count, said.Select(item => item.Remedy).Distinct().Count());
        Assert.Equal("No call app is chosen.", said[0].Says);
        Assert.Contains("Discord", said[1].Says, StringComparison.Ordinal);
        Assert.Contains("not running", said[1].Says, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("started TranslationPortal", said[2].Says, StringComparison.Ordinal);
        Assert.Contains("outside", said[2].Remedy, StringComparison.OrdinalIgnoreCase);

        // Verify the status-header Incoming switch is visible on every view and toggles Incoming on and off.
        using var app = new AppRig();
        var discord = PrepareIncoming(app);
        app.PageLoaded();

        var initial = Run([.. app.Sent.Select(Deliver)]);
        Assert.Equal(["off"], initial.IncomingModesPressed());
        Assert.True(initial.IsShown("incoming-on"));
        Assert.Equal("Discord", initial.TextOf("incoming-summary-call-app-name"));
        Assert.Contains("unchanged", initial.TextOf("incoming-summary-status"), StringComparison.OrdinalIgnoreCase);

        // Turn Incoming on from a non-Session view (Profiles).
        var fromProfiles = Run([.. app.Sent.Select(Deliver), Click("nav-profiles"), Click("incoming-on")]);
        Assert.True(fromProfiles.IsShown("incoming-on"));
        var onIntent = Assert.Single(Intents(fromProfiles));
        Assert.Equal("incoming-mode", (string?)onIntent["name"]);
        Assert.Equal("on", (string?)onIntent["arguments"]!["mode"]);
        app.PageSays(onIntent.ToJsonString());
        Assert.True((bool)app.View["incoming"]!["on"]!);

        // Shown as On on Hotkeys & sounds and Incoming views too.
        var onHotkeys = Run([.. app.Sent.Select(Deliver), Click("nav-hotkeys")]);
        Assert.Equal(["on"], onHotkeys.IncomingModesPressed());
        Assert.True(onHotkeys.IsShown("incoming-off"));

        // Mid-run loss turns Incoming off and renders the turned-off banner.
        app.Edge.RemoveProcess(discord);
        app.Settle();
        Assert.False((bool)app.View["incoming"]!["on"]!);
        var turnedOff = Run([.. app.Sent.Select(Deliver)]);
        Assert.False(turnedOff.IsHidden("incoming-refusal"));
        Assert.Equal("Incoming turned off · call app sound plays unchanged", turnedOff.TextOf("incoming-refusal-title"));
        Assert.Contains("Discord is not running.", turnedOff.TextOf("incoming-refusal-items"), StringComparison.Ordinal);
    }

    [Fact]
    public void Audio_call_app_chooser_validates_running_programs_keeps_absent_and_parent_choices_and_surfaces_relocation_save_failure()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
            var wechat = app.Edge.AddProcess(101, 0, 201, WeChat.Path, WeChat.ProductName, WeChat.CompanyName, format: Mono16k);
            app.Settle();
            app.PageLoaded();

            var choose = Run([.. app.Sent.Select(Deliver), Click(NavAudio), ChooseOption(CallAppSelect, Discord.Path)]);
            Assert.Equal(1, SendIntents(app, choose, firstId: 1));
            Assert.True((bool)Answer(app, 1)["accepted"]!);
            Assert.Equal(Discord, app.Settings.Current.CallApp);

            var chosenPage = Run([.. app.Sent.Select(Deliver), Click(NavAudio)]);
            Assert.Equal(Discord.Path, chosenPage.SelectedValues[CallAppSelect]);
            Assert.Equal("Running", chosenPage.TextOf("call-app-status"));

            // Stale exited selection (removed without notifying Audio) is refused against a fresh process snapshot.
            app.Edge.RemoveProcess(wechat, notify: false);
            app.PageSays(new JsonObject
            {
                ["type"] = WindowMessages.IntentType,
                ["id"] = 2,
                ["name"] = "choose-call-app",
                ["arguments"] = new JsonObject { ["path"] = WeChat.Path },
            }.ToJsonString());
            var stale = Answer(app, 2);
            Assert.False((bool)stale["accepted"]!);
            Assert.Contains("no longer running", (string?)stale["reason"], StringComparison.OrdinalIgnoreCase);
            Assert.Equal(Discord, app.Settings.Current.CallApp);

            // Exit Discord: chosen call app stays shown and named Not running, including in the header.
            app.Edge.RemoveProcess(discord);
            app.Settle();
            var absentPage = Run([.. app.Sent.Select(Deliver), Click(NavAudio)]);
            Assert.Contains("Discord", absentPage.TextOf(CallAppSelect), StringComparison.Ordinal);
            Assert.Contains("Not running", absentPage.TextOf("call-app-status"), StringComparison.Ordinal);
            // Incoming's status box leads with what Incoming lacks, its call app named under it.
            Assert.Equal("Call app not running", absentPage.TextOf("incoming-summary-activity"));
            Assert.Equal("Discord", absentPage.TextOf("incoming-summary-call-app-name"));
            Assert.Contains("not running", absentPage.TextOf("incoming-now"), StringComparison.OrdinalIgnoreCase);
        }

        // Restart without the call app running: saved call app stays chosen and named missing (G21, G31).
        using (var restarted = new AppRig(storage: storage))
        {
            restarted.PageLoaded();
            var page = Run([.. restarted.Sent.Select(Deliver), Click(NavAudio)]);
            Assert.Contains("Discord", page.TextOf(CallAppSelect), StringComparison.Ordinal);
            Assert.Contains("Not running", page.TextOf("call-app-status"), StringComparison.Ordinal);

            // A running program at the same path with different product metadata stays independently selectable (P2).
            restarted.Edge.AddProcess(105, 0, 205, Discord.Path, "Discord Canary", "Discord Inc.", format: Mono16k);
            restarted.Settle();
            var updatedPage = Run([.. restarted.Sent.Select(Deliver), Click(NavAudio), ChooseOption(CallAppSelect, Discord.Path)]);
            Assert.Equal(1, SendIntents(restarted, updatedPage, firstId: 1));
            Assert.True((bool)Answer(restarted, 1)["accepted"]!);
            Assert.Equal("Discord Canary", restarted.Settings.Current.CallApp?.ProductName);
        }

        // Call app that started TranslationPortal stays chosen and is named with its distinct remedy.
        using (var parentApp = new AppRig())
        {
            var launcher = new CallAppChoice(@"C:\Apps\Launcher\Launcher.exe", "Launcher", "Test");
            parentApp.Edge.AddProcess(10, 0, 100, launcher.Path, launcher.ProductName, launcher.CompanyName, format: Mono16k);
            parentApp.Edge.SetSelfProcess(parentApp.Edge.CurrentProcessId, 10, 150);
            Assert.True(parentApp.Settings.ChooseCallApp(launcher).IsSaved);
            parentApp.Settle();
            parentApp.PageLoaded();

            var page = Run([.. parentApp.Sent.Select(Deliver), Click(NavAudio)]);
            Assert.Contains("Launcher", page.TextOf(CallAppSelect), StringComparison.Ordinal);
            Assert.Contains("Started TranslationPortal", page.TextOf("call-app-status"), StringComparison.Ordinal);
            Assert.Contains("outside", page.TextOf("call-app-status"), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Locked_relocation_save_failure_surfaces_in_save_feedback_replays_on_reload_and_clears_on_next_call_app_save()
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.Settle();
        app.PageLoaded();

        // No prior save refusal exists before the locked relocation occurs.
        Assert.DoesNotContain(app.Sent, text => text.Contains($"\"{WindowMessages.SaveFeedbackType}\"", StringComparison.Ordinal));

        var movedPath = @"C:\Apps\Discord\app-2.0\Discord.exe";
        using (app.DenyCreatingSettingsFiles())
        {
            var moved = app.Edge.AddProcess(102, 0, 202, movedPath, Discord.ProductName, Discord.CompanyName, format: Mono16k);
            app.WaitForView(view => view["incoming"]!["callApp"]!["relocationSaveFailure"] is not null);
            var feedback = LatestSaveFeedback(app);
            Assert.False((bool)feedback["accepted"]!);
            Assert.Contains("could not be saved", (string?)feedback["text"], StringComparison.OrdinalIgnoreCase);

            var failedPage = Run([.. app.Sent.Select(Deliver)]);
            Assert.False(failedPage.IsHidden("save-feedback"));
            Assert.Contains("could not be saved", failedPage.TextOf("save-feedback"), StringComparison.OrdinalIgnoreCase);

            // Reloading the page replays the relocation save failure.
            var beforeReload = app.Sent.Count;
            app.PageLoaded();
            var reloadedFeedback = app.Sent.Skip(beforeReload).Select(text => JsonNode.Parse(text)!.AsObject())
                .Last(message => (string?)message["type"] == WindowMessages.SaveFeedbackType);
            Assert.False((bool)reloadedFeedback["accepted"]!);
            Assert.Contains("could not be saved", (string?)reloadedFeedback["text"], StringComparison.OrdinalIgnoreCase);
            var first = Assert.Single(feedback["refusalOccurrences"]!.AsArray())!.GetValue<string>();
            Assert.Equal(first, Assert.Single(reloadedFeedback["refusalOccurrences"]!.AsArray())!.GetValue<string>());

            app.Edge.RemoveProcess(moved);
            app.Settle();
            app.Edge.AddProcess(103, 0, 203, movedPath, Discord.ProductName, Discord.CompanyName, format: Mono16k);
            app.WaitForView(_ => LatestSaveFeedback(app)["refusalOccurrences"]![0]!.GetValue<string>() != first);
        }

        // Once unlocked, choosing the relocated running program succeeds and clears relocation failure.
        app.PageSays(new JsonObject
        {
            ["type"] = WindowMessages.IntentType,
            ["id"] = 1,
            ["name"] = "choose-call-app",
            ["arguments"] = new JsonObject { ["path"] = movedPath },
        }.ToJsonString());
        Assert.True((bool)Answer(app, 1)["accepted"]!);
        Assert.Equal(movedPath, app.Settings.Current.CallApp?.Path);
        Assert.True((bool)LatestSaveFeedback(app)["accepted"]!);
    }

    [Fact]
    public void Incoming_settings_save_and_read_back_refuse_silent_volume_and_offer_no_call_app_volume_control()
    {
        using var storage = new ScratchFolder();
        using (var app = new AppRig(storage: storage))
        {
            app.PageLoaded();
            var defaults = Run([.. app.Sent.Select(Deliver), Click(NavIncoming)]);
            Assert.Equal("0.8", defaults.FieldValues[Pause]);
            Assert.Equal("15", defaults.FieldValues[Maximum]);
            Assert.Equal("100", defaults.FieldValues[Voice]);
            Assert.Equal("none", defaults.SelectedValues[LagLimit]);

            // G14 and R2: no control for the call app's own sound, and the view states it plays unchanged.
            Assert.Contains("call app's own sound always plays unchanged", defaults.TextOf("call-app-unchanged-note"), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("own sound", defaults.Dom.Replace(defaults.TextOf("call-app-unchanged-note"), "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("incoming-original-volume", defaults.Dom, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("call-app-volume", defaults.Dom, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(
                [Maximum, Pause, Voice],
                defaults.FieldValues.Keys.Where(id => id.StartsWith("incoming-", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray());

            var edit = Run([.. app.Sent.Select(Deliver), Click(NavIncoming),
                ChangeValue(Pause, "0.25"), ChangeValue(Maximum, "4.5"), ChangeValue(Voice, "65"), ChooseOption(LagLimit, "2000")]);
            Assert.Equal(4, SendIntents(app, edit, firstId: 1));
            var saved = app.Settings.Current;
            Assert.Equal((250, 4500, 0.65, 2000),
                (saved.IncomingPauseMilliseconds, saved.IncomingMaximumMilliseconds, saved.IncomingVoiceVolume, saved.IncomingLagLimitMilliseconds));

            // Silent incoming voice volume (0%) is refused while focused and reverts on blur (G13).
            var silentFocused = Run([.. app.Sent.Select(Deliver), Click(NavIncoming), FocusId(Voice), TypeIn(Voice, "0"), CommitValue(Voice, enter: true)]);
            Assert.Empty(Intents(silentFocused));
            Assert.True(silentFocused.IsShown(Voice + "-error"));
            Assert.True(silentFocused.IsHidden("save-feedback"));
            var silentBlurred = Run([.. app.Sent.Select(Deliver), Click(NavIncoming), ChangeValue(Voice, "0")]);
            Assert.Empty(Intents(silentBlurred));
            Assert.Equal("65", silentBlurred.FieldValues[Voice]);
            Assert.True(silentBlurred.IsHidden(Voice + "-error"));
            app.PageSays("""{"type":"intent","id":10,"name":"set-incoming-voice-volume","arguments":{"value":"0"}}""");
            Assert.False((bool)Answer(app, 10)["accepted"]!);
            Assert.Equal(0.65, app.Settings.Current.IncomingVoiceVolume);

            // Minimum window size fit check.
            string[] ids = [Pause, Maximum, Voice, LagLimit];
            var compact = RunAtSize(800, 560, [.. app.Sent.Select(Deliver), Click(NavIncoming),
                .. ids.SelectMany(id => new[] { Reveal(id), WithinViewport(id) })]);
            Assert.Equal("0.25", compact.FieldValues[Pause]);
            Assert.Equal("4.5", compact.FieldValues[Maximum]);
            Assert.Equal("65", compact.FieldValues[Voice]);
            Assert.Equal("2000", compact.SelectedValues[LagLimit]);
        }

        // Persisted across restart (G23).
        using var restarted = new AppRig(storage: storage);
        restarted.PageLoaded();
        Assert.False((bool)restarted.View["incoming"]!["on"]!);
        var afterRestart = Run([.. restarted.Sent.Select(Deliver), Click(NavIncoming)]);
        Assert.Equal("0.25", afterRestart.FieldValues[Pause]);
        Assert.Equal("4.5", afterRestart.FieldValues[Maximum]);
        Assert.Equal("65", afterRestart.FieldValues[Voice]);
        Assert.Equal("2000", afterRestart.SelectedValues[LagLimit]);
    }

    [Fact]
    public void Session_cancel_button_stays_disabled_while_outgoing_is_off_and_incoming_is_on_and_voicing()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        var discord = PrepareIncoming(app);
        Assert.True(app.Settings.SetIncomingPauseMilliseconds(200).IsSaved);
        app.PageLoaded();

        Assert.True((bool)app.PageAsksIncoming("on", id: 1)["accepted"]!);
        Assert.True((bool)app.View["incoming"]!["on"]!);
        Assert.Equal("off", app.Mode);

        discord.LoopbackEndpoint!.Feed([.. SpeechSamples.Vowels(Rate / 2), .. new float[Rate]]);
        app.Advance(TimeSpan.FromMilliseconds(1500));
        app.Steps.EndRecognize("Hello there");
        app.Steps.EndTranslate("こんにちは");
        app.Steps.EndSynthesize(ScriptedSteps.ShortClip with { Samples = Signals.Constant(0.3f, TimeSpan.FromSeconds(1), 24_000) });
        app.Advance(TimeSpan.FromMilliseconds(100));

        // Incoming is actively voicing in headphones; Outgoing is off and no test is active.
        Assert.NotNull(app.Entry(1)["delayMilliseconds"]);
        Assert.Null(app.Entry(1)["outcome"]);

        var page = Run([.. app.Sent.Select(Deliver)]);
        Assert.True(page.IsDisabled("cancel"));
    }
}
