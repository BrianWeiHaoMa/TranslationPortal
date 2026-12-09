using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Windows' default as the microphone or headphones, through the composition and the page (Composition Audio, presence;
/// G21, G30, G31, G33): chosen only by the user, followed live, missing with its own cause and remedy where the window
/// names what is missing, and both chosen at once from Session's setup list.
/// </summary>
public sealed class WindowsDefaultDevicesTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void While_translating_a_held_sentence_carries_on_across_a_move_of_Windows_default_microphone_and_the_mode_stays_on()
    {
        using var app = Translating(out var first);
        var second = app.Edge.AddMicrophone("mic-2", "Desk Microphone", StandInAudioEdge.Stereo48k);
        second.Sound = _ => 0.25f;

        app.Keyboard.Down(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(300));
        app.Edge.SetDefault(EndpointFlow.Capture, second);
        app.Advance(TimeSpan.FromMilliseconds(300));
        app.Keyboard.Up(KeyboardKey.F8);
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(50));

        Assert.Equal("translating", app.Mode);
        Assert.True(second.Stream!.IsRunning);
        Assert.False(first.Stream!.IsRunning);
        var heard = app.Steps.EndRecognize("右に敵が二人いる").Samples;
        Assert.Contains(heard, sample => Math.Abs(sample - 0.125f) < 0.01f);
        Assert.Contains(heard, sample => Math.Abs(sample - 0.25f) < 0.01f);
    }

    [Theory]
    [InlineData(false, "Windows has no default microphone.")]
    [InlineData(true, "Windows' default microphone is VB-CABLE, which TranslationPortal never uses as your own device.")]
    public void Windows_naming_no_usable_default_microphone_turns_translating_off_with_the_warning_and_says_why(bool cable, string says)
    {
        using var app = Translating(out _);
        var headphones = app.MakeHeadphonesPresent();
        app.Advance(Second);
        var start = headphones.FramesHanded;

        app.Edge.SetDefault(EndpointFlow.Capture, cable ? app.Edge.CableRecording : null);
        app.Advance(Second);

        Assert.Equal("off", app.Mode);
        var setback = app.View["outgoing"]!["setback"]!;
        Assert.Contains(says, setback["items"]!.AsArray().Select(item => (string?)item!["says"]));
        Assert.Equal(says, (string?)app.View["microphone"]!["windowsDefault"]!["says"]);
        HeardCues.AssertCue(ProductSound.Warning, headphones.Handed[start..]);
        Assert.DoesNotContain(app.Edge.Opened, id => id == "cable-recording");
    }

    [Fact]
    public void A_default_microphone_whose_stream_will_not_open_is_named_as_not_working()
    {
        using var app = new AppRig();
        var microphone = app.Edge.AddMicrophone("mic-1", "Headset Microphone");
        microphone.RefusesToOpen = true;
        app.Edge.SetDefault(EndpointFlow.Capture, microphone);
        Assert.True(app.Settings.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
        app.PageLoaded();
        // Audio's chooser keeps the microphone's stream open while the outgoing direction is off.
        app.PageShowsMicrophoneChooser(1);
        app.Settle();
        app.Settle();

        var device = app.View["microphone"]!;
        Assert.False((bool)device["present"]!);
        Assert.Equal("Windows' default microphone, Headset Microphone, is not working.", (string?)device["windowsDefault"]!["says"]);
    }

    [Fact]
    public void The_test_sound_plays_and_the_level_moves_on_Windows_defaults()
    {
        using var app = new AppRig();
        var microphone = app.Edge.AddMicrophone("mic-1", "Headset Microphone");
        microphone.Sound = _ => 0.5f;
        var headphones = app.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        app.Edge.SetDefault(EndpointFlow.Capture, microphone);
        app.Edge.SetDefault(EndpointFlow.Render, headphones);
        Assert.True(app.Settings.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
        Assert.True(app.Settings.ChooseHeadphones(DeviceChoice.WindowsDefault).IsSaved);
        app.PageLoaded();
        app.PageShowsMicrophoneChooser(1);
        app.Advance(Second);

        Assert.Contains(app.MicrophoneLevelsSent, level => (double)level["peak"]! > 0.4);
        var start = headphones.FramesHanded;
        Assert.True((bool)app.PageAsks(900, "play-headphone-test")["accepted"]!);
        app.Advance(Second);
        HeardCues.AssertCue(ProductSound.HeadphonesTest, headphones.Handed[start..]);
    }

    [Fact]
    public void The_pickers_offer_Windows_default_naming_its_device_and_choosing_it_saves_no_device()
    {
        using var app = new AppRig();
        var microphone = app.Edge.AddMicrophone("mic-1", "Headset Microphone");
        app.Edge.AddMicrophone("mic-2", "Desk Microphone");
        app.Edge.SetDefault(EndpointFlow.Capture, microphone);
        app.PageLoaded();
        // Audio's chooser keeps the microphone's stream open while the outgoing direction is off.
        app.PageShowsMicrophoneChooser(1);
        app.Settle();
        PageStep[] choose = [.. app.Sent.Select(Deliver), Click("nav-audio-devices"), ChooseOption("microphone-choice", "windows-default")];

        var asked = Run(choose);
        Assert.Equal("Windows default (now: Headset Microphone)", asked.TextOf("microphone-windows-default"));
        var ask = Assert.Single(Posts(asked, "intent"));
        Assert.Equal("choose-microphone", (string?)ask["name"]);
        Assert.Equal("true", (string?)ask["arguments"]!["windowsDefault"]);

        var start = app.Sent.Count;
        app.PageSays(ask.ToJsonString());
        app.Settle();
        var saved = Run([.. choose, .. app.Sent.Skip(start).Select(Deliver)]);

        Assert.Equal(DeviceChoice.WindowsDefault, app.Settings.Current.Microphone);
        Assert.Equal("windows-default", saved.SelectedValues["microphone-choice"]);
        Assert.Equal("Connected", saved.TextOf("microphone-status"));
        Assert.True(microphone.Stream!.IsRunning);
    }

    [Theory]
    [InlineData(false, "Windows has no default playback device.")]
    [InlineData(true, "Windows' default playback device is VB-CABLE, which TranslationPortal never uses as your own device.")]
    public void Imported_or_chosen_with_no_usable_default_the_choice_stays_shown_in_red_with_its_cause_on_Audio_and_Session(bool cable, string says)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        if (cable)
        {
            app.Edge.SetDefault(EndpointFlow.Render, app.Cable);
        }

        Assert.True(app.Settings.ChooseHeadphones(DeviceChoice.WindowsDefault).IsSaved);
        app.PageLoaded();
        app.Settle();
        var initial = app.Sent.Select(Deliver).ToArray();

        var audio = Run([.. initial, Click("nav-audio-devices")]);
        Assert.Equal("windows-default", audio.SelectedValues["headphones-choice"]);
        Assert.Equal("Windows default (none usable now)", audio.TextOf("headphones-windows-default"));
        Assert.Equal("Missing", audio.TextOf("headphones-status"));
        Assert.StartsWith(says, audio.TextOf("headphones-missing-hint"), StringComparison.Ordinal);

        var session = Run(initial);
        Assert.Contains("Headphones: " + says, session.TextOf("setup-devices-state"), StringComparison.Ordinal);

        var device = app.View["headphones"]!;
        Assert.Equal(says, (string?)device["windowsDefault"]!["says"]);
    }

    [Fact]
    public void Use_Windows_defaults_appears_while_neither_device_is_chosen_and_chooses_both_in_one_save()
    {
        using var app = new AppRig();
        var microphone = app.Edge.AddMicrophone("mic-1", "Headset Microphone");
        var headphones = app.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        app.Edge.SetDefault(EndpointFlow.Capture, microphone);
        app.Edge.SetDefault(EndpointFlow.Render, headphones);
        var saves = new List<SettingsDocument>();
        using var _ = app.Settings.Subscribe(saves.Add);
        saves.Clear();
        app.PageLoaded();
        // Audio's chooser keeps the microphone's stream open while the outgoing direction is off.
        app.PageShowsMicrophoneChooser(1);
        app.Settle();
        app.Settle();
        PageStep[] click = [.. app.Sent.Select(Deliver), Click("use-windows-default-devices")];

        var page = Run(click);
        Assert.True(page.IsShown("use-windows-default-devices"));
        var ask = Assert.Single(Posts(page, "intent"));
        Assert.Equal("use-windows-default-devices", (string?)ask["name"]);
        var start = app.Sent.Count;
        app.PageSays(ask.ToJsonString());
        app.Settle();

        var saved = Assert.Single(saves);
        Assert.Equal(DeviceChoice.WindowsDefault, saved.Microphone);
        Assert.Equal(DeviceChoice.WindowsDefault, saved.Headphones);
        Assert.True(microphone.Stream!.IsRunning);
        Assert.True(headphones.Stream!.IsRunning);
        var after = Run([.. click, .. app.Sent.Skip(start).Select(Deliver)]);
        Assert.False(after.IsShown("use-windows-default-devices"));
        Assert.Contains("Ready", after.TextOf("setup-devices-state"), StringComparison.Ordinal);
    }

    [Fact]
    public void With_nothing_listed_Windows_default_can_still_be_chosen()
    {
        using var app = new AppRig();
        app.PageLoaded();
        app.Settle();

        var page = Run([.. app.Sent.Select(Deliver), Click("nav-audio-devices"), ChooseOption("microphone-choice", "windows-default")]);

        Assert.Contains("No microphones found", page.TextOf("microphone-choice"), StringComparison.Ordinal);
        var ask = Assert.Single(Posts(page, "intent"));
        Assert.Equal("true", (string?)ask["arguments"]!["windowsDefault"]);
    }

    [Fact]
    public void Use_Windows_defaults_clicked_twice_asks_once_until_answered()
    {
        using var app = new AppRig();
        var microphone = app.Edge.AddMicrophone("mic-1", "Headset Microphone");
        var headphones = app.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        app.Edge.SetDefault(EndpointFlow.Capture, microphone);
        app.Edge.SetDefault(EndpointFlow.Render, headphones);
        app.PageLoaded();
        app.Settle();

        var page = Run([.. app.Sent.Select(Deliver), Click("use-windows-default-devices"), Click("use-windows-default-devices")]);

        Assert.Single(Posts(page, "intent"), post => (string?)post["name"] == "use-windows-default-devices");
    }

    [Fact]
    public void Use_Windows_defaults_is_refused_once_a_device_is_chosen_or_a_default_is_VB_CABLE_and_changes_nothing()
    {
        using var app = new AppRig();
        var microphone = app.Edge.AddMicrophone("mic-1", "Headset Microphone");
        var headphones = app.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
        app.Edge.SetDefault(EndpointFlow.Capture, microphone);
        app.Edge.SetDefault(EndpointFlow.Render, app.Cable);
        app.PageLoaded();
        app.Settle();
        Assert.False(Run(app.Sent.Select(Deliver).ToArray()).IsShown("use-windows-default-devices"));

        Assert.False((bool)app.PageAsks(900, "use-windows-default-devices")["accepted"]!);
        Assert.Null(app.Settings.Current.Microphone);
        Assert.Null(app.Settings.Current.Headphones);

        app.Edge.SetDefault(EndpointFlow.Render, headphones);
        var mine = new DeviceChoice("mic-1", "Headset Microphone");
        Assert.True(app.Settings.ChooseMicrophone(mine).IsSaved);
        app.Settle();
        Assert.False(Run(app.Sent.Select(Deliver).ToArray()).IsShown("use-windows-default-devices"));
        Assert.False((bool)app.PageAsks(901, "use-windows-default-devices")["accepted"]!);
        Assert.Equal(mine, app.Settings.Current.Microphone);
        Assert.Null(app.Settings.Current.Headphones);
    }

    private static IEnumerable<JsonObject> Posts(PageRun page, string type) =>
        page.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(post => (string?)post["type"] == type);

    // Windows' default microphone chosen and sounding, a profile selected, the local engine ready, the mode sounds
    // silenced so only the warning plays, and the direction translating.
    private static AppRig Translating(out StandInEndpoint microphone)
    {
        var app = new AppRig { AcknowledgeEachEntry = true };
        microphone = app.Edge.AddMicrophone("mic-1", "Headset Microphone", StandInAudioEdge.Stereo48k);
        microphone.Sound = _ => 0.125f;
        app.Edge.SetDefault(EndpointFlow.Capture, microphone);
        Assert.True(app.Settings.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
        var created = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "");
        Assert.True(app.Settings.SelectProfile(created.ProfileId!).IsSaved);
        app.Local.SetReady(true);
        Assert.True(app.Settings.SetModeSoundsSilenced(true).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
        return app;
    }
}
