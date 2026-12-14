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

    [Fact]
    public void Steps_use_Discord_menus_only_for_Discord_and_name_any_other_or_no_call_app_in_general_words()
    {
        using var rig = new AppRig();
        rig.PageLoaded();
        var none = Run([.. rig.Sent.Select(Deliver), Click(OpenAudio)]);
        var noneSteps = Steps(none);
        // The audible check (INTENT A-93: "Audio's routing check gains a version a person can hear (say \"test\" in Off, then
        // in Pass-through)"; PO-1 carries "leave headphones as output" into the same instruction).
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
        // The button keeps its words and the state goes to the line beside it, so the Off half beside it never moves
        // (INTENT A-93: Audio's check is "say \"test\" in Off, then in Pass-through"; review policy: no layout shift).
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
