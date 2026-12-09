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
/// The tray menu over the app's composition on stand-ins, with the window's acts counted: its switches and selections go
/// through Directions and Settings with their sounds and conversation emptying, a refusal brings the window forward once
/// however late it comes, a superseded request does not, Quit switches off with its sounds and closes, and a hidden
/// window's page still releases voicing (A-01, A-20, G11, G16, G18, G21, G24, G30).
/// </summary>
public sealed class TrayIntentsTests
{
    private static readonly AudioFormat Mono16k = new(CapturedBlock.SampleRate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Fact]
    public void Menu_switches_change_the_modes_through_directions_with_their_sounds()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        AddDiscord(app);
        app.PageLoaded();
        using var tray = Tray.Open(app);

        foreach (var (path, sound) in new[]
        {
            (new[] { "Outgoing", "Translating" }, ProductSound.EnteredTranslating),
            (["Outgoing", "Pass-through"], ProductSound.EnteredPassThrough),
            (["Outgoing", "Off"], ProductSound.WentOff),
            (["Incoming on"], ProductSound.IncomingTurnedOn),
            (["Incoming on"], ProductSound.IncomingTurnedOff),
        })
        {
            app.Advance(TimeSpan.FromSeconds(1));
            var cueStart = headphones.FramesHanded;
            tray.Choose(path);
            app.Advance(TimeSpan.FromSeconds(1));
            AssertCue(sound, headphones.Handed[cueStart..]);
        }

