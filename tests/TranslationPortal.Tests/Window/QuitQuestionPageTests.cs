using System.Text.Json.Nodes;
using System.Windows.Forms;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The page's side of the question a close asks while a direction is on: what it says, that it fits and covers the
/// window with the safe answer focused, and what each answer sends, from the host's own messages.
/// </summary>
public sealed class QuitQuestionPageTests
{
    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void The_question_covers_the_window_and_focuses_minimize_instead(int width, int height)
    {
        var (state, question) = AskedWhileTranslating(incomingOn: false);

        var run = RunAtCssViewport(width, height, [.. state.Select(Deliver), Deliver(question), Inspect(new { Action = "quit-fit" })], Inspection);

        Assert.True(run.IsShown("quit-question"));
        Assert.Equal("quit-minimize", run.FocusedId);
        Assert.Equal("Quit TranslationPortal?", run.TextOf("quit-question-title"));
        Assert.Equal(
            "Outgoing is translating. Quitting turns it off, and a call app set to the virtual microphone then hears nothing."
                + " To keep talking after you quit, choose your own microphone in that call app.",
            run.TextOf("quit-question-detail"));
    }

    [Fact]
    public void Minimize_instead_sends_its_answer_and_gives_the_page_back()
    {
        var (state, question) = AskedWhileTranslating(incomingOn: false);

        var run = RunAtCssViewport(800, 580, [.. state.Select(Deliver), Deliver(question), Click("quit-minimize")]);

        Assert.Equal([("1", "minimize")], Answers(run));
        Assert.False(run.IsShown("quit-question"));
    }

    [Fact]
    public void Quit_sends_its_answer_and_keeps_the_page_covered_until_the_window_closes()
    {
        var (state, question) = AskedWhileTranslating(incomingOn: false);

        var run = RunAtCssViewport(800, 580, [
            .. state.Select(Deliver), Deliver(question), Click("quit-confirm"), Click("quit-confirm"), PressKey("quit-minimize", "Escape")]);

        Assert.Equal([("1", "quit")], Answers(run));
        Assert.True(run.IsShown("quit-question"));
        Assert.True(run.IsDisabled("quit-minimize") && run.IsDisabled("quit-confirm"));
    }

    [Fact]
    public void A_refused_quit_gives_the_page_back()
    {
        var (state, question) = AskedWhileTranslating(incomingOn: false);
        var refusal = new JsonObject
        {
            ["type"] = WindowMessages.AnswerType,
            ["id"] = 1,
            ["accepted"] = false,
            ["reason"] = "That question is no longer open.",
        }.ToJsonString();

        var run = RunAtCssViewport(800, 580, [.. state.Select(Deliver), Deliver(question), Click("quit-confirm"), Deliver(refusal)]);

        Assert.False(run.IsShown("quit-question"));
        Assert.DoesNotContain("That question is no longer open.", run.Dom);
    }

    [Fact]
    public void Escape_cancels_the_question_and_leaves_a_panel_dialog_beneath_it_open()
    {
        var (state, question) = AskedWhileTranslating(incomingOn: false);

        var run = RunAtCssViewport(800, 580, [
            .. state.Select(Deliver), Click("nav-profiles"), Click("delete-profile-0"), Deliver(question),
            PressKey("quit-minimize", "Escape")]);

        Assert.Equal([("1", "cancel")], Answers(run));
        Assert.False(run.IsShown("quit-question"));
        Assert.True(run.IsShown("profile-delete"));
    }

    [Fact]
    public void A_quit_from_the_tray_takes_the_open_question_off_the_page()
    {
        var (state, question, dismissal) = AskedThenQuitFromTray();

        var run = RunAtCssViewport(800, 580, [.. state.Select(Deliver), Deliver(question), Deliver(dismissal)]);

        Assert.False(run.IsShown("quit-question"));
        Assert.Empty(Answers(run));
    }

    [Fact]
    public void The_question_names_both_directions_when_both_are_on()
    {
        var (state, question) = AskedWhileTranslating(incomingOn: true);

        var run = RunAtCssViewport(800, 580, [.. state.Select(Deliver), Deliver(question)]);

        Assert.Equal(
            "Outgoing is translating and Incoming is on. Quitting turns both off, and a call app set to the virtual microphone then hears nothing."
                + " To keep talking after you quit, choose your own microphone in that call app.",
            run.TextOf("quit-question-detail"));
    }

