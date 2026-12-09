using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows.Forms;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Keep running when I close the window, on the real window in pass-through over the composition on stand-ins: only the
/// user's own close hides it, with whatever runs still running, and the first such close on this PC asks Windows for one
/// notice once that it did is recorded in the startup file; every other close ends the window (G22, A-01, G23, G31).
/// </summary>
public sealed class MainWindowCloseToTrayTests
{
    private const int WmClose = 0x0010;
    private const int WmQueryEndSession = 0x0011;
    private const int WmSysCommand = 0x0112;
    private const int ScClose = 0xF060;

    [Fact]
    public void The_users_close_hides_the_window_still_in_pass_through_and_the_first_says_once_where_it_went()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.False(call.Window.IsDisposed);
            Assert.False(call.Window.Visible);
            Assert.Equal(0, call.Questions);
            Assert.Equal(OutgoingMode.PassThrough, call.Host.LatestView!.Mode);
            Assert.Equal(WindowCall.PassThroughTitle, call.Window.Text);
            Assert.Equal(1, call.Window.Tray!.NoticesShown);
            Assert.Equal(WindowHost.CloseToTrayNotice, call.Window.Tray.NoticeText);
            Assert.True(JsonNode.Parse(File.ReadAllText(folder.File(Path.Combine("settings", "startup.json"))))!["closeToTrayNoticeShown"]!.GetValue<bool>());

            call.Window.BringForward();
            Assert.True(call.Window.Visible);
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.False(call.Window.Visible);
            Assert.Equal(1, call.Window.Tray.NoticesShown);
            Assert.Equal(0, call.Questions);
        });
    }

    [Fact]
    public void A_later_run_on_this_pc_hides_without_a_notice()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using (var first = WindowCall.Open(folder, keepRunningOnClose: true))
            {
                first.Window.Show();
                SendMessage(first.Window.Handle, WmSysCommand, ScClose, 0);
                Assert.Equal(1, first.Window.Tray!.NoticesShown);
            }

            using var later = WindowCall.Open(folder, keepRunningOnClose: true);
            later.Window.Show();
            SendMessage(later.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.False(later.Window.Visible);
            Assert.Equal(0, later.Window.Tray!.NoticesShown);
        });
    }

    [Fact]
    public void A_mark_that_cannot_be_recorded_shows_no_notice_and_the_next_close_tries_again()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            // A folder where the replacement file goes: the startup file cannot be replaced.
            var blocker = Directory.CreateDirectory(folder.File(Path.Combine("settings", "startup.json.new")));
            call.Window.Show();

            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.False(call.Window.Visible);
            Assert.Equal(0, call.Window.Tray!.NoticesShown);
            Assert.False(File.Exists(folder.File(Path.Combine("settings", "startup.json"))));

            blocker.Delete();
            call.Window.BringForward();
            SendMessage(call.Window.Handle, WmSysCommand, ScClose, 0);

            Assert.False(call.Window.Visible);
            Assert.Equal(1, call.Window.Tray.NoticesShown);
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
            Assert.Equal(0, call.Window.IsDisposed ? 0 : call.Window.Tray!.NoticesShown);
            Assert.Equal(message != WmQueryEndSession, call.Window.IsDisposed);
            Assert.Equal(0, call.Questions);
        });
    }

    [Fact]
    public void Quit_from_the_tray_still_ends_the_window()
    {
        using var folder = new ScratchFolder();
        WindowCall.RunOnSta(() =>
        {
            using var call = WindowCall.Open(folder, keepRunningOnClose: true);
            call.Window.Show();

            call.Host.QuitFromTray();
            call.PumpUntil(() => call.Window.IsDisposed, "The window did not close after the tray's Quit.");

            Assert.False(File.Exists(folder.File(Path.Combine("settings", "startup.json"))));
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
            Assert.False(call.Window.Visible);
            Assert.Equal(1, call.Questions);

            // A file from a PC where it is off, confirmed: the next close asks again, as before.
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
        });
    }

    [Fact]
    public void A_question_open_when_a_close_hides_the_window_is_taken_off_the_page()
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

            Assert.False(call.Window.Visible);
            Assert.Contains(call.Sent, text => text.Contains($"\"{QuitIntents.DismissedField}\":true", StringComparison.Ordinal));
            // The page going away now closes nothing: the question no longer stands.
            call.Host.DisconnectPage();
            Application.DoEvents();
            Assert.False(call.Window.IsDisposed);
        });
    }

    private static bool Answered(string text, int id) =>
        text.Contains("\"type\":\"answer\"", StringComparison.Ordinal) && text.Contains($"\"id\":{id},", StringComparison.Ordinal);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
}
