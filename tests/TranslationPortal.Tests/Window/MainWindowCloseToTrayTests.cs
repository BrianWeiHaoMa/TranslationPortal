using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Keep running when I close the window, on the real window in pass-through over the composition on stand-ins: the first
/// close on this PC asks inside the window and records the notice in <c>startup.json</c> only once the user chooses to
/// hide; every close after hides immediately; a close while no page can answer hides without recording so a later close
/// still asks; every non-user close ends the window (E3, G22, G23, G30, G31).
/// </summary>
public sealed class MainWindowCloseToTrayTests
{
    private const int WmClose = 0x0010;
    private const int WmQueryEndSession = 0x0011;
    private const int WmSysCommand = 0x0112;
    private const int ScClose = 0xF060;

    [Fact]
    public void The_first_close_asks_in_the_window_records_only_on_hide_and_every_close_after_hides_at_once()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();

            // First close leaves the window shown with the question and startup.json untouched.
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.False(call.Window.IsDisposed);
            Assert.True(call.Window.Visible);
            Assert.Equal(0, call.Questions);
            Assert.Equal(1, call.CloseToTrayQuestions);
            Assert.Equal(OutgoingMode.PassThrough, call.Host.LatestView!.Mode);
            Assert.Equal(WindowCall.PassThroughTitle, call.Window.Text);
            Assert.False(File.Exists(StartupPath(folder)));

            // A second close while the question stands sends no duplicate and records nothing.
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.True(call.Window.Visible);
            Assert.Equal(1, call.CloseToTrayQuestions);
            Assert.False(File.Exists(StartupPath(folder)));

            // Escape / Stay open leaves the window open and startup.json unrecorded, so the next close asks again.
            call.AnswerCloseToTray("cancel", request: 1, id: 910);
            Assert.True(call.Window.Visible);
            Assert.False(File.Exists(StartupPath(folder)));

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.True(call.Window.Visible);
            Assert.Equal(2, call.CloseToTrayQuestions);
            Assert.False(File.Exists(StartupPath(folder)));

            // Answering hide records the mark and hides, with pass-through still running.
            call.AnswerCloseToTray("hide", request: 2, id: 911);

            Assert.False(call.Window.IsDisposed);
            Assert.False(call.Window.Visible);
            Assert.Equal(OutgoingMode.PassThrough, call.Host.LatestView!.Mode);
            Assert.Equal(WindowCall.PassThroughTitle, call.Window.Text);
            Assert.True(JsonNode.Parse(File.ReadAllText(StartupPath(folder)))!["closeToTrayNoticeShown"]!.GetValue<bool>());

