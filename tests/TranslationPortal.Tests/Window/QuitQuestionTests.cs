using System.Text.Json.Nodes;
using System.Windows.Forms;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeardCues;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The native title follows the modes in effect, and a close while a direction is on asks once before quitting, through
/// the app's composition on stand-ins with the check in the page's and the window's places (G6, G22, G30, R1, R2).
/// </summary>
public sealed class QuitQuestionTests
{
    private static readonly AudioFormat Mono16k = new(CapturedBlock.SampleRate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Fact]
    public void The_title_names_every_combination_of_outgoing_and_incoming_modes()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        AddDiscord(app);
        app.PageLoaded();
        var titles = new List<string>();
        app.WindowThread.Run(() => app.Host.Quit.TitleChanged += titles.Add);
        Assert.Equal("TranslationPortal", Title(app));

        Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);
        Assert.Equal("Pass-through · TranslationPortal", Title(app));
        Assert.True((bool)app.PageAsks("translating", 11)["accepted"]!);
        Assert.Equal("Translating · TranslationPortal", Title(app));
        Assert.True((bool)app.PageAsksIncoming("on", 12)["accepted"]!);
        Assert.Equal("Translating · Incoming on · TranslationPortal", Title(app));
        Assert.True((bool)app.PageAsks("pass-through", 13)["accepted"]!);
        Assert.Equal("Pass-through · Incoming on · TranslationPortal", Title(app));
        Assert.True((bool)app.PageAsks("off", 14)["accepted"]!);
        Assert.Equal("Incoming on · TranslationPortal", Title(app));
        Assert.True((bool)app.PageAsksIncoming("off", 15)["accepted"]!);
        Assert.Equal("TranslationPortal", Title(app));

        Assert.Equal(
            [
                "Pass-through · TranslationPortal", "Translating · TranslationPortal", "Translating · Incoming on · TranslationPortal",
                "Pass-through · Incoming on · TranslationPortal", "Incoming on · TranslationPortal", "TranslationPortal",
            ],
            titles);
    }

    [Fact]
    public void A_close_while_both_directions_are_off_is_never_held()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();

        Assert.False(Closes(app, CloseReason.UserClosing));
        Assert.Empty(Questions(app));
    }

    [Theory]
    [InlineData("pass-through", false)]
    [InlineData("translating", false)]
    [InlineData("off", true)]
    [InlineData("translating", true)]
    public void A_user_close_while_a_direction_is_on_asks_once_and_changes_nothing(string outgoing, bool incomingOn)
    {
        using var app = new AppRig();
        StartCall(app, outgoing, incomingOn);
        var viewsBefore = app.ViewsSent.Count;

        Assert.True(Closes(app, CloseReason.UserClosing));
        Assert.True(Closes(app, CloseReason.UserClosing));

        var question = Assert.Single(Questions(app));
        Assert.Equal(1, (long)question["request"]!);
        Assert.Equal(outgoing, (string?)question["outgoing"]);
        Assert.Equal(incomingOn, (bool)question["incomingOn"]!);
        Assert.Equal(viewsBefore, app.ViewsSent.Count);
        Assert.Equal(outgoing, app.Mode);
        Assert.Equal(incomingOn, (bool)app.View["incoming"]!["on"]!);
    }

    [Theory]
    [InlineData(CloseReason.WindowsShutDown)]
    [InlineData(CloseReason.TaskManagerClosing)]
    [InlineData(CloseReason.ApplicationExitCall)]
    public void Windows_ending_the_session_or_task_manager_closes_without_asking_even_mid_call(CloseReason reason)
    {
        using var app = new AppRig();
        StartCall(app, "translating", incomingOn: true);

        Assert.False(Closes(app, reason));
        Assert.Empty(Questions(app));
    }

    [Fact]
    public void A_close_while_no_page_can_answer_is_never_held()
    {
        using var app = new AppRig();
        StartCall(app, "translating", incomingOn: false, loadPage: false);
        Assert.False(Closes(app, CloseReason.UserClosing));

        app.PageLoaded();
        app.PageFails();
        Assert.False(Closes(app, CloseReason.UserClosing));

        app.PageLoaded();
        app.DisconnectPage();
        Assert.False(Closes(app, CloseReason.UserClosing));
        Assert.Empty(Questions(app));
    }

    [Fact]
    public void The_page_failing_while_it_asks_lets_the_close_go_on_and_a_later_answer_does_nothing()
    {
        using var app = new AppRig();
        StartCall(app, "translating", incomingOn: false);
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app, CloseReason.UserClosing));

        app.PageFails();
        app.Settle();

        Assert.Equal(1, window.Closed);
        app.PageLoaded();
        Assert.False((bool)Answer(app, 20, request: 1, "quit")["accepted"]!);
        Assert.Equal(1, window.Closed);
        Assert.Equal("translating", app.Mode);
    }

    [Fact]
    public void The_page_loading_again_without_a_failure_withdraws_the_question_without_closing()
    {
        using var app = new AppRig();
        StartCall(app, "pass-through", incomingOn: false);
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app, CloseReason.UserClosing));

        app.PageLoaded();
        app.Settle();

        // An ordinary reload withdraws the open question without closing or disturbing the call; a later close asks again.
        Assert.Equal(0, window.Closed);
        Assert.Equal("pass-through", app.Mode);
        Assert.False((bool)Answer(app, 20, request: 1, "quit")["accepted"]!);
        Assert.Equal(0, window.Closed);
        Assert.True(Closes(app, CloseReason.UserClosing));
        Assert.Equal(2, (long)Questions(app)[^1]["request"]!);
    }

    [Fact]
    public void Both_directions_turning_off_while_the_question_stands_dismisses_it_without_closing_and_refuses_stale_answers()
    {
        using var app = new AppRig();
        StartCall(app, "translating", incomingOn: true);
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app, CloseReason.UserClosing));
        Assert.Single(Questions(app));

        // Mode changes while at least one direction stays on leave the question open.
        Assert.True((bool)app.PageAsks("pass-through", 12)["accepted"]!);
        Assert.True((bool)app.PageAsks("off", 13)["accepted"]!);
        Assert.Single(Questions(app));
        Assert.Equal(0, window.Closed);

        // Once the last active direction turns off, the host dismisses the open question without quitting.
        Assert.True((bool)app.PageAsksIncoming("off", 14)["accepted"]!);

        var quitMessages = Questions(app);
        Assert.Equal(2, quitMessages.Count);
        Assert.Equal(1, (long)quitMessages[1]["request"]!);
        Assert.True((bool)quitMessages[1][QuitIntents.DismissedField]!);
        Assert.Equal(0, window.Closed);
        Assert.False((bool)Answer(app, 20, request: 1, "quit")["accepted"]!);
        Assert.Equal(0, window.Closed);
        // With both directions off, a later user close is no longer held.
        Assert.False(Closes(app, CloseReason.UserClosing));
    }

    [Fact]
    public void Outgoing_turning_off_alone_dismisses_the_open_question_and_a_later_active_close_asks_again()
    {
        using var app = new AppRig();
        StartCall(app, "pass-through", incomingOn: false);
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app, CloseReason.UserClosing));

        Assert.True((bool)app.PageAsks("off", 12)["accepted"]!);

        var dismissed = Questions(app)[^1];
        Assert.Equal(1, (long)dismissed["request"]!);
        Assert.True((bool)dismissed[QuitIntents.DismissedField]!);
        Assert.Equal(0, window.Closed);
        Assert.False((bool)Answer(app, 20, request: 1, "minimize")["accepted"]!);
        Assert.Equal(0, window.Minimized);

        Assert.True((bool)app.PageAsks("translating", 13)["accepted"]!);
        Assert.True(Closes(app, CloseReason.UserClosing));
        var reopened = Questions(app)[^1];
        Assert.Equal(2, (long)reopened["request"]!);
        Assert.Null(reopened[QuitIntents.DismissedField]);
    }

    [Fact]
    public void An_answer_to_another_question_or_unreadable_is_refused_and_changes_nothing()
    {
        using var app = new AppRig();
        StartCall(app, "translating", incomingOn: false);
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app, CloseReason.UserClosing));

        Assert.False((bool)Answer(app, 20, request: 2, "quit")["accepted"]!);
        Assert.False((bool)Answer(app, 21, request: 1, "hide")["accepted"]!);

        Assert.Equal((0, 0), (window.Minimized, window.Closed));
        Assert.Equal("translating", app.Mode);
        Assert.True((bool)Answer(app, 22, request: 1, "cancel")["accepted"]!);
    }

    [Fact]
    public void Minimize_instead_minimizes_and_leaves_both_directions_and_the_transcript_untouched()
    {
        using var app = new AppRig();
        StartCall(app, "translating", incomingOn: true);
        app.Hold();
        var entries = app.EntriesSent.Select(entry => entry.ToJsonString()).ToList();
        Assert.NotEmpty(entries);
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app, CloseReason.UserClosing));

        Assert.True((bool)Answer(app, 20, request: 1, "minimize")["accepted"]!);
        app.Settle();

        Assert.Equal((1, 0), (window.Minimized, window.Closed));
        Assert.Equal("translating", app.Mode);
        Assert.True((bool)app.View["incoming"]!["on"]!);
        Assert.Equal(entries, app.EntriesSent.Select(entry => entry.ToJsonString()));
        // The question is over: the next close asks again.
        Assert.True(Closes(app, CloseReason.UserClosing));
        Assert.Equal(2, (long)Questions(app)[^1]["request"]!);
    }

    [Fact]
    public void Escape_cancels_the_question_and_leaves_the_window_as_it_was()
    {
        using var app = new AppRig();
        StartCall(app, "pass-through", incomingOn: true);
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app, CloseReason.UserClosing));

        Assert.True((bool)Answer(app, 20, request: 1, "cancel")["accepted"]!);
        app.Settle();

        Assert.Equal((0, 0), (window.Minimized, window.Closed));
        Assert.Equal("pass-through", app.Mode);
        Assert.True((bool)app.View["incoming"]!["on"]!);
        Assert.True(Closes(app, CloseReason.UserClosing));
        Assert.Equal(2, Questions(app).Count);
    }

    [Theory]
    [InlineData("translating", false, ProductSound.WentOff)]
    [InlineData("pass-through", false, ProductSound.WentOff)]
    [InlineData("off", true, ProductSound.IncomingTurnedOff)]
    public void Quit_switches_off_and_closes_only_once_the_headphones_played_the_off_sound(
        string outgoing, bool incomingOn, ProductSound sound)
    {
        using var app = new AppRig();
        var headphones = StartCall(app, outgoing, incomingOn)!;
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app, () => headphones.PlayedFrames);
        Assert.True(Closes(app, CloseReason.UserClosing));
        var cueStart = headphones.FramesHanded;

        Assert.True((bool)Answer(app, 20, request: 1, "quit")["accepted"]!);
        app.Settle();
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        // A second press while the sound plays waits with it.
        Assert.True(Closes(app, CloseReason.UserClosing));
        Assert.Single(Questions(app));
        app.Advance(TimeSpan.FromSeconds(1));

        window.WaitForClose();
        AssertCue(sound, headphones.Handed[cueStart..]);
        var cueEnd = cueStart + Signals.LastAbove(headphones.Handed[cueStart..], 0f);
        Assert.True(window.PlayedAtClose > cueEnd, $"Closed at frame {window.PlayedAtClose}, before the cue ended at {cueEnd}.");
        Assert.False(Closes(app, CloseReason.UserClosing));
    }

    [Fact]
    public void Quit_with_both_directions_on_waits_for_both_off_sounds()
    {
        using var app = new AppRig();
        var headphones = StartCall(app, "translating", incomingOn: true)!;
        app.Advance(TimeSpan.FromSeconds(1));
        var window = QuitWindowActs.ShowIn(app, () => headphones.PlayedFrames);
        Assert.True(Closes(app, CloseReason.UserClosing));
        var cueStart = headphones.FramesHanded;

        Assert.True((bool)Answer(app, 20, request: 1, "quit")["accepted"]!);
        app.Settle();
        app.Advance(TimeSpan.FromSeconds(1));

        window.WaitForClose();
        // Both cues start together in the mix: what played is exactly their sum, and the close came after the longer.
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
    }

    [Fact]
    public void Quit_with_mode_sounds_silenced_closes_once_switched_off()
    {
        using var app = new AppRig();
        StartCall(app, "translating", incomingOn: true);
        // The sounds of switching on have played; from here the mode sounds are silenced.
        app.Advance(TimeSpan.FromSeconds(1));
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        app.Settle();
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app, CloseReason.UserClosing));

        Assert.True((bool)Answer(app, 20, request: 1, "quit")["accepted"]!);
        app.Settle();

        Assert.Equal(1, window.Closed);
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["incoming"]!["on"]!);
    }

    [Fact]
    public void Quit_without_headphones_closes_once_switched_off()
    {
        using var app = new AppRig();
        StartCall(app, "pass-through", incomingOn: false, headphones: false);
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app, CloseReason.UserClosing));

        Assert.True((bool)Answer(app, 20, request: 1, "quit")["accepted"]!);
        app.Settle();

        Assert.Equal(1, window.Closed);
        Assert.Equal("off", app.Mode);
    }

    [Fact]
    public void Quit_whose_sound_never_plays_closes_when_the_limit_passes()
    {
        using var app = new AppRig();
        StartCall(app, "translating", incomingOn: false);
        var window = QuitWindowActs.ShowIn(app);
        Assert.True(Closes(app, CloseReason.UserClosing));

        Assert.True((bool)Answer(app, 20, request: 1, "quit")["accepted"]!);
        app.Settle();
        // The clock alone moves: the headphones' stream renders nothing, so the Off sound never ends.
        app.Clock.Advance(QuitIntents.SoundsLimit - TimeSpan.FromMilliseconds(1));
        app.Settle();
        Assert.Equal(0, window.Closed);
        app.Clock.Advance(TimeSpan.FromMilliseconds(1));

        window.WaitForClose();
        Assert.Equal("off", app.Mode);
    }

    /// <summary>
    /// Makes everything present, loads the page, and switches the directions on; returns the headphones, when present.
    /// </summary>
    private static StandInEndpoint? StartCall(AppRig app, string outgoing, bool incomingOn, bool headphones = true, bool loadPage = true)
    {
        app.MakeEverythingPresent();
        var present = headphones ? app.MakeHeadphonesPresent() : null;
        if (incomingOn)
        {
            AddDiscord(app);
        }

        app.PageLoaded();
        if (outgoing != "off")
        {
            Assert.True((bool)app.PageAsks(outgoing, 10)["accepted"]!);
        }

        if (incomingOn)
        {
            Assert.True((bool)app.PageAsksIncoming("on", 11)["accepted"]!);
        }

        Assert.Equal(outgoing, app.Mode);
        if (!loadPage)
        {
            // A page that has gone and not come back: nothing can answer a question.
            app.PageFails();
        }

        return present;
    }

    private static void AddDiscord(AppRig app)
    {
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.Settle();
    }

    private static string Title(AppRig app)
    {
        app.Settle();
        var title = "";
        app.WindowThread.Run(() => title = app.Host.Quit.Title);
        return title;
    }

    private static bool Closes(AppRig app, CloseReason reason)
    {
        var held = false;
        app.WindowThread.Run(() => held = app.Host.HoldClose(reason));
        app.Settle();
        return held;
    }

    private static List<JsonObject> Questions(AppRig app) => app.Sent.Select(text => JsonNode.Parse(text)!.AsObject())
        .Where(message => (string?)message["type"] == QuitIntents.QuestionType).ToList();

    private static JsonObject Answer(AppRig app, long id, long request, string answer) => app.PageAsks(
        id, QuitIntents.AnswerName, new JsonObject { ["request"] = request.ToString(), ["answer"] = answer });
}
