using System.Text.RegularExpressions;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.SettingsFilePage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// After a confirmed import, General's Export and import card names what this PC still lacks of what the file chose, as
/// Session's setup list says it, each with a button to the view that fixes it (G31 "named as missing under G21"; "say
/// what changed ... what is still missing on this PC after an import"). Through the composed app and the shipped page.
/// </summary>
public sealed partial class ImportLacksPageTests : IDisposable
{
    private const string LongMicrophone = "Studio Condenser Microphone with a Very Long Name (USB Audio Interface, Second Generation)";
    private const string LongHeadphones = "Wireless Over-Ear Headphones with an Equally Long Name (Bluetooth Hands-Free Profile)";
    private const string CallAppPath = @"C:\Apps\Discord\Discord.exe";
    private static readonly CallAppChoice Discord = new(CallAppPath, "Discord", "Discord Inc.");
    private readonly ScratchFolder elsewhere = new();
    private readonly ScratchFolder otherPc = new();

    public void Dispose()
    {
        elsewhere.Dispose();
        otherPc.Dispose();
    }

    [Fact]
    public void Each_lack_the_file_brings_is_a_line_to_its_fixing_view_and_a_stored_key_removes_only_its_line()
    {
        using var app = ReadyApp();
        // A transcript entry, held in the recent conversation; its first revision, still awaiting an outcome, later keeps
        // the dock beside General: a strip at 800 px wide, a column at 1280. Its id is one the page's own intents never
        // reach, since the rig waits for an answer by id.
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        app.Hold();
        app.Steps.EndRecognize("こんにちは");
        app.Steps.EndTranslate("Hello there.");
        app.Steps.EndSynthesize();
        app.Acknowledge(1);
        app.Advance(TimeSpan.FromSeconds(1));
        var source = SettingsStore.Open(otherPc.Path);
        Assert.True(source.CreateProfile("Apex", Language.Japanese, Language.English, "").IsSaved);
        Assert.True(source.ChooseEngine(EngineName.Gemini).IsSaved);
        Assert.True(source.ChooseMicrophone(new DeviceChoice("elsewhere-microphone", LongMicrophone)).IsSaved);
        Assert.True(source.ChooseHeadphones(new DeviceChoice("elsewhere-headphones", LongHeadphones)).IsSaved);
        Assert.True(source.ChooseCallApp(Discord).IsSaved);
        app.FileNaming.NamedFileToRead = elsewhere.File("moved.tpsettings");
        Assert.True(source.Export(app.FileNaming.NamedFileToRead).IsSaved);

        var confirmed = Imported(app, out var shown);

        // The voiced utterance was in the recent conversation, and the file's profile governs now: both are said, in one toast.
        Assert.Equal(["Conversation memory cleared · Everything saved was replaced with moved.tpsettings."], ToastsShown(shown));
        Assert.False(shown.IsHidden("import-lacks"));
        Assert.Equal(["engine", "devices", "call-app"], Lines(shown));
        var says = shown.TextOf("import-lacks");
        Assert.Contains("Microphone: " + LongMicrophone + " is not connected", says, StringComparison.Ordinal);
        Assert.Contains("Headphones: " + LongHeadphones + " is not connected", says, StringComparison.Ordinal);
        Assert.Contains("Discord is not running", says, StringComparison.Ordinal);
        Assert.True(shown.IsHidden("file-feedback"));
        foreach (var (line, view) in new[] { ("devices", "audio-devices-view"), ("engine", "engines-view"), ("call-app", "audio-devices-view") })
        {
            Assert.False(Run([.. confirmed, Click("import-lack-" + line)]).IsHidden(view));
        }

        // The call app's line lands on Audio's call-app card itself, even in the smallest window where it starts below.
        var landed = RunAtCssViewport(800, 580, [.. confirmed, Click("import-lack-call-app"), WithinViewport("call-app-choice")]);
        Assert.False(landed.IsHidden("audio-devices-view"));

        // Each line follows the views: storing Gemini's key makes the engine ready and takes only its line away.
        var beforeKey = app.Sent.Count;
        app.Gemini.SetReady(true);
        app.Settle();
        PageStep[] keyed = [.. confirmed, .. app.Sent.Skip(beforeKey).Select(Deliver)];
        Assert.Equal(["devices", "call-app"], Lines(Run(keyed)));

        // The lines stand until dismissed or until the next export or import starts.
        Assert.True(Run([.. keyed, PointerClick("#import-lacks .message-close")]).IsHidden("import-lacks"));
        Assert.True(Run([.. keyed, Click("export-settings")]).IsHidden("import-lacks"));
        Assert.True(Run([.. keyed, Click("import-settings")]).IsHidden("import-lacks"));

        // Fit: with every line showing and the dock beside General, nothing overflows sideways and each button is whole in
        // the pane or brought there by its one scroll.
        var pending = app.EntriesSent.First(entry => entry["outcome"] is null).DeepClone();
        pending["number"] = 99;
        PageStep[] docked = [.. confirmed, Deliver(pending.ToJsonString())];
        foreach (var (width, height) in new[] { (800, 580), (1280, 800) })
        {
            var fitted = RunAtCssViewport(width, height, [
                .. docked,
                NoHorizontalOverflow(),
                FitsWithoutClipping("#import-lacks, #import-lacks li, #import-lacks .import-lack-words"),
                Reveal("import-lack-devices"), WithinViewport("import-lack-devices"),
                Reveal("import-lack-engine"), WithinViewport("import-lack-engine"),
                Reveal("import-lack-call-app"), WithinViewport("import-lack-call-app"),
                Reveal("import-lacks"),
            ]);
            Assert.False(fitted.IsHidden("live-transcript-dock"));
        }
    }

