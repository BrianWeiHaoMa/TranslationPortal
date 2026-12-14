using System.Globalization;
using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Audio.Edge;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using TranslationPortal.Window;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Container-queried non-Session views, card-header and microphone-level wrapping, bottom-strip vs side-column live
/// transcript docking around the 1100 px CSS breakpoint, G18 reveal/acknowledgment in the dock (fitting, voicing-start,
/// and oversized), G12 cancel gating, Session navigation from the dock, and predictable dock visibility across live
/// states, terminal revisions, and idle crash-recovery replay (G12, G13, G18, G20, G25, G29, G33).
/// </summary>
public sealed class DockedTranscriptAndContainersPageTests
{
    private static readonly AudioFormat Mono16k = new(CapturedBlock.SampleRate, 1);
    private static readonly CallAppChoice Discord = new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.");

    private const string ReadyLocalModels =
        """{"type":"local-models","ready":true,"onDisk":true,"arrivedBytes":null,"totalBytes":1073741824,"removing":false,"failure":null,"note":null}""";

    private const string StoredGeminiKey =
        """{"type":"cloud-key","engine":"gemini","stored":true,"checked":true,"lastFour":"1234","canChange":true,"feedback":null}""";

    [Theory]
    [InlineData(680, 480)]
    [InlineData(800, 580)]
    [InlineData(964, 800)]
    [InlineData(1099, 800)]
    [InlineData(1100, 800)]
    [InlineData(1164, 800)]
    [InlineData(1280, 800)]
    public void Docked_views_collapse_columns_by_container_width_and_keep_cards_and_dialogs_unclipped_across_viewports(
        int cssWidth, int cssHeight)
    {
        using var exportScratch = new ScratchFolder();
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        var (baseMessages, audioMeterMessages, importReplies) = PrepareDockedViewportSession(app, exportScratch);

        var run = RunAtCssViewport(
            cssWidth,
            cssHeight,
            [
                .. baseMessages,
                Deliver(ReadyLocalModels),
                Deliver(StoredGeminiKey),
                Click("nav-audio-devices"),
                .. audioMeterMessages,
                NoHorizontalOverflow(),
                ReadStyle("#view-main", "grid-template-columns"),
                ReadStyle("#view-main", "grid-template-rows"),
                ReadStyle(".audio-columns", "grid-template-columns"),
                FitsWithoutClipping(".device-card"),
                FitsWithoutClipping(".device-card .card-head"),
                FitsWithoutClipping("#chooser-microphone-reading"),
                FitsWithoutClipping("#virtual-microphone-card .steps-list"),
                Reveal("microphone-choice"),
                Reveal("headphones-choice"),
                Reveal("headphone-test"),
                Reveal("copy-virtual-mic-name"),
                WithinViewport("session-view"),
                Click("nav-engines"),
                NoHorizontalOverflow(),
                ReadStyle(".engine-browser", "grid-template-columns"),
                Click("local-engine-row"),
                FitsWithoutClipping("#local-engine-card"),
                FitsWithoutClipping("#local-engine-card .card-head"),
                FitsWithoutClipping("#local-engine-card .engine-actions .btn"),
                Reveal("remove-local-models"),
                // One engine's detail is shown at a time: Gemini's is chosen in the list before its controls are read.
                Click("gemini-engine-row"),
                FitsWithoutClipping("#gemini-engine-card"),
                FitsWithoutClipping("#gemini-engine-card .card-head"),
                FitsWithoutClipping("#gemini-stored-key-box .stored-key-row"),
                Reveal("remove-gemini-key"),
                Reveal("replace-gemini-key"),
                Click("replace-gemini-key"),
                Reveal("save-gemini-key"),
                FitsWithoutClipping("#gemini-engine-card .engine-actions"),
                Click("nav-profiles"),
                NoHorizontalOverflow(),
                Click("edit-profile-0"),
                NoHorizontalOverflow(),
                ReadStyle(".profile-editor .profile-languages", "grid-template-columns"),
                ReadStyle("#profile-editor", "width"),
                WithinViewport("session-view"),
                Reveal("save-profile"),
                PressKey("profile-name", "Escape"),
                .. SettingsViewsDockedSteps(importReplies),
            ]);

        AssertDockedLayout(run, cssWidth);
    }

