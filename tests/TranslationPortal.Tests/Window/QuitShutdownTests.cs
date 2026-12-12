using System.Text.Json.Nodes;
using System.Windows.Forms;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeardCues;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// An explicit Quit, confirmed on the page or chosen in the tray, through the app's composition on stand-ins: once begun,
/// nothing the user starts takes effect, preparations are dropped, a headphone test and listening stop and stay stopped,
/// and only the directions that were on go off with their sounds before the window closes (G6, G12, G25, G29, G30).
/// </summary>
public sealed class QuitShutdownTests
{
    private const int Rate = CapturedBlock.SampleRate;
    private static readonly AudioFormat Mono16k = new(Rate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    public enum QuitFrom
    {
        Page,
        Tray,
    }

    [Theory]
    [InlineData(QuitFrom.Page)]
    [InlineData(QuitFrom.Tray)]
    public void Switches_keys_and_tests_handed_during_the_off_sound_change_nothing(QuitFrom from)
    {
        using var app = new AppRig();
        var (headphones, _) = Present(app);
        Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app);
        var cueStart = headphones.FramesHanded;

        Quit(app, from);
        // The pass-through hotkey and a push-to-talk press, made and broken at the keyboard edge.
        foreach (var key in new[] { KeyboardKey.F9, KeyboardKey.F8 })
        {
            app.Keyboard.Down(key);
            app.Keyboard.Up(key);
        }

        var answers = new[]
        {
            app.PageAsks("pass-through", 30),
            app.PageAsksIncoming("on", 31),
            app.PageAsks(32, Intent.StartHeadphoneTestName),
        };
        var trayAnswer = AskFromTray(app, Intent.SwitchOutgoing(OutgoingMode.Translating));
        app.Settle();

        Assert.All(answers, answer => Assert.False((bool)answer["accepted"]!));
        Assert.False(trayAnswer.Accepted);
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        Assert.False((bool)app.View["headphoneTest"]!["active"]!);
        app.Advance(TimeSpan.FromSeconds(1));
        window.WaitForClose();
        AssertCue(ProductSound.WentOff, headphones.Handed[cueStart..]);
    }

    [Theory]
    [InlineData(QuitFrom.Page)]
    [InlineData(QuitFrom.Tray)]
    public void A_running_headphone_test_stops_and_only_incoming_sounds_its_off(QuitFrom from)
    {
        using var app = new AppRig();
        var (headphones, _) = Present(app);
        Assert.True((bool)app.PageAsksIncoming("on", 10)["accepted"]!);
        Assert.True((bool)app.PageAsks(11, Intent.StartHeadphoneTestName)["accepted"]!);
        app.WaitForView(view => (bool?)view["headphoneTest"]?["awaitingHold"] == true);
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app);
        var cueStart = headphones.FramesHanded;

        Quit(app, from);
        app.Settle();

