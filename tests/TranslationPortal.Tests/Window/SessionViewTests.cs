using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// What the Session view says, through the app's composition on stand-ins and the page's files in headless Edge: what
/// the outgoing direction lacks and what to do about it (G21, the G23/G31 entry), the virtual microphone (G20, P1),
/// and the user's own voice reaching the call (G26).
/// </summary>
public sealed class SessionViewTests
{
    private const string CableMicrophone = "CABLE Output (VB-Audio Virtual Cable)";

    [Fact]
    public void Each_thing_translating_lacks_has_its_own_words_and_its_own_remedy()
    {
        var said = new List<(string Lack, string Says, string Remedy)>
        {
            RefusedFor(rig => Prepare(rig, microphone: false)),
            RefusedFor(rig =>
            {
                Prepare(rig, microphone: false);
                Assert.True(rig.Settings.ChooseMicrophone(new DeviceChoice("usb-7", "USB Microphone")).IsSaved);
            }),
            RefusedFor(rig => Prepare(rig), withCable: false),
            RefusedFor(rig =>
            {
                Prepare(rig);
                rig.Cable!.FailStream();
            }),
            RefusedFor(rig => Prepare(rig, profile: false)),
            RefusedFor(rig => Prepare(rig, engineReady: false)),
            RefusedFor(rig =>
            {
                Prepare(rig);
                Assert.True(rig.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
            }),
            RefusedFor(rig =>
            {
                Prepare(rig);
                rig.Local.SetLanguages(Language.English, Language.MandarinChinese);
            }),
        };

        Assert.Equal(
            ["microphone", "microphone", "virtual-microphone", "virtual-microphone", "profile", "engine-not-ready", "engine-not-ready", "engine-language"],
            said.Select(item => item.Lack));
        Assert.Equal(said.Count, said.Select(item => item.Says).Distinct().Count());
        Assert.Equal(said.Count, said.Select(item => item.Remedy).Distinct().Count());
        Assert.Equal("No microphone is chosen.", said[0].Says);
        Assert.Contains("USB Microphone", said[1].Says, StringComparison.Ordinal);
        Assert.Contains("vb-audio.com/Cable/", said[2].Remedy, StringComparison.Ordinal);
        Assert.Equal($"The virtual microphone, {CableMicrophone}, is not working.", said[3].Says);
        Assert.DoesNotContain("Install", said[3].Remedy, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Gemini", said[6].Says, StringComparison.Ordinal);
    }

    [Fact]
    public void Several_lacks_at_once_are_each_named_in_the_page()
    {
        using var rig = new AppRig();
        Assert.True(rig.Settings.ChooseMicrophone(new DeviceChoice("usb-7", "USB Microphone")).IsSaved);
        rig.PageLoaded();

        rig.Tap(KeyboardKey.F9);
        var page = Run([.. rig.Sent.Select(Deliver)]);

        var items = page.TextOf("refusal-items");
        Assert.Contains("Your microphone, USB Microphone, is not connected or is turned off.", items, StringComparison.Ordinal);
        Assert.Contains("No profile is selected for the outgoing direction.", items, StringComparison.Ordinal);
        Assert.Contains("The local engine is not ready", items, StringComparison.Ordinal);
        Assert.Equal(["off"], page.ModesPressed());
    }

    [Fact]
    public void The_direction_turned_off_when_the_microphone_goes_is_shown_until_a_later_setback_or_a_switch_succeeds()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);

        microphone.Remove();
        rig.Settle();

        Assert.Equal("off", rig.Mode);
        var turnedOff = Run([.. rig.Sent.Select(Deliver)]);
        Assert.False(turnedOff.IsHidden("refusal"));
        Assert.Equal("Translating turned off · the call hears nothing", turnedOff.TextOf("refusal-title"));
        Assert.Contains($"Your microphone, {AppRig.MicrophoneName}, is not connected or is turned off.", turnedOff.TextOf("refusal-items"), StringComparison.Ordinal);

        // Other views change it not: the volume saved, the setback stays.
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.25).IsSaved);
        rig.Settle();
        Assert.Equal("Translating turned off · the call hears nothing", Setback(rig)!["title"]!.GetValue<string>());

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("Translating refused · nothing changed", Setback(rig)!["title"]!.GetValue<string>());

        microphone.Return();
        rig.Settle();
        Assert.Equal("Your microphone was missing; it is there now.", Setback(rig)!["items"]![0]!["says"]!.GetValue<string>());

        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        Assert.Null(Setback(rig));
        Assert.True(Run([.. rig.Sent.Select(Deliver)]).IsHidden("refusal"));
    }

    [Fact]
    public void A_setback_also_names_what_went_missing_since_and_says_to_switch_again_only_once_nothing_is_missing()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent();
        rig.Tap(KeyboardKey.F9);
        microphone.Remove();
        rig.Settle();
        Assert.Equal("off", rig.Mode);
        rig.Local.SetReady(false);
        microphone.Return();
        rig.Settle();

        var items = Setback(rig)!["items"]!.AsArray();
        Assert.Equal(["microphone", "engine-not-ready"], items.Select(item => (string)item!["lack"]!));
        Assert.Equal("Your microphone was missing; it is there now.", (string)items[0]!["says"]!);
        Assert.NotEqual("Switch again.", (string)items[0]!["remedy"]!);
        Assert.Equal("Download the local engine's models in Engines.", (string)items[1]!["remedy"]!);

        rig.Local.SetReady(true);
        rig.Settle();
        Assert.Equal("Switch again.", (string)Assert.Single(Setback(rig)!["items"]!.AsArray())!["remedy"]!);
    }

    [Fact]
    public void The_virtual_microphone_is_shown_by_the_name_windows_gives_it_and_follows_the_cable_while_running()
    {
        using var rig = new AppRig(withCable: false);
        rig.PageLoaded();
        Assert.Equal("No VB-CABLE was found, so there is no virtual microphone.", VirtualMicrophoneSays(rig));

        var playback = rig.Edge.AddVirtualCable(recordingName: "Call microphone (VB-Audio Virtual Cable)");
        rig.Settle();
        var named = Run([.. rig.Sent.Select(Deliver), Click("virtual-microphone-rail")]);
        Assert.True(named.IsShown("audio-devices-view"));
        Assert.Equal("Call microphone (VB-Audio Virtual Cable)", named.TextOf("audio-virtual-mic-name"));
        Assert.True(named.IsHidden("audio-virtual-mic-missing-box"));

        // Listed, but its stream failed: not working, not something to install.
        playback.FailStream();
        rig.Settle();
        Assert.Equal("The virtual microphone, Call microphone (VB-Audio Virtual Cable), is not working.", VirtualMicrophoneSays(rig));
        Assert.DoesNotContain("Install", (string)rig.View["virtualMicrophone"]!["remedy"]!, StringComparison.OrdinalIgnoreCase);

        // The recording side disabled in Windows: still not something to install.
        rig.Edge.CableRecording!.Remove();
        rig.Settle();
        Assert.Equal("VB-CABLE's virtual microphone is not working.", VirtualMicrophoneSays(rig));

        // Neither side listed: VB-CABLE not found, in words that hold for a cable installed but disabled.
        playback.Remove();
        rig.Settle();
        var gone = Run([.. rig.Sent.Select(Deliver), Click("virtual-microphone-rail")]);
        Assert.Equal("No VB-CABLE was found, so there is no virtual microphone.", gone.TextOf("audio-virtual-mic-missing-says"));
        Assert.Contains("If it is installed, turn its devices on in Windows' sound settings.", gone.TextOf("audio-virtual-mic-remedy"), StringComparison.Ordinal);
    }

    [Fact]
    public void While_translating_with_the_original_volume_above_silent_the_page_says_the_own_voice_reaches_the_call_between_holds_too()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.PageLoaded();
        Assert.Contains("call hears nothing", Run([.. rig.Sent.Select(Deliver)]).TextOf("outgoing-now"), StringComparison.Ordinal);

        rig.Tap(KeyboardKey.F9);
        Assert.Contains("your own voice", Run([.. rig.Sent.Select(Deliver)]).TextOf("outgoing-now"), StringComparison.Ordinal);

        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        Assert.True((bool)rig.View["outgoing"]!["carriesOwnVoice"]!);
        Assert.Contains("your own voice", Run([.. rig.Sent.Select(Deliver)]).TextOf("outgoing-now"), StringComparison.Ordinal);
        rig.Advance(TimeSpan.FromMilliseconds(300));
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Advance(TimeSpan.FromMilliseconds(50));
        Assert.True((bool)rig.View["outgoing"]!["carriesOwnVoice"]!);
        var betweenHolds = Run([.. rig.Sent.Select(Deliver), TextInView("outgoing-now")]);
        Assert.Contains("your own voice", betweenHolds.TextOf("outgoing-now"), StringComparison.Ordinal);

        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0).IsSaved);
        rig.Settle();
        Assert.Contains("call hears the translation", Run([.. rig.Sent.Select(Deliver)]).TextOf("outgoing-now"), StringComparison.Ordinal);

        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.Settle();
        Assert.True((bool)rig.View["outgoing"]!["carriesOwnVoice"]!);
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("pass-through", rig.Mode);
        Assert.Contains("call hears your own voice", Run([.. rig.Sent.Select(Deliver)]).TextOf("outgoing-now"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_detector_failure_while_idle_is_visible_and_cancel_allows_quiet_again()
    {
        using var rig = new AppRig();
        var microphone = rig.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(rig.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        rig.PageLoaded();
        rig.Tap(KeyboardKey.F9);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.False(Run([.. rig.Sent.Select(Deliver)]).IsShown("speech-detection-failure"));

        microphone.Feed(Enumerable.Repeat(float.NaN, 1024).ToArray());
        rig.Advance(TimeSpan.FromMilliseconds(100));
        var failure = Run([.. rig.Sent.Select(Deliver), Click("cancel")]);
        Assert.True(failure.IsShown("speech-detection-failure"));
        Assert.Contains("The speech detector could not process microphone audio.", failure.TextOf("speech-detection-failure"),
            StringComparison.Ordinal);
        Assert.Empty(rig.EntriesSent);
        Assert.Empty(rig.Local.Steps);
        Assert.Empty(rig.ClipFrames());

        var cancel = Assert.Single(failure.Posted, message => (string?)JsonNode.Parse(message)?["type"] == "intent");
        Assert.Equal("cancel", (string?)JsonNode.Parse(cancel)?["name"]);
        rig.PageSays(cancel);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal("translating", rig.Mode);
        Assert.False(Run([.. rig.Sent.Select(Deliver)]).IsShown("speech-detection-failure"));
        Assert.Empty(rig.EntriesSent);
    }

    // Everything translating needs but what the check leaves out; the cable is the rig's.
    private static void Prepare(AppRig rig, bool microphone = true, bool profile = true, bool engineReady = true)
    {
        if (microphone)
        {
            rig.Edge.AddMicrophone(AppRig.MicrophoneId, AppRig.MicrophoneName);
            Assert.True(rig.Settings.ChooseMicrophone(new DeviceChoice(AppRig.MicrophoneId, AppRig.MicrophoneName)).IsSaved);
        }

        if (profile)
        {
            var created = rig.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "");
            Assert.True(rig.Settings.SelectProfile(created.ProfileId!).IsSaved);
        }

        rig.Local.SetReady(engineReady);
        rig.Settle();
    }

    // The one thing an F9 switch to translating is refused for, as the page is sent it.
    private static (string Lack, string Says, string Remedy) RefusedFor(Action<AppRig> arrange, bool withCable = true)
    {
        using var rig = new AppRig(withCable: withCable);
        arrange(rig);
        rig.Settle();
        rig.Tap(KeyboardKey.F9);
        var item = Assert.Single(Setback(rig)!["items"]!.AsArray())!;
        return ((string)item["lack"]!, (string)item["says"]!, (string)item["remedy"]!);
    }

    private static JsonNode? Setback(AppRig rig) => rig.View["outgoing"]!["setback"];

    private static string VirtualMicrophoneSays(AppRig rig) => (string)rig.View["virtualMicrophone"]!["says"]!;
}
