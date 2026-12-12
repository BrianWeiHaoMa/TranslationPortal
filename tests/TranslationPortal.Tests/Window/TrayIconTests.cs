using System.Windows.Forms;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The notification-area icon's look and tooltip, from the views the app's composition on stand-ins sends the window:
/// the modes, an active setback only, the governing profiles or the local models loading, within Windows' tooltip limit
/// (G5, G6, G13, G21).
/// </summary>
public sealed class TrayIconTests
{
    private static readonly AudioFormat Mono16k = new(CapturedBlock.SampleRate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    [Fact]
    public void A_fresh_run_in_off_shows_the_plain_glyph_even_with_nothing_set_up()
    {
        using var app = new AppRig();
        app.PageLoaded();

        var view = View(app);

        Assert.NotEqual(OutgoingLacks.None, view.TranslatingLacks);
        Assert.Equal(new TrayLook(OutgoingMode.Off, false, false), TrayIcon.LookFor(view));
        Assert.StartsWith("TranslationPortal\nOutgoing: Off · Incoming: Off\n", TrayIcon.Tooltip(view), StringComparison.Ordinal);
    }

    [Fact]
    public void The_glyph_follows_each_outgoing_mode_and_incoming()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        AddDiscord(app);
        app.PageLoaded();

        Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);
        Assert.Equal(new TrayLook(OutgoingMode.PassThrough, false, false), TrayIcon.LookFor(View(app)));
        Assert.True((bool)app.PageAsks("translating", 11)["accepted"]!);
        Assert.Equal(new TrayLook(OutgoingMode.Translating, false, false), TrayIcon.LookFor(View(app)));
        Assert.True((bool)app.PageAsksIncoming("on", 12)["accepted"]!);
        var view = View(app);
        Assert.Equal(new TrayLook(OutgoingMode.Translating, true, false), TrayIcon.LookFor(view));
        Assert.Equal("TranslationPortal\nOutgoing: Translating · Incoming: On\nProfile: Apex – Japanese", TrayIcon.Tooltip(view));
    }

    [Fact]
    public void A_refusal_or_a_loss_shows_the_warning_until_what_it_lacked_returns_or_a_switch_succeeds()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();

        app.Local.SetReady(false);
        Assert.False((bool)app.PageAsks("translating", 10)["accepted"]!);
        Assert.True(TrayIcon.LookFor(View(app)).Warning);
        app.Local.SetReady(true);
        Assert.False(TrayIcon.LookFor(View(app)).Warning);

        Assert.True((bool)app.PageAsks("translating", 11)["accepted"]!);
        app.Local.SetReady(false);
        var lost = View(app);
        Assert.Equal(OutgoingMode.Off, lost.Mode);
        Assert.True(TrayIcon.LookFor(lost).Warning);
        Assert.True((bool)app.PageAsks("pass-through", 12)["accepted"]!);
        Assert.Equal(new TrayLook(OutgoingMode.PassThrough, false, false), TrayIcon.LookFor(View(app)));
    }

    [Fact]
    public void The_warning_stays_while_anything_still_stands_between_the_user_and_the_mode()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Local.SetReady(false);
        Assert.False((bool)app.PageAsks("translating", 10)["accepted"]!);

        app.Cable!.Remove();
        app.Settle();
        app.Local.SetReady(true);

        var view = View(app);
        Assert.Equal(OutgoingLacks.VirtualMicrophone, view.TranslatingLacks);
        Assert.True(TrayIcon.LookFor(view).Warning);
    }

    [Fact]
    public void A_call_app_that_refused_capture_shows_the_warning()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        var process = AddDiscord(app);
        process.RefusesToOpen = true;
        app.PageLoaded();

        app.PageAsksIncoming("on", 10);

        var view = View(app);
        Assert.False(view.Incoming.On);
        Assert.True(TrayIcon.LookFor(view).Warning);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(40)]
    [InlineData(200)]
    public void Every_tooltip_fits_windows_limit_without_splitting_a_character_or_losing_the_modes(int length)
    {
        const string head = "TranslationPortal\nOutgoing: Pass-through · Incoming: On";
        foreach (var offset in Enumerable.Range(0, 3))
        {
            var tail = new string('a', offset) + string.Concat(Enumerable.Repeat("😀", length));

            var text = TrayIcon.Fit(head, tail);

            Assert.True(text.Length <= TrayIcon.TextLimit, $"{text.Length} code units.");
            Assert.StartsWith(head + "\n", text, StringComparison.Ordinal);
            for (var index = 0; index < text.Length; index++)
            {
                Assert.False(char.IsHighSurrogate(text[index]) && (index + 1 == text.Length || !char.IsLowSurrogate(text[index + 1])),
                    $"A lone high surrogate at {index}.");
                Assert.False(char.IsLowSurrogate(text[index]) && (index == 0 || !char.IsHighSurrogate(text[index - 1])),
                    $"A lone low surrogate at {index}.");
            }
        }
    }

    [Fact]
    public void Long_separate_profile_names_are_cut_to_a_tooltip_windows_accepts()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var name = string.Concat(Enumerable.Repeat("北京🙂", 30));
        var incoming = app.Settings.CreateProfile(name, Language.English, Language.MandarinChinese, "");
        Assert.True(app.Settings.SelectIncomingProfile(incoming.ProfileId).IsSaved);
        app.PageLoaded();
        var view = View(app);

        var text = TrayIcon.Tooltip(view);

        Assert.True(text.Length <= TrayIcon.TextLimit);
        Assert.StartsWith("TranslationPortal\nOutgoing: Off · Incoming: Off\nProfiles: Apex – Japanese · Incoming: 北京", text, StringComparison.Ordinal);
        Assert.EndsWith("…", text, StringComparison.Ordinal);
        WindowCall.RunOnSta(() =>
        {
            using var menu = new ContextMenuStrip();
            using var tray = new TrayIcon(menu, () => { }, () => { });
            tray.Show(view);
            Assert.Equal(text, tray.Text);
        });
    }

    [Fact]
    public void The_tooltip_says_local_models_are_loading_while_a_route_or_the_selection_prepares()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();

        var route = app.Local.HoldPreparation();
        Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
        var preparing = View(app);
        Assert.True(preparing.LocalModelsPreparing);
        Assert.EndsWith("\n" + TrayIcon.LoadingModels, TrayIcon.Tooltip(preparing), StringComparison.Ordinal);
        route.Finish();
        app.WaitForView(view => (string)view["outgoing"]!["mode"]! == "translating");
        Assert.False(View(app).LocalModelsPreparing);

        Assert.True((bool)app.PageAsks("off", 11)["accepted"]!);
        app.Gemini.SetReady(true);
        app.PageChoosesEngine(EngineName.Gemini, 12);
        app.Settle();
        var selection = app.Local.HoldPreparation();
        app.PageChoosesEngine(EngineName.Local, 13);
        Assert.True(View(app).LocalModelsPreparing);
        selection.Finish();
        app.Settle();
        Assert.False(View(app).LocalModelsPreparing);
    }

    [Fact]
    public void After_an_idle_release_preparing_the_same_engine_again_says_local_models_are_loading()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", 10)["accepted"]!);
        Assert.True((bool)app.PageAsks("pass-through", 11)["accepted"]!);
        app.Clock.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));
        app.Settle();

        var held = app.Local.HoldPreparation();
        Assert.True((bool)app.PageAsks("translating", 12)["accepted"]!);

        var view = View(app);
        Assert.Equal(EngineName.Local, view.Engine);
        Assert.True(view.LocalModelsPreparing);
        Assert.EndsWith(TrayIcon.LoadingModels, TrayIcon.Tooltip(view), StringComparison.Ordinal);
        held.Finish();
    }

    [Fact]
    public void Each_replaced_glyph_is_disposed_and_an_unchanged_look_keeps_its_glyph()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        var off = View(app);
        Assert.True((bool)app.PageAsks("pass-through", 10)["accepted"]!);
        var passThrough = View(app);

        WindowCall.RunOnSta(() =>
        {
            using var menu = new ContextMenuStrip();
            var tray = new TrayIcon(menu, () => { }, () => { });
            var first = tray.ShownIcon;
            tray.Show(off);
            Assert.Same(first, tray.ShownIcon);

            tray.Show(passThrough);
            var second = tray.ShownIcon;
            Assert.NotSame(first, second);
            Assert.Throws<ObjectDisposedException>(() => first.Handle);
            Assert.NotEqual(nint.Zero, second.Handle);

            tray.Dispose();
            Assert.Throws<ObjectDisposedException>(() => second.Handle);
        });
    }

    [Fact]
    public void Left_press_click_and_double_click_invoke_only_their_left_button_handlers()
    {
        WindowCall.RunOnSta(() =>
        {
            var pressed = 0;
            var clicked = 0;
            var doubleClicked = 0;
            using var menu = new ContextMenuStrip();
            using var tray = new TrayIcon(menu, () => pressed++, () => clicked++, () => doubleClicked++);

            tray.HandleMouseDown(MouseButtons.Right);
            tray.HandleMouseClick(MouseButtons.Right);
            tray.HandleMouseDoubleClick(MouseButtons.Right);
            Assert.Equal((0, 0, 0), (pressed, clicked, doubleClicked));

            tray.HandleMouseDown(MouseButtons.Left);
            tray.HandleMouseClick(MouseButtons.Left);
            tray.HandleMouseDoubleClick(MouseButtons.Left);
            Assert.Equal((1, 1, 1), (pressed, clicked, doubleClicked));
        });

        var source = File.ReadAllText(Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "TrayIcon.cs"));
        Assert.Contains("notifyIcon.MouseDown +=", source, StringComparison.Ordinal);
        Assert.Contains("notifyIcon.MouseClick +=", source, StringComparison.Ordinal);
        Assert.Contains("notifyIcon.MouseDoubleClick +=", source, StringComparison.Ordinal);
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

}