        Assert.False((bool)app.View["headphoneTest"]!["active"]!);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        app.Advance(TimeSpan.FromSeconds(1));
        window.WaitForClose();
        AssertCue(ProductSound.IncomingTurnedOff, headphones.Handed[cueStart..]);
    }

    [Theory]
    [InlineData(QuitFrom.Page)]
    [InlineData(QuitFrom.Tray)]
    public void Test_speech_playing_at_the_quit_stops_there(QuitFrom from)
    {
        using var app = new AppRig();
        Present(app);
        Assert.True((bool)app.PageAsksIncoming("on", 10)["accepted"]!);
        Assert.True((bool)app.PageAsks(11, Intent.StartHeadphoneTestName)["accepted"]!);
        app.WaitForView(view => (bool?)view["headphoneTest"]?["awaitingHold"] == true);
        app.Hold();
        app.Steps.EndRecognize("右に敵がいる");
        app.Steps.EndTranslate("An enemy on the right");
        app.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(-0.5f, TimeSpan.FromSeconds(2), 24_000), 24_000));
        app.Acknowledge(1);
        app.Advance(TimeSpan.FromMilliseconds(150));
        Assert.Null(app.Entry(1)["outcome"]);
        var window = QuitWindowActs.ShowIn(app);

        Quit(app, from);
        app.Advance(TimeSpan.FromSeconds(3));

        window.WaitForClose();
        Assert.True((bool)app.Entry(1)["isTest"]!);
        Assert.Equal("cut-short", (string?)app.Entry(1)["outcome"]);
    }

    [Theory]
    [InlineData(QuitFrom.Page)]
    [InlineData(QuitFrom.Tray)]
    public async Task A_pending_headphone_test_is_abandoned(QuitFrom from)
    {
        using var app = new AppRig();
        var (headphones, _) = Present(app);
        Assert.True((bool)app.PageAsksIncoming("on", 10)["accepted"]!);
        var testPreparation = app.Local.HoldPreparation();
        Assert.True((bool)app.PageAsks(11, Intent.StartHeadphoneTestName)["accepted"]!);
        var testAbandon = await testPreparation.Entered.WaitAsync(EventWait.Limit);
        app.Settle();
        Assert.True((bool)app.View["headphoneTest"]!["active"]!);
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app);
        var cueStart = headphones.FramesHanded;

        Quit(app, from);
        app.Settle();
        testPreparation.Finish();
        app.Settle();

        Assert.True(testAbandon.IsCancellationRequested, "The test's preparation was not abandoned.");
        Assert.False((bool)app.View["headphoneTest"]!["active"]!);
        Assert.Equal("off", app.Mode);
        app.Advance(TimeSpan.FromSeconds(1));
        window.WaitForClose();
        AssertCue(ProductSound.IncomingTurnedOff, headphones.Handed[cueStart..]);
    }

    [Theory]
    [InlineData(QuitFrom.Page)]
    [InlineData(QuitFrom.Tray)]
    public async Task A_translating_switch_still_preparing_never_takes_effect(QuitFrom from)
    {
        using var app = new AppRig();
        var (headphones, _) = Present(app);
        Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);
        var preparation = app.Local.HoldPreparation();
        Assert.True((bool)app.PageAsks("translating", 11)["accepted"]!);
        var abandon = await preparation.Entered.WaitAsync(EventWait.Limit);
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app);
        var cueStart = headphones.FramesHanded;

        Quit(app, from);
        app.Settle();
        preparation.Finish();
        app.Settle();

        Assert.True(abandon.IsCancellationRequested, "The translating switch's preparation was not abandoned.");
        Assert.Equal("off", app.Mode);
        app.Advance(TimeSpan.FromSeconds(1));
        window.WaitForClose();
        AssertCue(ProductSound.WentOff, headphones.Handed[cueStart..]);
    }

    [Theory]
    [InlineData(QuitFrom.Page)]
    [InlineData(QuitFrom.Tray)]
    public void Turning_incoming_off_does_not_start_listening_and_nothing_is_heard_afterwards(QuitFrom from)
    {
        using var app = new AppRig();
        var (_, discord) = Present(app);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        Assert.True((bool)app.PageAsksIncoming("on", 10)["accepted"]!);
        var opened = app.Edge.OpenedProcessLoopbacks.Count;
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app);

        Quit(app, from);
        app.Advance(TimeSpan.FromSeconds(1));
        window.WaitForClose();
        AssertListeningStopped(app, discord, opened);
    }

    [Theory]
    [InlineData(QuitFrom.Page)]
    [InlineData(QuitFrom.Tray)]
    public void Listening_running_beside_pass_through_stops_and_a_listening_save_does_not_restart_it(QuitFrom from)
    {
        using var app = new AppRig();
        var (headphones, discord) = Present(app);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);
        app.WaitForView(view => (bool?)view["incoming"]?["listeningActive"] == true);
        var opened = app.Edge.OpenedProcessLoopbacks.Count;
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app);
        var cueStart = headphones.FramesHanded;

        Quit(app, from);
        app.Settle();
        Assert.True(app.Settings.SetListening(false).IsSaved);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.Advance(TimeSpan.FromSeconds(1));
        window.WaitForClose();

        AssertCue(ProductSound.WentOff, headphones.Handed[cueStart..]);
        AssertListeningStopped(app, discord, opened);
    }

    [Fact]
    public void A_run_with_only_a_test_quits_from_the_tray_without_a_sound_or_unlocking_listening()
    {
        using var app = new AppRig();
        var (headphones, discord) = Present(app);
        Assert.True(app.Settings.SetListening(true).IsSaved);
        Assert.True((bool)app.PageAsks(10, Intent.StartHeadphoneTestName)["accepted"]!);
        app.WaitForView(view => (bool?)view["headphoneTest"]?["awaitingHold"] == true);
        var window = QuitWindowActs.ShowIn(app);
        var cueStart = headphones.FramesHanded;

        Quit(app, QuitFrom.Tray);
        app.Advance(TimeSpan.FromSeconds(1));
        window.WaitForClose();

        Assert.False((bool)app.View["headphoneTest"]!["active"]!);
        Assert.Empty(TrimSilence(headphones.Handed[cueStart..]));
        AssertListeningStopped(app, discord, opened: 0);
    }

    [Theory]
    [InlineData(QuitFrom.Page, false)]
    [InlineData(QuitFrom.Tray, false)]
    [InlineData(QuitFrom.Tray, true)]
    public void Silenced_sounds_or_absent_headphones_quit_without_a_sound(QuitFrom from, bool headphonesAbsent)
    {
        using var app = new AppRig();
        var (headphones, _) = Present(app);
        Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 11)["accepted"]!);
        app.Advance(TimeSpan.FromSeconds(1));
        if (headphonesAbsent)
        {
            // Incoming needs the headphones: losing them turns it off with the warning, before the quit.
            headphones.Remove();
            app.Advance(TimeSpan.FromSeconds(1));
        }
        else
        {
            Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
            app.Settle();
        }

        var window = QuitWindowActs.ShowIn(app);
        var cueStart = headphones.FramesHanded;

        Quit(app, from);
        app.Settle();

        Assert.Equal(1, window.Closed);
        Assert.Equal("off", app.Mode);
        Assert.Empty(TrimSilence(headphones.Handed[cueStart..]));
    }

    [Fact]
    public void The_tray_quit_takes_the_open_question_off_the_page_and_a_late_page_quit_adds_nothing()
    {
        using var app = new AppRig();
        var (headphones, _) = Present(app);
        Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app));
        var request = (long)Messages(app).Single()["request"]!;
        var cueStart = headphones.FramesHanded;

        Quit(app, QuitFrom.Tray);
        Assert.False((bool)Answer(app, 20, request, "quit")["accepted"]!);
        app.WindowThread.Run(() => app.Host.QuitFromTray());
        app.Settle();

        var dismissal = Messages(app)[^1];
        Assert.Equal(request, (long)dismissal["request"]!);
        Assert.True((bool)dismissal[QuitIntents.DismissedField]!);
        app.Advance(TimeSpan.FromSeconds(1));
        window.WaitForClose();
        app.WindowThread.Drain();
        Assert.Equal(1, window.Closed);
        AssertCue(ProductSound.WentOff, headphones.Handed[cueStart..]);
    }

    [Fact]
    public void A_tray_quit_after_the_page_quit_adds_nothing()
    {
        using var app = new AppRig();
        var (headphones, _) = Present(app);
        Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app);
        var cueStart = headphones.FramesHanded;

        Quit(app, QuitFrom.Page);
        app.WindowThread.Run(() => app.Host.QuitFromTray());
        app.Settle();

        Assert.Single(Messages(app));
        app.Advance(TimeSpan.FromSeconds(1));
        window.WaitForClose();
        app.WindowThread.Drain();
        Assert.Equal(1, window.Closed);
        AssertCue(ProductSound.WentOff, headphones.Handed[cueStart..]);
    }

    [Fact]
    public void Quit_instead_from_the_first_close_to_tray_question_plays_both_off_sounds_and_runs_shutdown()
    {
        using var app = new AppRig();
        var (headphones, _) = Present(app);
        Assert.True(app.Settings.SetCloseToTray(true).IsSaved);
        Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
        Assert.True((bool)app.PageAsksIncoming("on", 11)["accepted"]!);
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app, () => headphones.PlayedFrames);
        var held = false;
        app.WindowThread.Run(() => held = app.Host.HoldCloseToTray());
        app.Settle();
        Assert.True(held);
        var request = (long)app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
            .Last(message => (string?)message["type"] == CloseToTrayIntents.QuestionType)["request"]!;
        var cueStart = headphones.FramesHanded;

        var answer = app.PageAsks(20, CloseToTrayIntents.AnswerName,
            new JsonObject { ["request"] = request.ToString(), ["answer"] = "quit" });
        Assert.True((bool)answer["accepted"]!);
        app.Settle();
        app.Advance(TimeSpan.FromSeconds(1));

        window.WaitForClose();
        var wentOff = ReferenceCue(ProductSound.WentOff);
        var incomingOff = ReferenceCue(ProductSound.IncomingTurnedOff);
        var both = new float[Math.Max(wentOff.Length, incomingOff.Length)];
        for (var index = 0; index < both.Length; index++)
        {
            both[index] = (index < wentOff.Length ? wentOff[index] : 0f) + (index < incomingOff.Length ? incomingOff[index] : 0f);
        }

        var heard = TrimSilence(headphones.Handed[cueStart..]);
        Assert.Equal(both.Length, heard.Length);
        Assert.All(heard.Zip(both), pair => Assert.Equal(pair.Second, pair.First, 1e-6f));
        var cueEnd = cueStart + Signals.LastAbove(headphones.Handed[cueStart..], 0f);
        Assert.True(window.PlayedAtClose > cueEnd, $"Closed at frame {window.PlayedAtClose}, before both cues ended at {cueEnd}.");
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        Assert.False(app.Host.Startup!.Current.CloseToTrayNoticeShown);
    }

    /// <summary>Makes everything both directions need present, chooses Discord as the call app, and loads the page.</summary>
    private static (StandInEndpoint Headphones, StandInProcess Discord) Present(AppRig app)
    {
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        var discord = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.Settle();
        app.PageLoaded();
        return (headphones, discord);
    }

    /// <summary>Quits as the user does from <paramref name="from"/>: the page answers the close's question, or the tray's item.</summary>
    private static void Quit(AppRig app, QuitFrom from)
    {
        if (from == QuitFrom.Page)
        {
            Assert.True(Closes(app));
            var request = (long)Messages(app)[^1]["request"]!;
            Assert.True((bool)Answer(app, 20, request, "quit")["accepted"]!);
        }
        else
        {
            app.WindowThread.Run(() => app.Host.QuitFromTray());
        }
    }

    // Nothing listens: no call-app capture opened since the quit began and none left running, so nothing can be heard.
    private static void AssertListeningStopped(AppRig app, StandInProcess discord, int opened)
    {
        app.Settle();
        Assert.False((bool)app.View["incoming"]!["listeningActive"]!);
        Assert.False((bool)app.View["incoming"]!["listeningPending"]!);
        Assert.Equal(opened, app.Edge.OpenedProcessLoopbacks.Count);
        Assert.Throws<InvalidOperationException>(() => discord.Feed(new float[Rate]));
    }

    private static IntentAnswer AskFromTray(AppRig app, Intent intent)
    {
        IntentAnswer? answer = null;
        app.WindowThread.Run(() => app.Host.AskFromTray(intent, given => answer = given));
        app.Settle();
        app.WindowThread.Drain();
        return answer ?? throw new InvalidOperationException("The tray's intent was not answered.");
    }

    private static bool Closes(AppRig app)
    {
        var held = false;
        app.WindowThread.Run(() => held = app.Host.HoldClose(CloseReason.UserClosing));
        app.Settle();
        return held;
    }

    private static List<JsonObject> Messages(AppRig app) => app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
        .Where(message => (string?)message["type"] == QuitIntents.QuestionType).ToList();

    private static JsonObject Answer(AppRig app, long id, long request, string answer) => app.PageAsks(
        id, QuitIntents.AnswerName, new JsonObject { ["request"] = request.ToString(), ["answer"] = answer });
}