    [Fact]
    public void Clamped_short_screen_and_long_shortcuts_keep_settings_controls_reachable_and_unclipped()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 15)["accepted"]!);
        app.Settle();

        // 667 x 325 CSS px (1366 x 728 work area at 200% scale): General controls remain reachable with live dock.
        var clamped = RunAtCssViewport(
            667,
            325,
            [
                .. app.Sent.Select(Deliver),
                Click("nav-general"),
                NoHorizontalOverflow(),
                Reveal("theme-option-match-windows"),
                Reveal("import-settings"),
                WithinViewport("dock-open-session"),
            ]);
        Assert.False(clamped.IsHidden("live-transcript-dock"));

        // Long assigned shortcuts wrap inside Outgoing choice cards and Hotkeys rows without crowding descriptions.
        const string longHotkeys = """
            {"type":"hotkeys","rows":[
              {"hotkey":"push-to-talk","label":"Push-to-talk","words":"Ctrl + Alt + Shift + Win + Num *","clearable":false},
              {"hotkey":"pass-through","label":"Pass-through","words":"F9","clearable":false},
              {"hotkey":"cancel","label":"Cancel","words":"Ctrl + Alt + Shift + Num *","clearable":true},
              {"hotkey":"incoming","label":"Incoming","words":null,"clearable":false},
              {"hotkey":"off","label":"Off","words":null,"clearable":false}
            ],"waiting":null,"feedback":null,"modeSoundsSilenced":false}
            """;
        var shortcuts = RunAtCssViewport(
            1099,
            800,
            [
                .. app.Sent.Select(Deliver),
                Deliver(longHotkeys),
                Click("nav-outgoing"),
                NoHorizontalOverflow(),
                FitsWithoutClipping("#outgoing-capture-push-to-talk"),
                Click("nav-hotkeys"),
                NoHorizontalOverflow(),
                FitsWithoutClipping("[data-hotkey-row='cancel'] .text"),
            ]);
        Assert.False(shortcuts.IsHidden("live-transcript-dock"));
    }

    [Fact]
    public void Container_queries_respond_to_view_content_width_not_window_width_at_1280x800()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        app.Settle();

        var idle = RunAtCssViewport(
            1280,
            800,
            [
                .. app.Sent.Select(Deliver),
                Click("nav-audio-devices"),
                ReadStyle(".audio-columns", "grid-template-columns"),
                Click("nav-engines"),
                ReadStyle(".engine-browser", "grid-template-columns"),
                Click("nav-outgoing"),
                ReadStyle(".outgoing-columns", "grid-template-columns"),
                Click("nav-general"),
                ReadStyle(".general-columns", "grid-template-columns"),
                ControlsFit("#theme-choices", ".theme-choice-card"),
            ]);
        Assert.True(idle.IsHidden("live-transcript-dock"));
        Assert.Equal(2, TrackCount(idle.Styles[".audio-columns grid-template-columns"]));
        Assert.Equal(2, TrackCount(idle.Styles[".engine-browser grid-template-columns"]));
        Assert.Equal(2, TrackCount(idle.Styles[".outgoing-columns grid-template-columns"]));
        Assert.Equal(2, TrackCount(idle.Styles[".general-columns grid-template-columns"]));

        Assert.True((bool)app.PageAsks("translating", id: 20)["accepted"]!);
        app.Settle();

        var docked = RunAtCssViewport(
            1280,
            800,
            [
                .. app.Sent.Select(Deliver),
                Click("nav-audio-devices"),
                ReadStyle(".audio-columns", "grid-template-columns"),
                Click("nav-engines"),
                ReadStyle(".engine-browser", "grid-template-columns"),
                Click("nav-outgoing"),
                ReadStyle(".outgoing-columns", "grid-template-columns"),
                Click("nav-general"),
                ReadStyle(".general-columns", "grid-template-columns"),
                ControlsFit("#theme-choices", ".theme-choice-card"),
            ]);
        Assert.False(docked.IsHidden("live-transcript-dock"));
        Assert.Equal(1, TrackCount(docked.Styles[".audio-columns grid-template-columns"]));
        // At 1280 px the 34 % dock leaves ~664 px for the view, above Engines' 600 px list-beside-detail threshold.
        Assert.Equal(2, TrackCount(docked.Styles[".engine-browser grid-template-columns"]));
        Assert.Equal(1, TrackCount(docked.Styles[".outgoing-columns grid-template-columns"]));
        Assert.Equal(1, TrackCount(docked.Styles[".general-columns grid-template-columns"]));
    }

    [Fact]
    public void Bottom_strip_dock_disables_cancel_for_incoming_or_listening_only_and_opens_session()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        app.PageLoaded();

        // Incoming on only (outgoing off): dock visible, #cancel disabled (G12), Session button navigates to session-view.
        Assert.True((bool)app.PageAsksIncoming("on", id: 30)["accepted"]!);
        app.Settle();

        var incomingOnly = RunAtCssViewport(
            800,
            580,
            [
                .. app.Sent.Select(Deliver),
                Click("nav-audio-devices"),
                NoHorizontalOverflow(),
                WithinViewport("cancel"),
                WithinViewport("dock-open-session"),
            ]);
        Assert.False(incomingOnly.IsHidden("live-transcript-dock"));
        Assert.True(incomingOnly.IsDisabled("cancel"));
        Assert.False(incomingOnly.IsHidden("dock-open-session"));

        var openedSession = RunAtCssViewport(
            800,
            580,
            [
                .. app.Sent.Select(Deliver),
                Click("nav-audio-devices"),
                Click("dock-open-session"),
                NoHorizontalOverflow(),
            ]);
        Assert.True(openedSession.IsShown("session-view"));
        Assert.True(openedSession.IsHidden("live-transcript-dock"));
        Assert.True(openedSession.IsHidden("dock-open-session"));

        // Listening active only (outgoing off, incoming off after unlock): dock visible, #cancel disabled (G12).
        Assert.True(app.Settings.SetListening(true).IsSaved);
        Assert.True((bool)app.PageAsksIncoming("off", id: 31)["accepted"]!);
        app.Settle();

        var listeningOnly = RunAtCssViewport(
            800,
            580,
            [
                .. app.Sent.Select(Deliver),
                Click("nav-profiles"),
                NoHorizontalOverflow(),
                WithinViewport("cancel"),
                WithinViewport("dock-open-session"),
            ]);
        Assert.False(listeningOnly.IsHidden("live-transcript-dock"));
        Assert.True(listeningOnly.IsDisabled("cancel"));
        Assert.False(listeningOnly.IsHidden("dock-open-session"));
    }

    [Fact]
    public void Bottom_strip_dock_reveals_fitting_earlier_and_voicing_entries_and_acknowledges_oversized_entry_without_truncation()
    {
        using var app = new AppRig(gemini: new ScriptedGeminiEngine());
        app.MakeEverythingPresent();
        app.PageLoaded();
        Assert.True(app.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        app.PageSays(AppRig.EnterGeminiKey(40, "synthetic-key-only-for-tests"));
        app.PageSays("""
            {"type":"intent","id":41,"name":"create-profile","arguments":{
                "name":"Second profile","userLanguage":"ja","callLanguage":"en","context":""}}
            """);

        app.Tap(KeyboardKey.F9);
        var openedAt = app.Sent.Count;
        app.Hold();
        app.Steps.EndRecognize("ドアに集まって");
        for (var i = 0; i < 4; i++)
        {
            app.Hold();
        }

        const string translated =
            "Gather at the north entrance when the doors open. Leave the equipment in the truck and tell the night crew we will be back after lunch.";
        app.Steps.EndTranslate(translated);
        app.Steps.EndSynthesize();
        app.Advance(TimeSpan.FromSeconds(1));

        var fitting = RunAtCssViewport(
            800,
            580,
            [
                .. app.Sent.Take(openedAt).Select(Deliver),
                Click("nav-audio-devices"),
                .. app.Sent.Skip(openedAt).Select(Deliver),
                NoHorizontalOverflow(),
                ReadStyle("#entry-1-translated", "text-overflow"),
                ReadStyle("#entry-1-translated", "-webkit-line-clamp"),
            ]);
        Assert.Equal([1, 2, 3, 4, 5], fitting.RowNumbers());
        Assert.Equal(translated, fitting.TextOf("entry-1-translated"));
        Assert.NotEqual("ellipsis", fitting.Styles["#entry-1-translated text-overflow"].Trim());
        Assert.Equal("none", fitting.Styles["#entry-1-translated -webkit-line-clamp"].Trim());
        var ack = fitting.AcknowledgmentIndex(1, (int)app.Entry(1)["revision"]!);
        Assert.True(fitting.TranslationVisibleWhenPosted[ack], "Fitting translation was clipped in bottom strip.");

        // Fitting multi-line entry keeps all lines visible across both text-bearing and voicing-start (delay) revisions.
        var nineLineText = string.Join("\n", Enumerable.Range(1, 8).Select(n => $"Line {n}: keep the corridor clear."));
        var pendingText = WindowMessages.Entry(new TranscriptEntry(10, 2, Direction.Outgoing, "長い発話", nineLineText, null, null));
        var voicingStarted = WindowMessages.Entry(new TranscriptEntry(10, 3, Direction.Outgoing, "長い発話", nineLineText, null, null, TimeSpan.FromMilliseconds(100)));
        var voicingRun = RunAtCssViewport(
            800,
            580,
            [
                .. app.Sent.Take(openedAt).Select(Deliver),
                Click("nav-audio-devices"),
                Deliver(pendingText),
                Deliver(voicingStarted),
            ]);
        Assert.True(voicingRun.TranslationVisibleWhenPosted[voicingRun.AcknowledgmentIndex(10, 2)], "Text-bearing revision was clipped.");
        Assert.True(voicingRun.TranslationVisibleWhenPosted[voicingRun.AcknowledgmentIndex(10, 3)], "Voicing-start delay revision clipped a fitting translation.");

        // 45-line oversized translation taller than the bottom strip: mounted whole, acknowledged without stalling, and scrollable to its end.
        var hugeTranslation = string.Join(" ", Enumerable.Range(1, 45).Select(n => $"Segment {n}: gather at the north entrance and keep the line clear."));
        var hugeEntry = new TranscriptEntry(21, 2, Direction.Outgoing, "とても長い発話のテスト", hugeTranslation, null, null);
        var oversized = RunAtCssViewport(
            800,
            580,
            [
                .. app.Sent.Take(openedAt).Select(Deliver),
                Click("nav-audio-devices"),
                Deliver(WindowMessages.Entry(hugeEntry)),
                NoHorizontalOverflow(),
                Reveal("entry-21-copy"),
            ]);
        Assert.Equal(hugeTranslation, oversized.TextOf("entry-21-translated"));
        var hugeAck = oversized.AcknowledgmentIndex(21, 2);
        Assert.Contains("Segment 1:", oversized.ShownWhenPosted[hugeAck], StringComparison.Ordinal);
        Assert.Contains("Segment 45:", oversized.ShownWhenPosted[hugeAck], StringComparison.Ordinal);
        Assert.True(oversized.IsShown("entry-21-translated"));
    }

    [Theory]
    [InlineData(800, 580)]
    [InlineData(1280, 800)]
    public void Docked_translation_is_visible_when_acknowledged_on_Voices_while_a_sample_plays(int width, int height)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent(Mono16k);
        app.MakeHeadphonesPresent();
        app.PageLoaded();
        Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        Assert.True(VoicesPage.Accepted(VoicesPage.Sample(app, "local", "en", "en-voice-2", id: 901)));
        app.Steps.EndSynthesize(new SynthesizedClip(Signals.Constant(0.25f, TimeSpan.FromSeconds(5), 24_000), 24_000));
        Assert.True((bool)VoicesPage.Voices(app)["sample"]!["playing"]!);
        var beforeEntry = app.Sent.Count;
        app.Hold();
        app.Steps.EndRecognize("右に敵が二人");
        app.Steps.EndTranslate("Two enemies on the right, watch out.");

        var run = RunAtCssViewport(width, height, [
            .. app.Sent.Take(beforeEntry).Select(Deliver), Click("nav-voices"),
            .. app.Sent.Skip(beforeEntry).Select(Deliver),
        ]);
        Assert.Equal("playing", VoicesPage.SampleState(run, "sample-voice-en-en-voice-2").State);
        Assert.False(run.IsHidden("live-transcript-dock"));
        Assert.True(run.TranslationVisibleWhenPosted[run.AcknowledgmentIndex(1, (int)app.Entry(1)["revision"]!)],
            "The translation was acknowledged on Voices without being visible in the dock.");
    }

    [Fact]
    public void Dock_visibility_tracks_live_states_and_entries_and_hides_only_on_a_run_without_entries()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        // Saved listening=true BEFORE the run's first direction switch: listeningActive is still false (G25).
        Assert.True(app.Settings.SetListening(true).IsSaved);
        app.PageLoaded();
        app.Settle();

        var savedListeningInactive = RunAtCssViewport(
            1280,
            800,
            [
                .. app.Sent.Select(Deliver),
                Click("nav-audio-devices"),
            ]);
        Assert.True(savedListeningInactive.IsHidden("live-transcript-dock"));

        // Pending entry (outcome === null) shows the dock while all four live states are off; its terminal revision
        // keeps it, since "the docked transcript, once the run has entries, stays through every change of mode".
        var pending = WindowMessages.Entry(new TranscriptEntry(1, 2, Direction.Outgoing, "こんにちは", "Hello there", null, null));
        var terminal = WindowMessages.Entry(new TranscriptEntry(1, 3, Direction.Outgoing, "こんにちは", "Hello there", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(500)));

        var whilePending = RunAtCssViewport(
            1280,
            800,
            [
                .. app.Sent.Select(Deliver),
                Click("nav-audio-devices"),
                Deliver(pending),
            ]);
        Assert.False(whilePending.IsHidden("live-transcript-dock"));

        var afterTerminal = RunAtCssViewport(
            1280,
            800,
            [
                .. app.Sent.Select(Deliver),
                Click("nav-audio-devices"),
                Deliver(pending),
                Deliver(terminal),
            ]);
        Assert.False(afterTerminal.IsHidden("live-transcript-dock"));

        // Crash-recovery replay while idle with terminal entries of every kind: the run has entries, so the dock shows.
        string[] replayedTerminal =
        [
            WindowMessages.Entry(new TranscriptEntry(1, 3, Direction.Outgoing, "一", "One", UtteranceOutcome.Voiced, null, TimeSpan.FromMilliseconds(400))),
            WindowMessages.Entry(new TranscriptEntry(2, 3, Direction.Outgoing, "二", "Two", UtteranceOutcome.CutShort, null, TimeSpan.FromMilliseconds(450))),
            WindowMessages.Entry(new TranscriptEntry(3, 2, Direction.Outgoing, "三", "Three", UtteranceOutcome.NotVoiced, null)),
            WindowMessages.Entry(new TranscriptEntry(4, 2, Direction.Incoming, "Four", null, UtteranceOutcome.Heard, null)),
            WindowMessages.Entry(new TranscriptEntry(5, 2, Direction.Outgoing, "五", null, UtteranceOutcome.Failed, new StepFailure(FailureCause.EngineError, "Engine error."))),
        ];

        var replayedIdle = RunAtCssViewport(
            1280,
            800,
            [
                .. app.Sent.Select(Deliver),
                .. replayedTerminal.Select(Deliver),
                Click("nav-audio-devices"),
            ]);
        Assert.False(replayedIdle.IsHidden("live-transcript-dock"));
        Assert.Equal([1, 2, 3, 4, 5], replayedIdle.RowNumbers());

        // Switching to Session still shows all replayed entries.
        var backToSession = RunAtCssViewport(
            1280,
            800,
            [
                .. app.Sent.Select(Deliver),
                .. replayedTerminal.Select(Deliver),
                Click("nav-audio-devices"),
                Click("nav-session"),
            ]);
        Assert.True(backToSession.IsShown("session-view"));
        Assert.Equal([1, 2, 3, 4, 5], backToSession.RowNumbers());
    }

    private static (PageStep[] BaseMessages, PageStep[] AudioMeterMessages, PageStep[] ImportReplies) PrepareDockedViewportSession(
        AppRig app, ScratchFolder exportScratch)
    {
        var mic = app.MakeEverythingPresent();
        mic.Sound = _ => 0.6f;
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, Discord.Path, Discord.ProductName, Discord.CompanyName, format: Mono16k);
        Assert.True(app.Settings.ChooseCallApp(Discord).IsSaved);
        var p1 = app.Settings.CreateProfile("Apex – Japanese", Language.Japanese, Language.English, "Casual gaming").ProfileId!;
        Assert.True(app.Settings.SelectProfile(p1).IsSaved);
        app.PageLoaded();
        app.Settle();

        Assert.True((bool)app.PageAsks("translating", id: 10)["accepted"]!);
        app.Hold();
        app.Steps.EndRecognize("こんにちは");
        app.Steps.EndTranslate("Docked transcript stays visible across every view.");
        app.Steps.EndSynthesize();
        app.Acknowledge(1, 3);
        app.Settle();

        var beforeAudioMeter = app.Sent.Count;
        app.PageSays("""{"type":"microphone-chooser","visit":1}""");
        app.Settle();
        app.Advance(TimeSpan.FromMilliseconds(150));
        var audioMeterMessages = app.Sent.Skip(beforeAudioMeter).Select(Deliver).ToArray();

        app.FileNaming.NamedFileToRead = ExportFrom(exportScratch, settings =>
        {
            Assert.True(settings.CreateProfile("Imported Profile", Language.English, Language.Japanese, "Imported").IsSaved);
            Assert.True(settings.ChooseTheme(ThemeChoice.Light).IsSaved);
        });
        var baseMessages = app.Sent.Take(beforeAudioMeter).Select(Deliver).ToArray();
        var importAsk = Run([.. baseMessages, Click("nav-general"), Click("import-settings")]);
        var importIntent = Assert.Single(ParsedIntents(importAsk));
        var beforeImportReplies = app.Sent.Count;
        app.PageSays(importIntent.ToJsonString());
        app.Settle();
        var importReplies = app.Sent.Skip(beforeImportReplies).Select(Deliver).ToArray();
        return (baseMessages, audioMeterMessages, importReplies);
    }

    private static PageStep[] SettingsViewsDockedSteps(PageStep[] importReplies) =>
    [
        Click("nav-outgoing"),
        NoHorizontalOverflow(),
        ReadStyle(".outgoing-columns", "grid-template-columns"),
        ReadStyle(".outgoing-card .choices.two", "grid-template-columns"),
        FitsWithoutClipping(".outgoing-card .card-head"),
        Click("nav-incoming"),
        NoHorizontalOverflow(),
        ReadStyle(".incoming-columns", "grid-template-columns"),
        FitsWithoutClipping(".incoming-card .card-head"),
        Click("nav-hotkeys"),
        NoHorizontalOverflow(),
        FitsWithoutClipping(".hotkeys-card .card-head"),
        Click("nav-voices"),
        NoHorizontalOverflow(),
        ReadStyle(".voices-columns", "grid-template-columns"),
        ReadStyle(".voices-summary-card", "position"),
        FitsWithoutClipping(".voice-language .card-head"),
        Click("nav-general"),
        NoHorizontalOverflow(),
        ReadStyle(".general-columns", "grid-template-columns"),
        ControlsFit("#theme-choices", ".theme-choice-card"),
        FitsWithoutClipping(".general-card .card-head"),
        FitsWithoutClipping(".theme-choice-card .choice-title"),
        .. importReplies,
        NoHorizontalOverflow(),
        WithinViewport("session-view"),
        WithinViewport("confirm-import"),
        WithinViewport("cancel-import"),
    ];

    private static void AssertDockedLayout(PageRun run, int cssWidth)
    {
        var isSideDock = cssWidth >= 1100;
        var expectTwoColumns = cssWidth is 964 or 1099;

        Assert.False(run.IsHidden("live-transcript-dock"));
        Assert.Equal(isSideDock ? 2 : 1, TrackCount(run.Styles["#view-main grid-template-columns"]));
        Assert.Equal(isSideDock ? 1 : 2, TrackCount(run.Styles["#view-main grid-template-rows"]));

        var expectedColumns = expectTwoColumns ? 2 : 1;
        Assert.Equal(expectedColumns, TrackCount(run.Styles[".audio-columns grid-template-columns"]));
        // Engines' narrow list stays beside its detail down to 600 px of pane, which the 800 px and 1280 px docked panes exceed.
        Assert.Equal(expectTwoColumns || cssWidth is 800 or 1280 ? 2 : 1, TrackCount(run.Styles[".engine-browser grid-template-columns"]));
        Assert.Equal(expectedColumns, TrackCount(run.Styles[".outgoing-columns grid-template-columns"]));
        Assert.Equal(expectedColumns, TrackCount(run.Styles[".incoming-columns grid-template-columns"]));
        Assert.Equal(expectedColumns, TrackCount(run.Styles[".voices-columns grid-template-columns"]));
        Assert.Equal(expectedColumns, TrackCount(run.Styles[".general-columns grid-template-columns"]));
        Assert.Equal(expectTwoColumns ? "sticky" : "static", run.Styles[".voices-summary-card position"].Trim());

        // Outgoing's two-choice grid collapses below 600 px of pane, which the 800 px and 1280 px docked panes exceed.
        Assert.Equal(cssWidth is 800 or 1280 ? 2 : 1, TrackCount(run.Styles[".outgoing-card .choices.two grid-template-columns"]));
        // The name has a row of its own above the two languages, which share one row, Swap between them, while the dialog's
        // content box (its width less 16 px padding and 1 px border each side) is at least 360 px wide, and else stack.
        var editorWidth = double.Parse(run.Styles["#profile-editor width"].Replace("px", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
        Assert.Equal(editorWidth - 34 >= 360 ? 3 : 1, TrackCount(run.Styles[".profile-editor .profile-languages grid-template-columns"]));
    }

    private static int TrackCount(string gridTemplate) =>
        gridTemplate.Split(' ', StringSplitOptions.RemoveEmptyEntries).Count(track => track != "0px");

    private static List<JsonObject> ParsedIntents(PageRun run) =>
        [.. run.Posted.Select(text => JsonNode.Parse(text)!.AsObject()).Where(message => (string?)message["type"] == WindowMessages.IntentType)];

    private static string ExportFrom(ScratchFolder destination, Action<SettingsStore> configure)
    {
        using var sourceFolder = new ScratchFolder();
        var store = SettingsStore.Open(sourceFolder.Path);
        configure(store);
        var exported = destination.File("dock-test.tpsettings");
        Assert.True(store.Export(exported).IsSaved);
        return exported;
    }
}