    /// <summary>The host's messages with Outgoing translating, and the question a user close then sends.</summary>
    // INTENT A-93 (PO-1): "PO-1 finishes the active quit warning with the actual recovery": reselecting the user's own
    // microphone, whenever Outgoing sends something to the virtual microphone, and never while it is off.
    [Theory]
    [InlineData("pass-through", false, "Outgoing is in pass-through. Quitting turns it off, and a call app set to the virtual microphone then hears nothing."
        + " To keep talking after you quit, choose your own microphone in that call app.")]
    [InlineData("off", true, "Incoming is on. Quitting turns it off.")]
    public void The_own_microphone_is_named_only_while_outgoing_sends(string outgoing, bool incomingOn, string says)
    {
        var (state, question) = Asked(outgoing, incomingOn);

        var run = RunAtCssViewport(800, 580, [.. state.Select(Deliver), Deliver(question)]);

        Assert.Equal(says, run.TextOf("quit-question-detail"));
    }

    private static (List<string> State, string Question) AskedWhileTranslating(bool incomingOn) => Asked("translating", incomingOn);

    private static (List<string> State, string Question) Asked(string outgoing, bool incomingOn)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        if (incomingOn)
        {
            app.MakeHeadphonesPresent();
            app.Edge.AddProcess(100, 0, 200, @"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.", format: new(16_000, 1));
            app.Settle();
            Assert.True(app.Settings.ChooseCallApp(new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.")).IsSaved);
        }

        app.PageLoaded();
        if (outgoing != "off")
        {
            Assert.True((bool)app.PageAsks(outgoing)["accepted"]!);
        }

        if (incomingOn)
        {
            Assert.True((bool)app.PageAsksIncoming("on", 2)["accepted"]!);
        }

        var before = app.Sent.Count;
        app.WindowThread.Run(() => Assert.True(app.Host.HoldClose(CloseReason.UserClosing)));
        app.Settle();
        return ([.. app.Sent.Take(before)], Assert.Single(app.Sent.Skip(before)));
    }

    /// <summary>As <see cref="AskedWhileTranslating"/>, then the message the tray's Quit sends the page while it asks.</summary>
    private static (List<string> State, string Question, string Dismissal) AskedThenQuitFromTray()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        var before = app.Sent.Count;
        app.WindowThread.Run(() => Assert.True(app.Host.HoldClose(CloseReason.UserClosing)));
        app.Settle();
        var question = Assert.Single(app.Sent.Skip(before));
        app.WindowThread.Run(app.Host.QuitFromTray);
        app.Settle();
        var dismissal = app.Sent.Skip(before + 1)
            .Single(text => (string?)JsonNode.Parse(text)!["type"] == QuitIntents.QuestionType);
        return ([.. app.Sent.Take(before)], question, dismissal);
    }

    private static List<(string Request, string Answer)> Answers(PageRun run) => run.Posted
        .Select(text => JsonNode.Parse(text)!.AsObject())
        .Where(message => (string?)message["type"] == "intent" && (string?)message["name"] == QuitIntents.AnswerName)
        .Select(message => ((string)message["arguments"]!["request"]!, (string)message["arguments"]!["answer"]!))
        .ToList();

    private const string Inspection = """
        const byId = id => document.getElementById(id);

        function check(condition, message) {
          if (!condition) throw new Error(message);
        }

        function hit(element) {
          const box = element.getBoundingClientRect();
          return element.contains(document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2));
        }

        function inspectPage({ Action: action }) {
          if (action !== 'quit-fit') throw new Error('Unknown inspection ' + action);
          const box = byId('quit-question').getBoundingClientRect();
          check(box.left >= 0 && box.top >= 0 && box.right <= innerWidth && box.bottom <= innerHeight, 'The question does not fit the window');
          for (const id of ['quit-question-title', 'quit-question-detail', 'quit-minimize', 'quit-confirm']) {
            check(hit(byId(id)), '#' + id + ' is covered');
          }
          check(window.standInTextVisible(byId('quit-question-title')), 'The question title is clipped');
          check(!hit(byId('nav-session')) && !hit(byId('engine-chip')), 'The rail or header stays reachable beside the question');
          check(document.querySelector('.window').inert, 'The page behind the question still takes input');
        }
        """;
}
