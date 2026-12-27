using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.OutgoingControlsPage;

namespace TranslationPortal.Tests.Window;

/// <summary>Audio's "Your call app" card: the chooser, the virtual microphone, and the steps worded for the chosen app.</summary>
public sealed class CallAppCardPageTests
{
    private const string OpenAudio = "nav-audio-devices";
    private const string Chooser = "call-app-choice";
    private const string Check = "call-app-check-pass-through";
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private static readonly CallAppChoice Teams = new(@"C:\Apps\Teams\ms-teams.exe", "Microsoft Teams", "Microsoft Corporation");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Conflicting_version_information_at_one_path_requires_verification(bool opaque)
    {
        using var rig = new AppRig();
        rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        var conflict = rig.Edge.AddProcess(101, 0, 201, Discord.Path, Discord.ProductName, "Another maker", ancestryKnown: !opaque);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        rig.Settle();
        rig.PageLoaded();
        var app = rig.View["incoming"]!["callApp"]!;
        Assert.Equal("unverified", (string?)app["state"]);
        Assert.Empty(app["options"]!.AsArray());
        rig.Edge.RemoveProcess(conflict);
        rig.Settle();
        Assert.Equal("present", (string?)rig.View["incoming"]!["callApp"]!["state"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public void A_different_program_at_the_same_path_requires_a_fresh_pick(bool? audio)
    {
        using var rig = new AppRig();
        var original = rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(Teams).IsSaved);
        rig.Settle();
        rig.PageLoaded();
        var stale = audio == true
            ? Run([.. rig.Sent.Select(Deliver), Click(OpenAudio), ChooseOption(Chooser, Discord.Path)])
            : Run([.. rig.Sent.Select(Deliver), Click("incoming-summary-call-app"), Click("call-app-menu-0")]);
        original.Info = original.Info with { CompanyName = "Another maker" };
        if (audio is null)
        {
            rig.PageAsks(1, "choose-call-app", new() { ["path"] = Discord.Path });
        }
        else
        {
            rig.PageSays(Assert.Single(Intents(stale)));
        }
        Assert.False((bool)Answer(rig, 1)["accepted"]!);
        Assert.Equal(Teams, rig.Settings.Current.CallApp);

        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        rig.Settle();
        var fresh = Run([.. rig.Sent.Select(Deliver), Click("incoming-summary-call-app"), Click("call-app-menu-0")]);
        Assert.Equal(1, SendIntents(rig, fresh, firstId: 2));
        Assert.Equal("Another maker", rig.Settings.Current.CallApp?.CompanyName);
    }

    [Fact]
    public void A_failed_snapshot_during_a_pick_is_not_an_exit_and_can_be_refreshed_without_a_saved_app()
    {
        using var rig = new AppRig();
        rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Settle();
        rig.PageLoaded();
        var stale = Run([.. rig.Sent.Select(Deliver), Click(OpenAudio), ChooseOption(Chooser, Discord.Path)]);
        rig.Edge.FailProcessSnapshot = true;
        rig.PageSays(Assert.Single(Intents(stale)));
        Assert.Contains("Can't verify this app", (string?)Answer(rig, 1)["reason"], StringComparison.Ordinal);
        Assert.Null(rig.Settings.Current.CallApp);
        rig.Settle();
        var blocked = Run([.. rig.Sent.Select(Deliver), Click(OpenAudio), Reveal("call-app-refresh")]);
        Assert.True(blocked.IsShown("call-app-refresh"));
        Assert.Contains("Refresh", blocked.TextOf("call-app-status"), StringComparison.Ordinal);
        rig.Edge.FailProcessSnapshot = false;
        var session = Run([.. rig.Sent.Select(Deliver), Click("incoming-summary-call-app"), Click("call-app-menu-refresh")]);
        Assert.Equal(1, SendIntents(rig, session, firstId: 2));
        Assert.Single(rig.View["incoming"]!["callApp"]!["options"]!.AsArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_opaque_parent_blocks_a_stale_choice_and_both_choosers_can_refresh_an_empty_list(bool audio)
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.ChooseCallApp(Teams).IsSaved);
        var child = rig.Edge.AddProcess(100, 99, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Settle();
        rig.PageLoaded();
        var open = Click(audio ? OpenAudio : "incoming-summary-call-app");
        var choice = audio ? ChooseOption(Chooser, Discord.Path) : Click("call-app-menu-0");
        var stale = Run([.. rig.Sent.Select(Deliver), open, choice]);
        var parent = rig.Edge.AddProcess(99, 0, null, null, ancestryKnown: false, notify: false);
        rig.PageSays(Assert.Single(Intents(stale)));
        Assert.False((bool)Answer(rig, 1)["accepted"]!);
        Assert.Contains("Can't verify this app", (string)Answer(rig, 1)["reason"]!, StringComparison.Ordinal);
        Assert.Equal(Teams, rig.Settings.Current.CallApp);

        rig.Settle();
        var refresh = audio ? "call-app-refresh" : "call-app-menu-refresh";
        var blocked = Run([.. rig.Sent.Select(Deliver), open, Reveal(refresh), Click(refresh)]);
        Assert.Contains("Can't verify this app", blocked.TextOf(audio ? Chooser : "call-app-blocked-0"), StringComparison.Ordinal);
        Assert.True(blocked.IsShown(refresh));
        Assert.False(blocked.IsDisabled(refresh));
        Assert.Empty(rig.View["incoming"]!["callApp"]!["options"]!.AsArray());
        rig.Edge.RemoveProcess(parent, notify: false);
        Assert.Equal(1, SendIntents(rig, blocked, firstId: 2));
        rig.Settle();
        Assert.Single(rig.View["incoming"]!["callApp"]!["options"]!.AsArray());
        var retry = Run([.. rig.Sent.Select(Deliver), open, choice]);
        Assert.Equal(1, SendIntents(rig, retry, firstId: 3));
        Assert.Equal(Discord, rig.Settings.Current.CallApp);
        Assert.Null(child.LatestStream);
    }

    [Fact]
    public void A_call_app_that_started_TranslationPortal_is_not_ready_after_restarting_under_an_opaque_parent()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        var launcher = rig.Edge.AddProcess(50, 0, 50, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Edge.SetSelfProcess(pid: 1, parentPid: 50, createdAtTicks: 100);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        rig.Settle();
        rig.PageLoaded();
        Assert.False((bool)rig.PageAsksIncoming("on", id: 900)["accepted"]!);
        rig.Settle();
        Assert.Equal("started-translation-portal", (string?)rig.View["incoming"]!["callApp"]!["state"]);

        rig.Edge.RemoveProcess(launcher);
        var parent = rig.Edge.AddProcess(99, 0, null, null, ancestryKnown: false);
        rig.Edge.AddProcess(100, 99, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Settle();
        var page = Run([.. rig.Sent.Select(Deliver)]);
        var banner = page.TextOf("incoming-refusal-items");
        Assert.True(page.IsShown("incoming-refusal"));
        Assert.Contains("started TranslationPortal", banner, StringComparison.Ordinal);
        Assert.Contains("Can't verify this app", banner, StringComparison.Ordinal);
        Assert.Contains("Refresh", banner, StringComparison.Ordinal);
        Assert.DoesNotContain("ready", banner, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);

        rig.Edge.RemoveProcess(parent, notify: false);
        Assert.True((bool)rig.PageAsks(901, "refresh-call-apps")["accepted"]!);
        rig.Settle();
        var refreshed = Run([.. rig.Sent.Select(Deliver)]);
        Assert.Equal("Incoming is ready", refreshed.TextOf("incoming-refusal-title"));
    }

    [Fact]
    public void A_saved_unverified_app_names_the_reason_and_refresh_for_Incoming_and_Listening()
    {
        using var rig = new AppRig();
        rig.Edge.AddProcess(99, 0, null, null, ancestryKnown: false);
        rig.Edge.AddProcess(100, 99, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        Assert.True(rig.Settings.SetListening(true).IsSaved);
        rig.Settle();
        rig.PageLoaded();
        rig.PageAsksIncoming("on", id: 900);
        var incoming = rig.View["incoming"]!;
        Assert.Equal("unverified", (string?)incoming["callApp"]!["state"]);
        foreach (var key in new[] { "setback", "listeningBlocked" })
        {
            var item = Assert.Single(incoming[key]!["items"]!.AsArray(), row => (string?)row!["lack"] == "call-app-unverified");
            Assert.Contains("Can't verify this app", (string?)item!["says"], StringComparison.Ordinal);
            Assert.Contains("Refresh", (string?)item["remedy"], StringComparison.Ordinal);
        }
        var session = Run([.. rig.Sent.Select(Deliver), Click("incoming-summary-call-app")]);
        Assert.Contains("Can't verify this app", session.TextOf("call-app-menu-chosen"), StringComparison.Ordinal);
        var audio = Run([.. rig.Sent.Select(Deliver), Click(OpenAudio)]);
        Assert.Contains("Can't verify this app", audio.TextOf("call-app-status"), StringComparison.Ordinal);
        Assert.True(audio.IsDisabled(Chooser));
        Assert.False(audio.IsDisabled("call-app-refresh"));
        Assert.Empty(rig.Edge.OpenedProcessLoopbacks);
    }

    [Fact]
    public void Steps_use_Discord_menus_only_for_Discord_and_name_any_other_or_no_call_app_in_general_words()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var none = Run([.. rig.Sent.Select(Deliver), Click(OpenAudio)]);
        var noneSteps = Steps(none);
        // The audible two-state routing check tells the virtual microphone from the user's own microphone (N1, G14, G20).
        Assert.Contains("In your call app, choose CABLE Output (VB-Audio Virtual Cable) as the input device. Keep your headphones as the output device.", noneSteps, StringComparison.Ordinal);
        Assert.Contains("Check it: say 'test' in Off, then in Pass-through. Use your call app's mic test or ask a listener: silence first, then your voice.", noneSteps, StringComparison.Ordinal);
        Assert.DoesNotContain("Discord", noneSteps, StringComparison.Ordinal);
        Assert.Equal("CABLE Output (VB-Audio Virtual Cable)", none.TextOf("audio-virtual-mic-name"));

        rig.Edge.AddProcess(100, 0, 200, Teams.Path, Teams.ProductName, Teams.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(Teams).IsSaved);
        rig.Settle();
        var teams = Steps(Run([.. rig.Sent.Select(Deliver), Click(OpenAudio)]));
        Assert.Contains("In Microsoft Teams, choose", teams, StringComparison.Ordinal);
        Assert.Contains("Microsoft Teams's own push-to-talk", teams, StringComparison.Ordinal);
        Assert.Contains("Use Microsoft Teams's mic test or ask a listener", teams, StringComparison.Ordinal);
        Assert.DoesNotContain("Discord", teams, StringComparison.Ordinal);
        Assert.DoesNotContain("User Settings", teams, StringComparison.Ordinal);

        rig.Edge.AddProcess(101, 0, 201, Discord.Path, Discord.ProductName, Discord.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        rig.Settle();
        var discord = Steps(Run([.. rig.Sent.Select(Deliver), Click(OpenAudio)]));
        Assert.Contains("In Discord, choose CABLE Output (VB-Audio Virtual Cable) as the input device.", discord, StringComparison.Ordinal);
        Assert.Contains("User Settings → Voice & Video → Input Device", discord, StringComparison.Ordinal);
        Assert.Contains("User Settings → Voice & Video → Input Mode → Voice Activity", discord, StringComparison.Ordinal);
        Assert.Contains("Use Discord's mic test or ask a listener", discord, StringComparison.Ordinal);
        Assert.DoesNotContain("Teams", discord, StringComparison.Ordinal);

        // Another program at Discord's path keeps its own name in the steps, as the chooser shows it.
        var canary = new CallAppChoice(Discord.Path, "Discord Canary", "Discord Inc.");
        rig.Edge.AddProcess(102, 0, 202, canary.Path, canary.ProductName, canary.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(canary).IsSaved);
        rig.Settle();
        var canarySteps = Steps(Run([.. rig.Sent.Select(Deliver), Click(OpenAudio)]));
        Assert.Contains("In Discord Canary, choose", canarySteps, StringComparison.Ordinal);
        Assert.DoesNotContain("User Settings", canarySteps, StringComparison.Ordinal);
    }

    [Fact]
    public void Choosing_on_Audio_saves_the_call_app_and_Settings_Incoming_has_no_chooser()
    {
        using var rig = new AppRig();
        rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Settle();
        rig.PageLoaded();
        var choose = Run([.. rig.Sent.Select(Deliver), Click(OpenAudio), ChooseOption(Chooser, Discord.Path)]);
        Assert.Equal(1, SendIntents(rig, choose));
        Assert.Equal(Discord, rig.Settings.Current.CallApp);

        var chosen = Run([.. rig.Sent.Select(Deliver), Click(OpenAudio)]);
        Assert.Equal(Discord.Path, chosen.SelectedValues[Chooser]);
        Assert.Equal("Running", chosen.TextOf("call-app-status"));
        var incomingView = chosen.Dom.Split("id=\"incoming-view\"")[1].Split("id=\"audio-devices-view\"")[0];
        Assert.DoesNotContain("call-app-choice", incomingView, StringComparison.Ordinal);
        Assert.Contains("id=\"incoming-voice-volume\"", incomingView, StringComparison.Ordinal);
        Assert.Contains("id=\"listening\"", incomingView, StringComparison.Ordinal);
    }

    [Fact]
    public void Step_three_asks_for_pass_through_which_waits_for_a_missing_microphone_and_otherwise_ends_the_test()
    {
        // A switch that lacks the microphone could only be refused (G21): the check takes no click and says why.
        using (var refused = new AppRig())
        {
            refused.MakeHeadphonesPresent();
            refused.PageLoaded();
            var page = Run([.. refused.Sent.Select(Deliver), Click(OpenAudio), Click(Check)]);
            Assert.Empty(Intents(page));
            Assert.True(page.IsDisabled(Check));
            Assert.Equal("Choose a microphone first.", page.TextOf("call-app-check-feedback"));
            Assert.Equal("off", refused.Mode);
        }

        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        rig.PageSays("""{"type":"intent","id":900,"name":"start-headphone-test","arguments":{}}""");
        rig.WaitForView(view => (bool?)view["headphoneTest"]!["active"] == true);
        var off = Run([.. rig.Sent.Select(Deliver), Click(OpenAudio), Click(Check)]);
        Assert.Equal("Pass-through", off.TextOf("call-app-check-label"));
        Assert.Equal(1, SendIntents(rig, off, firstId: 901));
        rig.WaitForView(view => (string?)view["outgoing"]!["mode"] == "pass-through");
        Assert.False((bool)rig.View["headphoneTest"]!["active"]!);

        var passing = Run([.. rig.Sent.Select(Deliver), Click(OpenAudio)]);
        Assert.True(passing.IsDisabled(Check));
        // The button keeps its words and the state goes to the line below it, so the Off half beside it never moves.
        Assert.Equal("Pass-through", passing.TextOf("call-app-check-label"));
        Assert.Equal("In Pass-through: say 'test'. The call should hear your voice.", passing.TextOf("call-app-check-feedback"));
    }

    [Fact]
    public void Without_VB_CABLE_the_install_remedy_replaces_the_steps_and_the_chooser_stays_usable()
    {
        using var rig = new AppRig(withCable: false);
        rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        rig.Settle();
        rig.PageLoaded();
        var page = Run([.. rig.Sent.Select(Deliver), Click(OpenAudio), ChooseOption(Chooser, Discord.Path)]);
        Assert.True(page.IsHidden("audio-virtual-mic-present-box"));
        Assert.False(page.IsHidden("audio-virtual-mic-missing-box"));
        Assert.Contains("VB-CABLE", page.TextOf("audio-virtual-mic-remedy"), StringComparison.Ordinal);
        Assert.Equal("Missing", page.TextOf("audio-virtual-mic-state"));
        Assert.Equal(1, SendIntents(rig, page));
        Assert.Equal(Discord, rig.Settings.Current.CallApp);
    }

    [Fact]
    public void A_call_app_lack_names_Audio_in_its_remedy_and_banner_button()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        var process = rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        rig.Edge.RemoveProcess(process);
        rig.Settle();
        rig.PageLoaded();
        Assert.False((bool)rig.PageAsksIncoming("on")["accepted"]!);
        rig.Settle();

        var page = Run([.. rig.Sent.Select(Deliver), Click("nav-incoming")]);
        var banner = page.TextOf("incoming-refusal-items");
        Assert.Contains("choose another running program on Audio.", banner, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Open Audio · Discord is not running.\"", banner, StringComparison.Ordinal);
        Assert.DoesNotContain("Settings → Incoming", banner, StringComparison.Ordinal);

        rig.Edge.FailProcessSnapshot = true;
        rig.Edge.RaiseProcessesChanged();
        rig.Settle();
        var unverified = Run([.. rig.Sent.Select(Deliver)]).TextOf("incoming-refusal-items");
        Assert.Contains("Can't verify this app", unverified, StringComparison.Ordinal);
        Assert.Contains("Refresh", unverified, StringComparison.Ordinal);
        Assert.DoesNotContain("running now", unverified, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    public void The_call_app_card_fits_with_a_missing_device_and_a_call_app_not_running(int width, int height, ThemeChoice theme)
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        var microphone = rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        var process = rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        rig.Edge.RemoveProcess(process);
        microphone.Remove();
        rig.Settle();
        rig.PageLoaded();
        var page = RunAtCssViewport(width, height, [
            .. rig.Sent.Select(Deliver), Click(OpenAudio),
            NoHorizontalOverflow(),
            FitsWithoutClipping("#virtual-microphone-card"),
            FitsWithoutClipping("#virtual-microphone-card .steps-list"),
            FitsWithoutClipping("#microphone-device"),
            Reveal(Chooser), WithinViewport(Chooser),
            Reveal("copy-virtual-mic-name"), WithinViewport("copy-virtual-mic-name"),
            Reveal("call-app-step-choose-where"), WithinViewport("call-app-step-choose-where"),
            Reveal("call-app-step-activity-where"), WithinViewport("call-app-step-activity-where"),
            Reveal(Check), WithinViewport(Check),
        ]);
        Assert.Contains("Not running", page.TextOf("call-app-status"), StringComparison.Ordinal);
        Assert.Contains("· not connected", page.TextOf("microphone-choice"), StringComparison.Ordinal);
    }

    private static string Steps(PageRun page) =>
        WebUtility.HtmlDecode(Regex.Replace(page.TextOf("audio-virtual-mic-present-box"), "<[^>]+>", ""));
}