        Assert.Equal("off", app.Mode);
        Assert.Equal(0, tray.Forwards);
    }

    [Fact]
    public void Profile_selections_save_and_govern_each_direction_and_empty_the_recent_conversation()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var second = app.Settings.CreateProfile("Mandarin", Language.English, Language.MandarinChinese, "").ProfileId!;
        var first = app.Settings.Current.SelectedProfileId!;
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
        VoiceOneUtterance(app);
        Assert.True(View(app).RecentConversationCount > 0);
        using var tray = Tray.Open(app);

        tray.Choose("Profile", "Mandarin");
        SavedWhen(app, () => app.Settings.Current.SelectedProfileId == second);
        Assert.Equal(0, View(app).RecentConversationCount);
        Assert.Single(app.Sent, text => text.Contains("\"type\":\"conversation-emptied\"", StringComparison.Ordinal));

        tray.Choose("Profile", "Incoming", "Apex – Japanese");
        SavedWhen(app, () => app.Settings.Current.SeparateIncomingProfileId == first);
        Assert.Equal(second, View(app).Profiles.SelectedId);
        Assert.Equal(first, View(app).Profiles.IncomingId);
        Assert.True(Tray.Item(View(app), "Profile", "Incoming", "Apex – Japanese").Checked);

        tray.Choose("Profile", "Incoming", "Same as outgoing");
        SavedWhen(app, () => app.Settings.Current.SeparateIncomingProfileId is null);
        Assert.True(Tray.Item(View(app), "Profile", "Incoming", "Same as outgoing").Checked);
        Assert.Equal(0, tray.Forwards);
    }

    [Fact]
    public void An_immediate_refusal_brings_the_window_forward_once()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Local.SetReady(false);
        using var tray = Tray.Open(app);

        tray.Choose("Outgoing", "Translating");

        Assert.Equal(1, tray.Forwards);
        Assert.Equal("off", app.Mode);
        Assert.Contains("engine", (string)app.View["outgoing"]!["setback"]!.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_refusal_once_preparation_ends_brings_the_window_forward_once()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        using var tray = Tray.Open(app);
        var held = app.Local.HoldPreparation();

        tray.Choose("Outgoing", "Translating");
        Assert.True(View(app).RoutePreparing);
        Assert.Equal(0, tray.Forwards);

        // The microphone goes while the engine prepares: preparation ends in a refusal.
        microphone.Remove();
        app.Settle();
        held.Finish();
        app.Settle();
        app.WindowThread.Drain();

        Assert.Equal(1, tray.Forwards);
        Assert.Equal("off", app.Mode);
    }

    [Fact]
    public void A_call_app_refusing_capture_after_the_switch_was_accepted_brings_the_window_forward()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        AddDiscord(app).RefusesToOpen = true;
        app.PageLoaded();
        using var tray = Tray.Open(app);

        tray.Choose("Incoming on");

        Assert.False(View(app).Incoming.On);
        Assert.Equal(1, tray.Forwards);
    }

    [Fact]
    public void A_request_superseded_before_its_preparation_ends_never_brings_the_window_forward()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        using var tray = Tray.Open(app);
        var held = app.Local.HoldPreparation();

        tray.Choose("Outgoing", "Translating");
        tray.Choose("Outgoing", "Off");
        held.Finish();
        app.Settle();
        app.WindowThread.Drain();
        Assert.False(View(app).RoutePreparing);

        // Settled: a later setback from elsewhere is not the tray's to show.
        Assert.False((bool)app.PageAsksIncoming("on", 20)["accepted"]!);
        app.WindowThread.Drain();
        Assert.Equal(0, tray.Forwards);
        Assert.Equal("off", app.Mode);
    }

    [Fact]
    public void A_refusal_of_one_direction_leaves_the_other_directions_pending_request_watched()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        using var tray = Tray.Open(app);
        var held = app.Local.HoldPreparation();
        tray.Choose("Outgoing", "Translating");

        // No call app is chosen: Incoming is refused at once.
        tray.Choose("Incoming on");
        Assert.Equal(1, tray.Forwards);

        microphone.Remove();
        app.Settle();
        held.Finish();
        app.Settle();

        Assert.Equal(2, tray.Forwards);
        Assert.Equal("off", app.Mode);
    }

    [Fact]
    public void A_separate_incoming_profile_left_alone_can_still_return_to_the_shared_one()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var outgoing = app.Settings.Current.SelectedProfileId!;
        var incoming = app.Settings.CreateProfile("Mandarin", Language.English, Language.MandarinChinese, "").ProfileId!;
        Assert.True(app.Settings.SelectIncomingProfile(incoming).IsSaved);
        Assert.True(app.Settings.DeleteProfile(outgoing).IsSaved);
        app.PageLoaded();

        var view = View(app);

        Assert.Equal(incoming, view.Profiles.IncomingId);
        Assert.False(Tray.Item(view, "Profile", "Incoming", "Same as outgoing").Checked);
    }

    [Theory]
    [InlineData("translating", false, ProductSound.WentOff)]
    [InlineData("off", true, ProductSound.IncomingTurnedOff)]
    public void Quit_from_the_tray_switches_off_with_the_sound_and_then_closes(string outgoing, bool incomingOn, ProductSound sound)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var headphones = app.MakeHeadphonesPresent();
        AddDiscord(app);
        app.PageLoaded();
        if (outgoing != "off")
        {
            Assert.True((bool)app.PageAsks(outgoing, 10)["accepted"]!);
        }

        if (incomingOn)
        {
            Assert.True((bool)app.PageAsksIncoming("on", 11)["accepted"]!);
        }

        app.Advance(TimeSpan.FromSeconds(1));
        using var tray = Tray.Open(app);
        var cueStart = headphones.FramesHanded;

        tray.Choose(TrayMenu.QuitText);
        app.Settle();
        Assert.Equal("off", app.Mode);
        Assert.False((bool)app.View["incoming"]!["on"]!);
        Assert.Equal(0, tray.Closed);
        app.Advance(TimeSpan.FromSeconds(1));
        app.WindowThread.Drain();

        Assert.Equal(1, tray.Closed);
        AssertCue(sound, headphones.Handed[cueStart..]);
        Assert.DoesNotContain(app.Sent, text => text.Contains($"\"type\":\"{QuitIntents.QuestionType}\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Quit_from_the_tray_with_both_directions_off_closes_at_once()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        using var tray = Tray.Open(app);

        tray.Choose(TrayMenu.QuitText);

        Assert.Equal(1, tray.Closed);
    }

    [Fact]
    public void While_the_window_is_hidden_a_held_utterance_is_acknowledged_and_voiced_on_the_virtual_microphone()
    {
        using var app = new AppRig { AcknowledgeEachEntry = true };
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
        app.WindowThread.Run(() => app.Host.WindowVisibilityChanged(false));
        app.Settle();

        VoiceOneUtterance(app);

        Assert.NotEmpty(app.ClipFrames());
        Assert.Equal("voiced", (string?)app.EntriesSent[^1]["outcome"]);
    }

    // Saves run on Settings' own thread and answer once Directions took the new document.
    private static void SavedWhen(AppRig app, Func<bool> saved)
    {
        Assert.True(SpinWait.SpinUntil(saved, EventWait.Limit), "The tray's selection was not saved.");
        app.Settle();
        app.WindowThread.Drain();
    }

    private static void VoiceOneUtterance(AppRig app)
    {
        app.Hold();
        app.Steps.EndRecognize("A");
        app.Steps.EndTranslate("B");
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));
    }

    private static DirectionsView View(AppRig app)
    {
        app.Settle();
        app.WindowThread.Drain();
        DirectionsView? view = null;
        app.WindowThread.Run(() => view = app.Host.LatestView);
        return view!;
    }

    private static StandInProcess AddDiscord(AppRig app)
    {
        var process = app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        app.Settle();
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.Settle();
        return process;
    }

    /// <summary>The tray menu on the window's thread, as the window wires it, with bringing forward and closing counted.</summary>
    private sealed class Tray : IDisposable
    {
        private readonly AppRig app;
        private TrayMenu? menu;
        private int forwards;
        private int closed;

        private Tray(AppRig rig)
        {
            app = rig;
            app.WindowThread.Run(() =>
            {
                menu = new TrayMenu(app.Host, () => forwards++);
                app.Host.TrayViewShown += menu.Show;
                app.Host.Quit.ShowIn(() => { }, () => closed++);
                if (app.Host.LatestView is { } latest)
                {
                    menu.Show(latest);
                }
            });
        }

        public int Forwards
        {
            get
            {
                app.WindowThread.Drain();
                return forwards;
            }
        }

        public int Closed
        {
            get
            {
                app.WindowThread.Drain();
                return closed;
            }
        }

        public static Tray Open(AppRig app) => new(app);

        /// <summary>The item at <paramref name="path"/>: each step a submenu, or a heading whose items follow it.</summary>
        public static TrayMenuItem Item(DirectionsView? view, params string[] path)
        {
            IEnumerable<TrayMenuItem> items = TrayMenu.ItemsFor(view, startWithWindows: null);
            TrayMenuItem? found = null;
            foreach (var text in path)
            {
                found = items.First(item => item.Text == text);
                items = found.Children.Count > 0 ? found.Children : items.SkipWhile(item => item != found).Skip(1);
            }

            return found!;
        }

        /// <summary>Chooses the item at <paramref name="path"/> in the menu as it opens now, and waits until Directions settled it.</summary>
        public void Choose(params string[] path)
        {
            app.Settle();
            app.WindowThread.Drain();
            var item = Item(View(app), path);
            app.WindowThread.Run(() => menu!.Choose(item));
            app.Settle();
            app.WindowThread.Drain();
            app.Settle();
            app.WindowThread.Drain();
        }

        public void Dispose() => app.WindowThread.Run(() =>
        {
            app.Host.TrayViewShown -= menu!.Show;
            menu.Dispose();
        });
    }

}