            // Every close after hides immediately with no question.
            call.Window.BringForward();
            Assert.True(call.Window.Visible);
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.False(call.Window.Visible);
            Assert.Equal(2, call.CloseToTrayQuestions);
            Assert.Equal(0, call.Questions);
        });
    }

    [Fact]
    public void A_later_run_on_this_pc_hides_without_asking_once_hide_was_recorded()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using (var first = WindowCall.Open(folder, keepRunningOnClose: true))
            {
                first.Window.Show();
                SendMessage(first.Window.Handle, WmSysCommand, ScClose, 0);
                Assert.Equal(1, first.CloseToTrayQuestions);
                first.AnswerCloseToTray("hide", request: 1);
                Assert.False(first.Window.Visible);
            }

            using var later = WindowCall.Open(folder, keepRunningOnClose: true);
            later.Window.Show();
            SendMessage(later.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.False(later.Window.Visible);
            Assert.Equal(0, later.CloseToTrayQuestions);
            Assert.Equal(0, later.Questions);
        });
    }

    [Fact]
    public void A_kill_while_the_question_stands_leaves_the_next_run_asking_again()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using (var first = WindowCall.Open(folder, keepRunningOnClose: true))
            {
                first.Window.Show();
                SendMessage(first.Window.Handle, WmSysCommand, ScClose, 0);
                Assert.Equal(1, first.CloseToTrayQuestions);
                Assert.False(File.Exists(StartupPath(folder)));
            }

            using var next = WindowCall.Open(folder, keepRunningOnClose: true);
            next.Window.Show();
            SendMessage(next.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.True(next.Window.Visible);
            Assert.Equal(1, next.CloseToTrayQuestions);
            Assert.False(File.Exists(StartupPath(folder)));
        });
    }

    [Fact]
    public void A_page_reload_or_failure_while_the_question_stands_keeps_the_call_running_unrecorded_and_closing_without_a_page_hides_unrecorded()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();

            // Page reloads while question #1 stands: window stays open, call stays live, startup.json unchanged.
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.Equal(1, call.CloseToTrayQuestions);

            call.Host.Receive("""{"type":"loaded"}""");
            Application.DoEvents();
            Assert.False(call.Window.IsDisposed);
            Assert.True(call.Window.Visible);
            Assert.Equal(OutgoingMode.PassThrough, call.Host.LatestView!.Mode);
            Assert.False(File.Exists(StartupPath(folder)));

            // Stale answer to request #1 is refused and changes nothing.
            call.AnswerCloseToTray("hide", request: 1, id: 920);
            Assert.Contains(call.Sent, text => Answered(text, 920) && !(bool)JsonNode.Parse(text)!["accepted"]!);
            Assert.True(call.Window.Visible);
            Assert.False(File.Exists(StartupPath(folder)));

            // Next close asks again (#2).
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.Equal(2, call.CloseToTrayQuestions);

            // Page fails while question #2 stands: does NOT quit, call stays live, startup.json unchanged.
            call.Host.PageFailed(() => { });
            Application.DoEvents();
            Assert.False(call.Window.IsDisposed);
            Assert.True(call.Window.Visible);
            Assert.Equal(OutgoingMode.PassThrough, call.Host.LatestView!.Mode);
            Assert.False(File.Exists(StartupPath(folder)));

            // While no page can answer (still awaiting reload), closing hides immediately without recording and keeps pass-through running.
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.False(call.Window.IsDisposed);
            Assert.False(call.Window.Visible);
            Assert.Equal(OutgoingMode.PassThrough, call.Host.LatestView!.Mode);
            Assert.Equal(2, call.CloseToTrayQuestions);
            Assert.False(File.Exists(StartupPath(folder)));

            // Once the page loads again and the window is shown, the next close asks again (#3).
            call.Window.BringForward();
            call.Host.Receive("""{"type":"loaded"}""");
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.True(call.Window.Visible);
            Assert.Equal(3, call.CloseToTrayQuestions);
            Assert.False(File.Exists(StartupPath(folder)));
        });
    }

    [Fact]
    public void A_close_before_any_page_loads_hides_keeping_the_call_running_and_records_nothing_so_a_later_close_asks()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true, loadPage: false);
            call.Window.Show();

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.False(call.Window.IsDisposed);
            Assert.False(call.Window.Visible);
            Assert.Equal(OutgoingMode.PassThrough, call.Host.LatestView!.Mode);
            Assert.Equal(0, call.CloseToTrayQuestions);
            Assert.False(File.Exists(StartupPath(folder)));

            call.Window.BringForward();
            call.ConnectAndLoadPage();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.True(call.Window.Visible);
            Assert.Equal(1, call.CloseToTrayQuestions);
        });
    }

    [Fact]
    public void A_mark_that_cannot_be_recorded_still_hides_and_the_next_close_asks_again()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            // A folder where the replacement file goes: the startup file cannot be replaced.
            var blocker = Directory.CreateDirectory(folder.File(Path.Combine("settings", "startup.json.new")));
            call.Window.Show();

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.True(call.Window.Visible);
            Assert.Equal(1, call.CloseToTrayQuestions);

            call.AnswerCloseToTray("hide", request: 1, id: 910);
            Assert.False(call.Window.Visible);
            Assert.False(File.Exists(StartupPath(folder)));

            blocker.Delete();
            call.Window.BringForward();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.True(call.Window.Visible);
            Assert.Equal(2, call.CloseToTrayQuestions);

            call.AnswerCloseToTray("hide", request: 2, id: 911);
            Assert.False(call.Window.Visible);
            Assert.True(JsonNode.Parse(File.ReadAllText(StartupPath(folder)))!["closeToTrayNoticeShown"]!.GetValue<bool>());
        });
    }

    [Fact]
    public void A_first_close_while_minimized_restores_the_window_to_ask_and_a_recorded_close_hides_without_restoring()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();
            call.Window.WindowState = FormWindowState.Minimized;

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.Equal(FormWindowState.Normal, call.Window.WindowState);
            Assert.True(call.Window.Visible);
            Assert.Equal(1, call.CloseToTrayQuestions);

            // Minimized again with the question still standing: restores it without sending a second question.
            call.Window.WindowState = FormWindowState.Minimized;
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.Equal(FormWindowState.Normal, call.Window.WindowState);
            Assert.Equal(1, call.CloseToTrayQuestions);

            // Once hide is recorded, closing while minimized hides without restoring.
            call.AnswerCloseToTray("hide", request: 1, id: 910);
            Assert.False(call.Window.Visible);
            call.Window.BringForward();
            call.Window.WindowState = FormWindowState.Minimized;
            var restored = false;
            call.Window.Resize += (_, _) => restored |= call.Window.WindowState != FormWindowState.Minimized;

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.False(call.Window.Visible);
            Assert.False(restored);
            Assert.Equal(1, call.CloseToTrayQuestions);
        });
    }

    [Fact]
    public void A_tray_click_hide_while_the_question_stands_records_nothing_and_leaves_it_unanswered()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.Equal(1, call.CloseToTrayQuestions);

            call.Window.ToggleFromTray(wasInFront: true);

            Assert.False(call.Window.Visible);
            Assert.False(File.Exists(StartupPath(folder)));
            Assert.Contains(call.Sent, text =>
                text.Contains($"\"type\":\"{CloseToTrayIntents.QuestionType}\"", StringComparison.Ordinal)
                && text.Contains($"\"{CloseToTrayIntents.DismissedField}\":true", StringComparison.Ordinal));

            // Next close after bringing forward asks again.
            call.Window.BringForward();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.True(call.Window.Visible);
            Assert.Equal(2, call.CloseToTrayQuestions);
        });
    }

    [Fact]
    public void Quit_instead_runs_shutdown_saves_placement_and_leaves_startup_unrecorded()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.Equal(1, call.CloseToTrayQuestions);

            call.AnswerCloseToTray("quit", request: 1, id: 910);
            call.PumpUntil(() => call.Window.IsDisposed, "The window did not close after Quit instead.");

            Assert.True(File.Exists(folder.File("window.json")));
            Assert.False(File.Exists(StartupPath(folder)));
            Assert.Equal("TranslationPortal", call.Host.Quit.Title);
        });
    }

    [Theory]
    [InlineData(WmQueryEndSession)]
    [InlineData(WmClose)]
    [InlineData(0)]
    public void Windows_ending_the_session_a_raw_close_and_the_apps_own_close_are_never_turned_into_hiding(int message)
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();
            bool? cancelled = null;
            call.Window.FormClosing += (_, e) => cancelled = e.Cancel;

            if (message == 0)
            {
                // As the executable closes a window that failed, and as a confirmed quit closes it.
                call.Window.Close();
            }
            else
            {
                SendMessage(call.Window.Handle, message, 0, 0);
            }

            Assert.False(cancelled);
            Assert.False(File.Exists(StartupPath(folder)));
            Assert.Equal(message != WmQueryEndSession, call.Window.IsDisposed);
            Assert.Equal(0, call.Questions);
            Assert.Equal(0, call.CloseToTrayQuestions);
        });
    }

    [Fact]
    public void Quit_from_the_tray_takes_an_open_first_close_question_off_the_page_and_ends_the_window()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.Equal(1, call.CloseToTrayQuestions);

            call.Host.QuitFromTray();
            call.PumpUntil(() => call.Window.IsDisposed, "The window did not close after the tray's Quit.");

            Assert.Contains(call.Sent, text =>
                text.Contains($"\"type\":\"{CloseToTrayIntents.QuestionType}\"", StringComparison.Ordinal)
                && text.Contains($"\"{CloseToTrayIntents.DismissedField}\":true", StringComparison.Ordinal));
            Assert.False(File.Exists(StartupPath(folder)));
        });
    }

    [Fact]
    public void A_page_save_and_a_confirmed_import_each_govern_the_next_close_without_a_restart()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder);
            call.Window.Show();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.Equal(1, call.Questions);
            call.Answer("cancel");

            call.Host.Receive("""{"type":"intent","id":950,"name":"set-close-to-tray","arguments":{"value":"true"}}""");
            call.PumpUntil(() => call.Sent.Any(text => Answered(text, 950)), "The save was not answered.");
            Assert.Contains(call.Sent, text => Answered(text, 950) && (bool)JsonNode.Parse(text)!["accepted"]!);
            call.PumpUntil(() => call.Sent.Any(text => text.Contains("\"closeToTray\":true", StringComparison.Ordinal)), "No view showed the saved choice.");

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.True(call.Window.Visible);
            Assert.Equal(1, call.Questions);
            Assert.Equal(1, call.CloseToTrayQuestions);

            call.AnswerCloseToTray("hide", request: 1, id: 951);
            Assert.False(call.Window.Visible);

            // A file from a PC where it is off, confirmed: the next close asks the quit question again.
            using var otherPc = new ScratchFolder();
            var other = SettingsStore.Open(otherPc.Path);
            Assert.True(other.ChooseMicrophone(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
            using var carried = new ScratchFolder();
            var file = carried.File("off.tpsettings");
            Assert.True(other.Export(file).IsSaved);
            var reading = call.Settings.ReadImport(file);
            Assert.True(call.Settings.Import(reading.Import!).IsSaved);
            Application.DoEvents();

            call.Window.BringForward();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.True(call.Window.Visible);
            Assert.Equal(2, call.Questions);
            Assert.Equal(1, call.CloseToTrayQuestions);
        });
    }

    [Fact]
    public void A_quit_question_open_when_close_to_tray_turns_on_is_dismissed_and_a_close_to_tray_question_dismisses_when_turned_off()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder);
            call.Window.Show();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.Equal(1, call.Questions);
            Assert.True(call.Settings.SetCloseToTray(true).IsSaved);

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.True(call.Window.Visible);
            Assert.Equal(1, call.CloseToTrayQuestions);
            Assert.Contains(call.Sent, text =>
                text.Contains($"\"type\":\"{QuitIntents.QuestionType}\"", StringComparison.Ordinal)
                && text.Contains($"\"{QuitIntents.DismissedField}\":true", StringComparison.Ordinal));

            // Turning the setting off while the close-to-tray question stands takes it off the page.
            Assert.True(call.Settings.SetCloseToTray(false).IsSaved);
            call.PumpUntil(() => call.Sent.Any(text =>
                text.Contains($"\"type\":\"{CloseToTrayIntents.QuestionType}\"", StringComparison.Ordinal)
                && text.Contains($"\"{CloseToTrayIntents.DismissedField}\":true", StringComparison.Ordinal)),
                "Turning close-to-tray off did not dismiss the open first-close question.");

            // Disconnecting the page closes nothing: neither question stands.
            call.Host.DisconnectPage();
            Application.DoEvents();
            Assert.False(call.Window.IsDisposed);
        });
    }

    [Fact]
    public void Turning_close_to_tray_on_dismisses_an_open_quit_question_before_a_page_failure_can_close_the_call()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder);
            call.Window.Show();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.Equal(1, call.Questions);

            Assert.True(call.Settings.SetCloseToTray(true).IsSaved);
            call.PumpUntil(() => call.Sent.Any(text =>
                text.Contains($"\"type\":\"{QuitIntents.QuestionType}\"", StringComparison.Ordinal)
                && text.Contains($"\"{QuitIntents.DismissedField}\":true", StringComparison.Ordinal)),
                "Turning close-to-tray on did not dismiss the open quit question.");

            // A page failure after the setting turned on never ends the live call.
            call.Host.PageFailed(() => { });
            Application.DoEvents();
            Assert.False(call.Window.IsDisposed);
            Assert.Equal(OutgoingMode.PassThrough, call.Host.LatestView!.Mode);
        });
    }

    [Fact]
    public void A_hide_answer_arriving_after_close_to_tray_turned_off_is_refused_without_hiding_or_recording()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);
            Assert.Equal(1, call.CloseToTrayQuestions);

            // Setting flips off on Settings' thread; before the queued dismissal runs, the page's Hide arrives.
            Assert.True(call.Settings.SetCloseToTray(false).IsSaved);
            call.AnswerCloseToTray("hide", request: 1, id: 930);
            Application.DoEvents();

            Assert.Contains(call.Sent, text => Answered(text, 930) && !(bool)JsonNode.Parse(text)!["accepted"]!);
            Assert.True(call.Window.Visible);
            Assert.False(File.Exists(StartupPath(folder)));
        });
    }

    private static string StartupPath(ScratchFolder folder) => folder.File(Path.Combine("settings", "startup.json"));

    private static bool Answered(string text, int id) =>
        text.Contains("\"type\":\"answer\"", StringComparison.Ordinal) && text.Contains($"\"id\":{id},", StringComparison.Ordinal);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
}
