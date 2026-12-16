using System.Text.Json.Nodes;
using System.Windows.Forms;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Operated page checks (real pointer and key input) for the open quit question: mode changes while the question stands
/// update its words live, and when both directions turn off the host dismisses the dialog without closing and refuses
/// stale answers (G6, G13).
/// </summary>
public sealed class QuitQuestionLivePageTests
{
    private static readonly AudioFormat Mono16k = new(CapturedBlock.SampleRate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Fact]
    public void Mode_changes_while_the_quit_question_stands_update_its_words_live_and_both_off_dismisses_it_cleanly()
    {
        using var app = new AppRig();
        PrepareCall(app);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        var window = QuitWindowActs.ShowIn(app);

        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-session");
            Assert.Equal("nav-session", page.Evaluate<string>("document.activeElement?.id ?? ''"));

            // Open the quit question from the host.
            var mark = app.Sent.Count;
            app.WindowThread.Run(() => Assert.True(app.Host.HoldClose(CloseReason.UserClosing)));
            app.Settle();
            foreach (var message in app.Sent.Skip(mark)) page.Deliver(message);

            Assert.False(page.Evaluate<bool>("document.getElementById('quit-scrim').hidden"));
            Assert.Equal("quit-minimize", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            // Tab and Shift+Tab cycle cleanly inside the quit dialog and never escape to document.body.
            page.Key("Tab", 0x09);
            Assert.Equal("quit-confirm", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("Tab", 0x09);
            Assert.Equal("quit-minimize", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("Tab", 0x09, shift: true);
            Assert.Equal("quit-confirm", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("Tab", 0x09, shift: true);
            Assert.Equal("quit-minimize", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            Assert.Equal(
                "Outgoing is translating. Quitting turns it off, and a call app set to the virtual microphone then hears nothing."
                    + " To keep talking after you quit, choose your own microphone in that call app.",
                page.TextOf("quit-question-detail"));

            // 1. Outgoing switches from Translating to Pass-through (e.g. via F9): dialog updates live and keeps focus.
            mark = app.Sent.Count;
            app.Tap(KeyboardKey.F9);
            foreach (var message in app.Sent.Skip(mark)) page.Deliver(message);
            Assert.False(page.Evaluate<bool>("document.getElementById('quit-scrim').hidden"));
            Assert.Equal("quit-minimize", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            // Tab and Shift+Tab cycle cleanly inside the quit dialog and never escape to document.body.
            page.Key("Tab", 0x09);
            Assert.Equal("quit-confirm", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("Tab", 0x09);
            Assert.Equal("quit-minimize", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("Tab", 0x09, shift: true);
            Assert.Equal("quit-confirm", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            page.Key("Tab", 0x09, shift: true);
            Assert.Equal("quit-minimize", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            Assert.Equal(
                "Outgoing is in pass-through. Quitting turns it off, and a call app set to the virtual microphone then hears nothing."
                    + " To keep talking after you quit, choose your own microphone in that call app.",
                page.TextOf("quit-question-detail"));

            // 2. Incoming turns on while Outgoing is in Pass-through: dialog names both directions.
            mark = app.Sent.Count;
            Assert.True(app.Directions.HandIntent(Intent.SwitchIncoming(true)).GetAwaiter().GetResult().Accepted);
            app.Settle();
            foreach (var message in app.Sent.Skip(mark)) page.Deliver(message);
            Assert.Equal(
                "Outgoing is in pass-through and Incoming is on. Quitting turns both off, and a call app set to the virtual microphone then hears nothing."
                    + " To keep talking after you quit, choose your own microphone in that call app.",
                page.TextOf("quit-question-detail"));

            // 3. Outgoing turns Off while Incoming stays On: dialog drops the virtual-microphone note.
            mark = app.Sent.Count;
            Assert.True(app.Directions.HandIntent(Intent.SwitchOutgoing(OutgoingMode.Off)).GetAwaiter().GetResult().Accepted);
            app.Settle();
            foreach (var message in app.Sent.Skip(mark)) page.Deliver(message);
            Assert.Equal("Incoming is on. Quitting turns it off.", page.TextOf("quit-question-detail"));

            // 4. Incoming turns Off too: host dismisses the open question, dialog closes without quitting, focus returns.
            mark = app.Sent.Count;
            Assert.True(app.Directions.HandIntent(Intent.SwitchIncoming(false)).GetAwaiter().GetResult().Accepted);
            app.Settle();
            foreach (var message in app.Sent.Skip(mark)) page.Deliver(message);

            Assert.True(page.Evaluate<bool>("document.getElementById('quit-scrim').hidden"));
            Assert.False(page.Evaluate<bool>("document.querySelector('.window').inert"));
            Assert.Equal("nav-session", page.Evaluate<string>("document.activeElement?.id ?? ''"));
            Assert.Empty(page.Intents());
            Assert.Equal(0, window.Closed);

            // Stale answer for the dismissed request is refused by the host and closes nothing.
            var stale = app.PageAsks(901, QuitIntents.AnswerName, new JsonObject { ["request"] = "1", ["answer"] = "quit" });
            Assert.False((bool)stale["accepted"]!);
            Assert.Equal(0, window.Closed);
            return true;
        });
    }

    [Fact]
    public void Answering_after_a_live_mode_update_still_acts_on_the_open_request_with_real_pointer_input()
    {
        using var app = new AppRig();
        PrepareCall(app);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        var window = QuitWindowActs.ShowIn(app);

        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var relayed = 0;
            var mark = app.Sent.Count;
            app.WindowThread.Run(() => Assert.True(app.Host.HoldClose(CloseReason.UserClosing)));
            app.Settle();
            foreach (var message in app.Sent.Skip(mark)) page.Deliver(message);

            // Live switch from Translating to Pass-through, then click Minimize instead with a real pointer press.
            mark = app.Sent.Count;
            app.Tap(KeyboardKey.F9);
            foreach (var message in app.Sent.Skip(mark)) page.Deliver(message);
            Assert.Contains("Outgoing is in pass-through.", page.TextOf("quit-question-detail"), StringComparison.Ordinal);

            page.ClickId("quit-minimize");
            relayed = page.Relay(app, relayed);

            Assert.True(page.Evaluate<bool>("document.getElementById('quit-scrim').hidden"));
            Assert.Equal(1, window.Minimized);
            Assert.Equal(0, window.Closed);
            Assert.Equal("pass-through", app.Mode);
            return true;
        });
    }

    private static void PrepareCall(AppRig app)
    {
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.Settle();
    }
}