    [Theory]
    [InlineData("none")]
    [InlineData("not-running")]
    [InlineData("unverified")]
    [InlineData("started-translation-portal")]
    public void A_call_app_line_comes_only_from_a_chosen_call_app_the_incoming_direction_lacks(string callApp)
    {
        using var app = ReadyApp();
        if (callApp != "none")
        {
            Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        }

        app.FileNaming.NamedFileToRead = elsewhere.File("own.tpsettings");
        Assert.True(app.Settings.Export(app.FileNaming.NamedFileToRead).IsSaved);
        Assert.True(app.Settings.ChooseCallApp(null).IsSaved);
        if (callApp == "started-translation-portal")
        {
            app.Edge.AddProcess(50, 0, 50, Discord.Path, Discord.ProductName, Discord.CompanyName);
            app.Edge.SetSelfProcess(pid: 1, parentPid: 50, createdAtTicks: 100);
        }
        else if (callApp == "unverified")
        {
            app.Edge.AddProcess(50, 0, null, null, ancestryKnown: false);
            app.Edge.AddProcess(51, 50, 60, Discord.Path, Discord.ProductName, Discord.CompanyName);
        }

        app.Settle();
        var confirmed = Imported(app, out _);
        // The call app's presence can reach the view after the import's answer; the lines follow every view.
        var answeredAt = app.Sent.Count;
        app.WaitForView(view => (string?)view["incoming"]!["callApp"]!["state"] == (callApp == "none" ? null : callApp));
        var shown = Run([.. confirmed, .. app.Sent.Skip(answeredAt).Select(Deliver)]);

        Assert.Equal(["Everything saved was replaced with own.tpsettings."], ToastsShown(shown));
        if (callApp == "none")
        {
            // An import that lacks nothing shows only its confirmation.
            Assert.True(shown.IsHidden("import-lacks"));
            Assert.Empty(Lines(shown));
            return;
        }

        Assert.Equal(["call-app"], Lines(shown));
        Assert.Contains(callApp switch
        {
            "unverified" => "Discord · Can't verify this app · Refresh on Audio",
            "not-running" => "Discord is not running",
            _ => "Discord started TranslationPortal",
        }, shown.TextOf("import-lacks"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_choosing_Windows_defaults_on_a_PC_whose_defaults_cannot_serve_names_each_cause_on_its_line()
    {
        using var app = ReadyApp();
        app.Edge.SetDefault(EndpointFlow.Render, app.Cable);
        var source = SettingsStore.Open(otherPc.Path);
        Assert.True(source.ChooseMicrophone(DeviceChoice.WindowsDefault).IsSaved);
        Assert.True(source.ChooseHeadphones(DeviceChoice.WindowsDefault).IsSaved);
        app.FileNaming.NamedFileToRead = elsewhere.File("defaults.tpsettings");
        Assert.True(source.Export(app.FileNaming.NamedFileToRead).IsSaved);

        Imported(app, out var shown);

        Assert.Equal(DeviceChoice.WindowsDefault, app.Settings.Current.Microphone);
        Assert.Contains("devices", Lines(shown));
        var says = shown.TextOf("import-lacks");
        Assert.Contains("Microphone: Windows has no default microphone.", says, StringComparison.Ordinal);
        Assert.Contains("Headphones: Windows' default playback device is VB-CABLE", says, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_bringing_a_Korean_profile_under_the_local_engine_names_Korean_and_the_engine_offering_it()
    {
        using var app = ReadyApp();
        app.Gemini.SetLanguages(Enum.GetValues<Language>());
        app.Gemini.SetReady(true);
        var source = SettingsStore.Open(otherPc.Path);
        var korean = source.CreateProfile("Seoul friends", Language.Korean, Language.English, "");
        Assert.True(source.SelectProfile(korean.ProfileId!).IsSaved);
        app.FileNaming.NamedFileToRead = elsewhere.File("korean.tpsettings");
        Assert.True(source.Export(app.FileNaming.NamedFileToRead).IsSaved);

        var confirmed = Imported(app, out var shown);

        Assert.Equal("engine", Lines(shown)[0]);
        Assert.Contains("Local engine lacks Korean · Gemini offers it", shown.TextOf("import-lacks"), StringComparison.Ordinal);
        Assert.Equal("Engines", shown.TextOf("import-lack-engine"));
        // With Gemini's key stored as the card learns it, the line lands on Gemini's Select.
        var keyStored = EngineMessages.CloudKey(EngineName.Gemini, GeminiKeyStatus.Saved("synthetic-import-key-H4T8", true), false, null);
        var landed = RunAtCssViewport(800, 580, [.. confirmed, Deliver(keyStored), Click("import-lack-engine"), WithinViewport("select-gemini")]);
        Assert.False(landed.IsHidden("engines-view"));
    }

    private static AppRig ReadyApp()
    {
        var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        return app;
    }

    private static PageStep[] Imported(AppRig app, out PageRun shown)
    {
        var (asked, _) = Ask(app, [InstallPageTimers(), Click("nav-general"), Click("import-settings")], SettingsFileIntents.ImportName, accepted: true);
        (var confirmed, shown) = Ask(app, [.. asked, Click("confirm-import")], SettingsImportIntents.ConfirmName, accepted: true);
        return confirmed;
    }

    private static string[] Lines(PageRun run) => [.. LineTag().Matches(run.Dom).Select(match => match.Groups[1].Value)];

    [GeneratedRegex(@"<li data-line=""([^""]+)""")]
    private static partial Regex LineTag();
}
