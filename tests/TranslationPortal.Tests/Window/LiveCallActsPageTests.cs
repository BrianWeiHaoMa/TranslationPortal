using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;
using static TranslationPortal.Tests.Support.SettingsFilePage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// An act that would change a live call says so in the question it asks, before the confirming click: removing the
/// selected engine's key or models names what of Translating, Incoming, Listening and the headphone test stops (G21);
/// deleting a profile that governs a direction, and turning the separate Incoming profile off, say conversation memory
/// is cleared (G16, G24); an import mid-call says the call may stop or change (G31).
/// </summary>
public sealed class LiveCallActsPageTests : IDisposable
{
    private const string Candidate = "synthetic-live-call-key-L1V3";
    private const string KeyQuestion = "gemini-remove-question";
    private const string KeyWords = "Remove the stored Gemini key? Using Gemini again needs the key pasted again.";
    private const string ModelsQuestion = "local-remove-question";
    private const string Memory = "conversation memory is cleared";
    private const long Total = 4 * 1024 * 1024;
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");
    private readonly ScratchFolder elsewhere = new();

    public void Dispose() => elsewhere.Dispose();

    [Fact]
    public void The_key_question_names_what_runs_on_Gemini_and_follows_the_mode_while_it_stays_open()
    {
        using var rig = LiveRig(chooseGemini: true);
        TurnIncomingOn(rig);
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);

        OperateAtCssViewport(1280, 800, [.. rig.Sent.Select(Deliver), Click("nav-engines")], "", page =>
        {
            page.ClickId("remove-gemini-key");
            Assert.Equal(KeyWords + " Translating and Incoming will stop.", page.TextOf(KeyQuestion));

            // The pass-through hotkey, pressed elsewhere: the question stays open and drops what no longer runs.
            var before = rig.Sent.Count;
            rig.Tap(KeyboardKey.F9);
            Assert.Equal("pass-through", rig.Mode);
            foreach (var message in rig.Sent.Skip(before))
            {
                page.Deliver(message);
            }

            Assert.Equal(KeyWords + " Incoming will stop.", page.TextOf(KeyQuestion));
            before = rig.Sent.Count;
            rig.Tap(KeyboardKey.F9);
            foreach (var message in rig.Sent.Skip(before))
            {
                page.Deliver(message);
            }

            Assert.Equal(KeyWords + " Translating and Incoming will stop.", page.TextOf(KeyQuestion));
            Assert.True(page.Evaluate<bool>("!document.getElementById('gemini-remove-confirm').hidden"));
            Assert.Empty(page.Intents());
            page.ClickId("confirm-remove-gemini-key");
            Assert.Equal("remove-cloud-key", (string?)JsonNode.Parse(Assert.Single(page.Intents()))!["name"]);
            return true;
        });
    }

    [Fact]
    public void The_key_question_names_Incoming_alone_the_headphone_test_alone_and_nothing_when_nothing_runs()
    {
        using (var incoming = LiveRig(chooseGemini: true))
        {
            TurnIncomingOn(incoming);
            Assert.Equal("off", incoming.Mode);
            Assert.Equal(KeyWords + " Incoming will stop.", KeyQuestionShown(incoming));
        }

        using (var test = LiveRig(chooseGemini: true))
        {
            test.PageSays("""{"type":"intent","id":44,"name":"start-headphone-test","arguments":{}}""");
            test.WaitForView(view => (bool?)view["headphoneTest"]!["active"] == true);
            Assert.Equal(KeyWords + " The headphone test will stop.", KeyQuestionShown(test));
        }

        using var idle = LiveRig(chooseGemini: true);
        Assert.Equal(KeyWords, KeyQuestionShown(idle));
    }

    [Fact]
    public void Each_removal_speaks_only_for_its_own_engine_while_it_is_the_selected_one()
    {
        using (var local = LiveRig(chooseGemini: false))
        {
            local.Tap(KeyboardKey.F9);
            Assert.Equal("translating", local.Mode);
            Assert.Equal(KeyWords, KeyQuestionShown(local));
            var models = Run([.. local.Sent.Select(Deliver), Deliver(Models()), Click("nav-engines"), Click("remove-local-models")]);
            Assert.Equal("Remove the 4.0 MB of local models? Getting them back is a new download. Translating will stop.", models.TextOf(ModelsQuestion));
        }

        using var gemini = LiveRig(chooseGemini: true);
        gemini.Tap(KeyboardKey.F9);
        Assert.Equal("translating", gemini.Mode);
        var shown = Run([.. gemini.Sent.Select(Deliver), Deliver(Models()), Click("nav-engines"), Click("local-engine-row"), Click("remove-local-models")]);
        Assert.Equal("Remove the 4.0 MB of local models? Getting them back is a new download.", shown.TextOf(ModelsQuestion));
    }

    [Fact]
    public void Deleting_a_profile_that_governs_a_direction_says_memory_is_cleared_and_one_governing_nothing_does_not()
    {
        using (var shared = new AppRig())
        {
            shared.MakeEverythingPresent();
            Assert.True(shared.Settings.CreateProfile("Idle", Language.English, Language.Japanese, "").IsSaved);
            shared.PageLoaded();
            Assert.Contains("selected for both directions", DeletionShown(shared, 0), StringComparison.Ordinal);
            Assert.Contains(Memory, DeletionShown(shared, 0), StringComparison.Ordinal);
        }

        using var separate = new AppRig();
        separate.MakeEverythingPresent();
        Assert.True(separate.Settings.CreateProfile("Heard", Language.Japanese, Language.Japanese, "").IsSaved);
        Assert.True(separate.Settings.SelectIncomingProfile(separate.Settings.Current.Profiles[^1].Id).IsSaved);
        Assert.True(separate.Settings.CreateProfile("Idle", Language.English, Language.Japanese, "").IsSaved);
        separate.PageLoaded();
        var outgoing = DeletionShown(separate, 0);
        Assert.Contains("selected for Outgoing", outgoing, StringComparison.Ordinal);
        Assert.Contains(Memory, outgoing, StringComparison.Ordinal);
        var incoming = DeletionShown(separate, 1);
        Assert.Contains("selected for Incoming", incoming, StringComparison.Ordinal);
        Assert.Contains(Memory, incoming, StringComparison.Ordinal);
        var idle = DeletionShown(separate, 2);
        Assert.DoesNotContain("memory", idle, StringComparison.Ordinal);
    }

    [Fact]
    public void The_separate_switch_says_turning_it_off_clears_memory_only_while_an_Incoming_profile_is_picked()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.CreateProfile("Heard", Language.Japanese, Language.Japanese, "").IsSaved);
        rig.PageLoaded();
        PageStep[] profiles = [.. rig.Sent.Select(Deliver), Click("nav-profiles"), Click("separate-incoming-toggle")];

        var unpicked = Run(profiles);
        Assert.False(unpicked.IsHidden("separate-profile-off-note"));
        Assert.Contains("class=\"separate-off-note is-unsaid\" id=\"separate-profile-off-note\"", unpicked.Dom, StringComparison.Ordinal);

        Assert.True(rig.Settings.SelectIncomingProfile(rig.Settings.Current.Profiles[^1].Id).IsSaved);
        rig.Settle();
        var picked = Run([.. rig.Sent.Select(Deliver), Click("nav-profiles")]);
        Assert.Equal("Turning this off clears conversation memory.", picked.TextOf("separate-profile-off-note"));
        Assert.Contains("class=\"separate-off-note\" id=\"separate-profile-off-note\"", picked.Dom, StringComparison.Ordinal);
        Assert.Contains("aria-describedby=\"separate-profile-off-note\"", picked.Dom, StringComparison.Ordinal);
    }

    [Fact]
    public void An_import_mid_call_says_the_call_may_stop_or_change_and_one_with_nothing_running_does_not()
    {
        const string Live = "The call's translation may stop or change, and conversation memory may be cleared.";
        Assert.Contains(Live, ImportLede(live: true), StringComparison.Ordinal);
        Assert.DoesNotContain("call", ImportLede(live: false), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(776, 468, TextSize.Standard)]
    [InlineData(819, 512, TextSize.Larger)]
    public void Each_question_with_its_longest_clause_shows_whole_with_both_buttons(int width, int height, TextSize size)
    {
        using var rig = LiveRig(chooseGemini: true, size);
        TurnIncomingOn(rig);
        rig.Tap(KeyboardKey.F9);
        Assert.Equal("translating", rig.Mode);
        PageStep[] shown = [.. rig.Sent.Select(Deliver), Deliver(Models())];

        var key = RunAtCssViewport(width, height, [
            .. shown, Click("nav-engines"), Click("gemini-engine-row"), Click("remove-gemini-key"), Reveal("confirm-remove-gemini-key"),
            NoHorizontalOverflow(), FitsWithoutClipping("#gemini-remove-question"),
            WithinViewport("keep-gemini-key"), WithinViewport("confirm-remove-gemini-key"),
        ]);
        Assert.EndsWith("Translating and Incoming will stop.", key.TextOf(KeyQuestion), StringComparison.Ordinal);

        RunAtCssViewport(width, height, [
            .. shown, Click("nav-engines"), Click("local-engine-row"), Click("remove-local-models"), Reveal("confirm-remove-local-models"),
            NoHorizontalOverflow(), FitsWithoutClipping("#local-remove-question"),
            WithinViewport("keep-local-models"), WithinViewport("confirm-remove-local-models"),
        ]);

        Assert.True(rig.Settings.CreateProfile("A profile with a rather long name for the call", Language.Japanese, Language.Japanese, "").IsSaved);
        Assert.True(rig.Settings.SelectIncomingProfile(rig.Settings.Current.Profiles[^1].Id).IsSaved);
        rig.Settle();
        var deletion = RunAtCssViewport(width, height, [
            .. rig.Sent.Select(Deliver), Click("nav-profiles"), Click("delete-profile-1"), Reveal("confirm-profile-deletion"),
            NoHorizontalOverflow(), FitsWithoutClipping("#delete-profile-name"),
            WithinViewport("cancel-profile-deletion"), WithinViewport("confirm-profile-deletion"),
        ]);
        Assert.Contains(Memory, deletion.TextOf("delete-profile-name"), StringComparison.Ordinal);

        RunAtCssViewport(width, height, [
            .. rig.Sent.Select(Deliver), Click("nav-profiles"), Reveal("separate-profile-off-note"),
            NoHorizontalOverflow(), FitsWithoutClipping("#separate-profile-off-note"), WithinViewport("separate-incoming-toggle"),
        ]);

        RunAtCssViewport(width, height, [
            .. rig.Sent.Select(Deliver), Click("nav-audio-devices"), Reveal("call-app-check-pass-through"),
            NoHorizontalOverflow(), FitsWithoutClipping("#call-app-check-label"), WithinViewport("call-app-check-pass-through"),
        ]);
    }

    private string ImportLede(bool live)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        var file = elsewhere.File(live ? "live.tpsettings" : "idle.tpsettings");
        Assert.True(app.Settings.Export(file).IsSaved);
        Assert.True(app.Settings.CreateProfile("Only here", Language.Japanese, Language.English, "").IsSaved);
        app.PageLoaded();
        if (live)
        {
            app.Tap(KeyboardKey.F9);
            Assert.Equal("translating", app.Mode);
        }

        app.FileNaming.NamedFileToRead = file;
        var (_, shown) = Ask(app, [Click("nav-general"), Click("import-settings")], SettingsFileIntents.ImportName, accepted: true);
        return shown.TextOf("import-pending-lede");
    }

    private static string Models() =>
        WindowMessages.LocalModels(new LocalModelsState(true, true, Total, null, null), removing: false, keptBytes: Total);

    private static AppRig LiveRig(bool chooseGemini, TextSize size = TextSize.Standard)
    {
        var rig = new AppRig(gemini: new ScriptedGeminiEngine
        {
            Check = _ => Task.FromResult(new GeminiKeyEntryResult(GeminiKeyCheckResult.Unchecked, GeminiKeyChange.Saved)),
        });
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.SetModeSoundsSilenced(true).IsSaved);
        Assert.True(rig.Settings.ChooseTextSize(size).IsSaved);
        rig.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName);
        Assert.True(rig.Settings.ChooseCallApp(Discord).IsSaved);
        rig.PageLoaded();
        rig.PageSays(AppRig.EnterGeminiKey(40, Candidate));
        rig.WaitForView(_ => true);
        if (chooseGemini)
        {
            rig.PageChoosesEngine(EngineName.Gemini, 41);
            rig.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
        }

        return rig;
    }

    private static void TurnIncomingOn(AppRig rig)
    {
        rig.PageSays("""{"type":"intent","id":43,"name":"incoming-mode","arguments":{"mode":"on"}}""");
        rig.WaitForView(view => (bool?)view["incoming"]!["on"] == true);
    }

    private static string KeyQuestionShown(AppRig rig) =>
        Run([.. rig.Sent.Select(Deliver), Click("nav-engines"), Click("gemini-engine-row"), Click("remove-gemini-key")]).TextOf(KeyQuestion);

    private static string DeletionShown(AppRig rig, int row) =>
        Run([.. rig.Sent.Select(Deliver), Click("nav-profiles"), Click("delete-profile-" + row)]).TextOf("delete-profile-name");
}
