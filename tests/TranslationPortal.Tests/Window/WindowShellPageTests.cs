using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TranslationPortal.Directions;
using TranslationPortal.Engines;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Support.HeadlessPageInspection;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// The themed window shell: left rail, Settings tabs, persistent status header, percent-encoded SVG icon masks,
/// operable-edge contrast, view-exit cleanup hooks, non-Session live transcript dock, and screenshot capture
/// (F3, G1, G6, G11, G12, G13, G16, G18, G20, G21, G25, G26, G29, G32, G33, R3, R8).
/// </summary>
public sealed partial class WindowShellPageTests
{
    private static readonly string PageFolder = Path.Combine(RepositoryRoot.Path, "src", "TranslationPortal", "Window", "Page");

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 560, ThemeChoice.Dark)]
    [InlineData(800, 560, ThemeChoice.Light)]
    [InlineData(627, 480, ThemeChoice.Dark)]
    [InlineData(627, 480, ThemeChoice.Light)]
    public void The_window_shell_fits_without_overflow_or_overlap_across_sizes_and_themes(
        int width, int height, ThemeChoice theme)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        rig.PageLoaded();
        rig.Settle();

        var page = RunAtSize(
            width,
            height,
            [
                .. rig.Sent.Select(Deliver),
                NoHorizontalOverflow(),
                ControlsFit(".rail", ".nav-item"),
                ControlsFit(".status", ".seg, .chip"),
                IconRendered(".rail .icon"),
                IconRendered(".status .icon"),
                WithinViewport("engine-name"),
                WithinViewport("engine-kind"),
                WithinViewport("active-profile"),
                Click("nav-outgoing"),
                NoHorizontalOverflow(),
                ControlsFit(".rail", ".nav-item"),
                ControlsFit(".status", ".seg, .chip"),
                // Below about 440 px of height the nine items leave the foot to the rail's scroll.
                Reveal("virtual-microphone-rail"),
                WithinViewport("virtual-microphone-rail"),
            ]);
        Assert.True(page.IsShown("nav-session"));
        Assert.True(page.IsShown("outgoing-view"));
        Assert.True(page.IsShown("nav-outgoing"));
        Assert.True(page.IsShown("nav-general"));
    }

    [Theory]
    [InlineData(800, 560)]
    [InlineData(627, 480)]
    public void Shared_setback_and_save_banners_fit_without_horizontal_overflow(int width, int height)
    {
        using var rig = new AppRig(withCable: false);
        rig.Edge.AddMicrophone("denied-mic", "Another microphone");
        rig.PageLoaded();
        using (rig.DenyCreatingSettingsFiles())
        {
            rig.PageSays("""{"type":"intent","id":1,"name":"choose-microphone","arguments":{"endpointId":"denied-mic"}}""");
        }

        Assert.False((bool)rig.PageAsks("translating", 2)["accepted"]!);
        rig.Settle();

        var page = RunAtSize(
            width,
            height,
            [
                .. rig.Sent.Select(Deliver),
                Click("nav-outgoing"),
                NoHorizontalOverflow(),
                ControlsFit(".status", ".seg, .chip"),
                WithinViewport("setbacks"),
            ]);
        Assert.True(page.IsShown("refusal"));
        Assert.True(page.IsShown("save-feedback"));
    }

    [Theory]
    [InlineData(300, true)]
    [InlineData(1600, false)]
    public void Direction_problems_enter_the_tab_order_only_when_shown_and_scrollable(int height, bool overflows)
    {
        using var rig = new AppRig(withCable: false);
        rig.PageLoaded();
        PageStep[] initial = [.. rig.Sent.Select(Deliver)];
        Assert.False((bool)rig.PageAsks("translating", 1)["accepted"]!);
        rig.Settle();
        // Away from Session, where a refusal lists its lacks rather than giving way to the setup list.
        RunInFrame(800, height, [.. initial, Click("nav-profiles"), new("inspect", "null"), Deliver(rig.View.ToJsonString()),
            new("inspect", overflows ? "true" : "false")], """
            function inspectPage(expected) {
              const region = document.getElementById('setbacks');
              const scrolls = region.scrollHeight > region.clientHeight;
              if (expected === null ? !region.hidden : region.hidden || scrolls !== expected)
                throw Error('Unexpected direction problems layout: ' + region.scrollHeight + '/' + region.clientHeight);
              if ((region.getAttribute('tabindex') === '0') !== (expected === true))
                throw Error('Unexpected direction problems tab stop: ' + region.getAttribute('tabindex'));
            }
            """);
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(800, 580)]
    public void Duplicate_in_page_brand_is_absent_and_rail_fits_with_a_long_endpoint_name(int cssWidth, int cssHeight)
    {
        var html = File.ReadAllText(Path.Combine(PageFolder, "index.html"));
        var css = File.ReadAllText(Path.Combine(PageFolder, "page.css"));
        Assert.DoesNotContain("class=\"brand\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"logo\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(".brand", css, StringComparison.Ordinal);
        Assert.DoesNotContain(".logo", css, StringComparison.Ordinal);

        using var rig = new AppRig(withCable: false, beforeStart: r =>
            r.Edge.AddVirtualCable(
                StandInAudioEdge.Stereo48k,
                recordingName: "CABLE Output (VB-Audio Virtual Cable) — Long Enterprise Virtual Microphone Name That Forces Rail Scrolling Across Multiple Lines"));
        rig.PageLoaded();
        rig.Settle();

        var page = RunAtCssViewport(
            cssWidth,
            cssHeight,
            [
                .. rig.Sent.Select(Deliver),
                NoHorizontalOverflow(),
                ControlsFit(".rail", ".nav-item"),
            ]);
        Assert.DoesNotContain("class=\"brand\"", page.Dom, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"logo\"", page.Dom, StringComparison.Ordinal);
        Assert.True(page.IsShown("nav-session"));
        Assert.Equal(cssWidth, page.ViewportWidth);
        Assert.Equal(cssHeight, page.ViewportHeight);
    }

    [Fact]
    public void Edge_token_meets_operable_contrast_on_every_surface_in_both_themes()
    {
        var css = File.ReadAllText(Path.Combine(PageFolder, "page.css"));
        var blocks = ThemeBlock().Matches(css);
        Assert.Equal(2, blocks.Count);
        foreach (Match block in blocks)
        {
            var tokens = TokenHex().Matches(block.Value)
                .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.Ordinal);
            var edge = tokens["--edge"];
            foreach (var surface in new[] { "--bg", "--surface", "--surface-2", "--surface-3" })
            {
                var ratio = ContrastRatio(edge, tokens[surface]);
                Assert.True(ratio >= 3.0, $"--edge ({edge}) on {surface} ({tokens[surface]}) has contrast {ratio:F2}:1 (< 3.0:1).");
            }
        }
    }

    [Theory]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    public void Session_and_settings_controls_have_legible_edges_and_text(ThemeChoice theme)
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.PageLoaded();
        app.Settle();

        string[] bordered = ["#engine-chip", "#profile-chip", ".choice:not(.is-selected)"];
        List<PageStep> steps = [.. app.Sent.Select(Deliver),
            Deliver(TranslationPortal.Window.WindowMessages.Entry(new(1, 1, Direction.Outgoing, "One", "Uno", UtteranceOutcome.Voiced, null))),
            ReadStyle("#session-view", "background-color"),
            ReadStyle(".entry-copy", "opacity"),
            ReadStyle(".entry-copy", "background-color"),
            ReadStyle(".entry-copy", "border-top-color"),
            ReadStyle(".entry-copy", "color"),
            Click("entry-1-copy"), ReadStyle(".entry-copy.is-copied", "background-color"), ReadStyle(".entry-copy.is-copied .icon", "background-color"),
            RefuseClipboard(), Click("entry-1-copy"), ReadStyle(".entry-copy.is-error", "background-color"), ReadStyle(".entry-copy.is-error .icon", "background-color")];
        foreach (var selector in bordered)
        {
            if (selector.StartsWith(".choice", StringComparison.Ordinal))
            {
                steps.Add(Click("nav-outgoing"));
            }

            foreach (var property in new[] { "border-top-color", "color", "background-color", "opacity" })
            {
                steps.Add(ReadStyle(selector, property));
            }
        }

        var styles = Run([.. steps]).Styles;
        foreach (var selector in bordered)
        {
            Assert.Equal("1", styles[selector + " opacity"]);
            var background = RgbToHex(styles[selector + " background-color"]);
            foreach (var (property, minimum) in new[] { ("border-top-color", 3.0), ("color", 4.5) })
            {
                var ratio = ContrastRatio(RgbToHex(styles[selector + " " + property]), background);
                Assert.True(ratio >= minimum, $"{theme} {selector} {property} contrast is {ratio:F2}:1, expected at least {minimum}:1.");
            }
        }

        // An entry's Copy is visible, transparent and borderless at rest; its icon and copy-result icons stay legible on the pane.
        Assert.Equal("1", styles[".entry-copy opacity"]);
        Assert.Equal("rgba(0, 0, 0, 0)", styles[".entry-copy background-color"]);
        Assert.Equal("rgba(0, 0, 0, 0)", styles[".entry-copy border-top-color"]);
        var paneSurface = RgbToHex(styles["#session-view background-color"]);
        var copyIconRatio = ContrastRatio(RgbToHex(styles[".entry-copy color"]), paneSurface);
        Assert.True(copyIconRatio >= 4.5, $"{theme} .entry-copy icon contrast is {copyIconRatio:F2}:1, expected at least 4.5:1.");
        foreach (var state in new[] { ".entry-copy.is-copied", ".entry-copy.is-error" })
        {
            var bg = styles[state + " background-color"];
            var surface = bg == "rgba(0, 0, 0, 0)" ? paneSurface : RgbToHex(bg);
            var ratio = ContrastRatio(RgbToHex(styles[state + " .icon background-color"]), surface);
            Assert.True(ratio >= 3.0, $"{theme} {state} .icon contrast is {ratio:F2}:1, expected at least 3:1.");
        }
    }

    private static string RgbToHex(string rgb)
    {
        Assert.StartsWith("rgb(", rgb, StringComparison.Ordinal);
        return "#" + string.Concat(rgb[4..^1].Split(',').Select(channel =>
            int.Parse(channel, CultureInfo.InvariantCulture).ToString("X2", CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Idle_non_session_views_use_full_width_and_switching_views_runs_cleanup_hooks()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Settle();

        var audio = RunAtSize(
            1280,
            800,
            [
                .. rig.Sent.Select(Deliver),
                Click("nav-audio-devices"),
                NoHorizontalOverflow(),
                FullViewWidth("audio-devices-view"),
            ]);
        Assert.True(audio.IsHidden("live-transcript-dock"));
        Assert.False(audio.IsShown("session-view"));
        Assert.Contains(audio.Posted, p => p.Contains("\"microphone-chooser\"", StringComparison.Ordinal) && p.Contains("\"visit\":1", StringComparison.Ordinal));

        var leftAudioAndEngines = RunAtSize(
            1280,
            800,
            [
                .. rig.Sent.Select(Deliver),
                Deliver("""{"type":"cloud-key","engine":"gemini","stored":false,"checked":false,"lastFour":null,"canChange":true,"feedback":null}"""),
                Click("nav-audio-devices"),
                Click("nav-engines"),
                TypeIn("gemini-key", "draft-secret-key"),
                Click("nav-outgoing"),
                NoHorizontalOverflow(),
            ]);
        Assert.Equal("", leftAudioAndEngines.FieldValues["gemini-key"]);
        Assert.Contains(leftAudioAndEngines.Posted, p => p.Contains("\"microphone-chooser\"", StringComparison.Ordinal) && p.Contains("\"visit\":null", StringComparison.Ordinal));
        Assert.True(leftAudioAndEngines.IsShown("outgoing-view"));

        var leftHotkeys = RunAtSize(
            1280,
            800,
            [
                .. rig.Sent.Select(Deliver),
                Click("nav-hotkeys"),
                Click("assign-off-hotkey"),
                Click("nav-profiles"),
            ]);
        Assert.Contains(leftHotkeys.Posted, p => p.Contains("\"stop-assigning-hotkey\"", StringComparison.Ordinal));
        Assert.True(leftHotkeys.IsHidden("hotkeys-view"));
        Assert.True(leftHotkeys.IsShown("profiles-view"));
    }

    [Fact]
    public void Non_session_dock_unhides_for_translating_headphone_test_and_entry_arrival_before_acknowledgment()
    {
        using var rig = new AppRig();
        var mic = rig.MakeEverythingPresent();
        mic.Sound = _ => 0.4f;
        rig.MakeHeadphonesPresent();
        rig.PageLoaded();
        var initial = rig.Sent.Select(Deliver).ToArray();

        // 1. Translating on a non-Session view unhides the dock and keeps #cancel + #session-microphone-level visible.
        var beforeTranslating = rig.Sent.Count;
        Assert.True((bool)rig.PageAsks("translating", 10)["accepted"]!);
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(150));
        var translating = RunAtSize(
            800,
            560,
            [
                .. initial,
                Click("nav-profiles"),
                .. rig.Sent.Skip(beforeTranslating).Select(Deliver),
                NoHorizontalOverflow(),
                WithinViewport("cancel"),
            ]);
        Assert.False(translating.IsHidden("live-transcript-dock"));
        Assert.True(translating.IsShown("cancel"));
        Assert.False(translating.IsDisabled("cancel"));
        Assert.True(translating.IsShown("session-microphone-level"));

        // 2. Entry arrival while on a non-Session view unhides the dock BEFORE revealTranslation and acknowledged.
        var beforeRelease = rig.Sent.Count;
        rig.Keyboard.Up(KeyboardKey.F8);
        rig.Settle();
        rig.Advance(TimeSpan.FromMilliseconds(50));
        rig.Steps.EndRecognize("テストです");
        rig.Steps.EndTranslate("This is a live translation.");
        rig.Steps.EndSynthesize();
        var entryView = rig.Sent.Skip(beforeRelease).Select(Deliver).ToArray();
        var onEntry = RunAtSize(
            800,
            560,
            [
                .. initial,
                Click("nav-profiles"),
                .. rig.Sent.Skip(beforeTranslating).Take(beforeRelease - beforeTranslating).Select(Deliver),
                .. entryView,
                TextInView("entry-1-translated"),
            ]);
        var latest = rig.Entry(1);
        var ack = onEntry.AcknowledgmentIndex(1, (int)latest["revision"]!);
        Assert.True(onEntry.TranslationVisibleWhenPosted[ack]);
        Assert.Contains("This is a live translation.", onEntry.ShownWhenPosted[ack], StringComparison.Ordinal);

        // 3. Headphone test active on a non-Session view unhides the dock with #headphone-test-status visible.
        Assert.True((bool)rig.PageAsks("off", 11)["accepted"]!);
        using var testRig = new AppRig();
        testRig.MakeEverythingPresent();
        testRig.MakeHeadphonesPresent();
        testRig.PageLoaded();
        var testInitial = testRig.Sent.Select(Deliver).ToArray();
        var testStart = testRig.Sent.Count;
        testRig.PageSays("""{"type":"intent","id":20,"name":"start-headphone-test","arguments":{}}""");
        var testing = RunAtSize(
            800,
            560,
            [
                .. testInitial,
                Click("nav-engines"),
                .. testRig.Sent.Skip(testStart).Select(Deliver),
                NoHorizontalOverflow(),
            ]);
        Assert.False(testing.IsHidden("live-transcript-dock"));
        Assert.True(testing.IsShown("headphone-test-status"));
        // An idle test holds nothing a cancel could stop: docked, Cancel speech keeps its slot unseen (G12).
        Assert.False(testing.IsShown("cancel"));
    }

    [Fact]
    public void Long_translation_with_notices_and_live_capture_keeps_both_translation_and_mic_meter_visible_at_800x560()
    {
        using var rig = new AppRig(gemini: new ScriptedGeminiEngine());
        var mic = rig.MakeEverythingPresent();
        mic.Sound = _ => 0.45f;
        rig.PageLoaded();
        Assert.True(rig.Settings.SetOutgoingOriginalVolume(0.5).IsSaved);
        rig.PageSays(AppRig.EnterGeminiKey(40, "synthetic-key-only-for-tests"));
        rig.PageSays("""
            {"type":"intent","id":41,"name":"create-profile","arguments":{
                "name":"Second profile","userLanguage":"ja","callLanguage":"en","context":""}}
            """);
        rig.Tap(KeyboardKey.F9);
        var openedAt = rig.Sent.Count;
        rig.Hold();
        rig.Steps.EndRecognize("長い翻訳のテストです");
        rig.Keyboard.Down(KeyboardKey.F8);
        rig.Advance(TimeSpan.FromMilliseconds(100));
        const string longTranslation =
            "Gather at the north entrance when the doors open. Leave the equipment in the truck and tell the night crew we will be back after lunch. " +
            "Ask them to keep the hallway clear and call us if the delivery arrives early so nobody blocks the loading dock while we move the remaining boxes inside before rain starts.";
        rig.Steps.EndTranslate(longTranslation);
        rig.Steps.EndSynthesize();
        rig.Advance(TimeSpan.FromSeconds(1));

        var page = RunAtSize(
            800,
            560,
            [
                .. rig.Sent.Take(openedAt).Select(Deliver),
                Click("nav-outgoing"),
                .. rig.Sent.Skip(openedAt).Select(Deliver),
                ControlsFit("#session-microphone-reading", "#session-microphone-level"),
            ]);
        var latest = rig.Entry(1);
        var ack = page.AcknowledgmentIndex(1, (int)latest["revision"]!);
        Assert.True(page.TranslationVisibleWhenPosted[ack], "Long translation was clipped when acknowledged.");
        Assert.True(page.IsShown("session-microphone-level"));
    }

    [Fact]
    public void Long_call_app_name_does_not_overflow_status_header_at_800x560()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        const string longName = "Microsoft Teams (work or school) for Enterprise Communications and Meetings";
        rig.Edge.AddProcess(100, 0, 200, @"C:\Apps\Teams.exe", longName, "Microsoft");
        Assert.True(rig.Settings.ChooseCallApp(new CallAppChoice(@"C:\Apps\Teams.exe", longName, "Microsoft")).IsSaved);
        rig.PageLoaded();
        Assert.True((bool)rig.PageAsksIncoming("on", 50)["accepted"]!);
        rig.Settle();

        var page = RunAtSize(
            800,
            560,
            [
                .. rig.Sent.Select(Deliver),
                NoHorizontalOverflow(),
                ControlsFit(".status", ".seg, .chip"),
            ]);
        Assert.True(page.IsShown("incoming-now"));
    }

    [Fact]
    public void Capture_screenshot_writes_a_valid_png()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Settle();
        using var scratch = new ScratchFolder();
        var shot = scratch.File("shell.png");

        CaptureScreenshot(shot, 1280, 800, [.. rig.Sent.Select(Deliver)]);

        var bytes = File.ReadAllBytes(shot);
        Assert.True(bytes.Length > 1000, "Screenshot PNG was unexpectedly small.");
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, bytes[..8]);
    }

    [Theory]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(680, 480, ThemeChoice.Dark)]
    [InlineData(680, 480, ThemeChoice.Light)]
    public void Shell_and_views_fit_without_horizontal_overflow_at_asserted_minimum_and_clamped_css_viewports(
        int cssWidth, int cssHeight, ThemeChoice theme)
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.MakeHeadphonesPresent();
        Assert.True(rig.Settings.ChooseTheme(theme).IsSaved);
        rig.PageLoaded();
        rig.Settle();

        var run = RunAtCssViewport(
            cssWidth,
            cssHeight,
            [
                .. rig.Sent.Select(Deliver),
                NoHorizontalOverflow(),
                ControlsFit(".rail", ".nav-item"),
                ControlsFit(".status", ".seg, .chip"),
                Click("nav-profiles"),
                NoHorizontalOverflow(),
                Click("nav-engines"),
                NoHorizontalOverflow(),
                Click("nav-audio-devices"),
                NoHorizontalOverflow(),
                Click("nav-outgoing"),
                NoHorizontalOverflow(),
                Click("nav-incoming"),
                NoHorizontalOverflow(),
                Click("nav-hotkeys"),
                NoHorizontalOverflow(),
                Click("nav-voices"),
                NoHorizontalOverflow(),
                Click("nav-general"),
                NoHorizontalOverflow(),
            ]);

        Assert.Equal(cssWidth, run.ViewportWidth);
        Assert.Equal(cssHeight, run.ViewportHeight);
    }

    [Fact]
    public void Removing_sub_700_media_rules_eliminates_the_700_to_704_header_layout_cliff()
    {
        using var rig = new AppRig();
        rig.MakeEverythingPresent();
        rig.PageLoaded();
        rig.Settle();

        var at700 = RunAtCssViewport(700, 580, [.. rig.Sent.Select(Deliver), ReadStyle(".status", "height"), ReadStyle("#engine-chip", "height")]);
        var at704 = RunAtCssViewport(704, 580, [.. rig.Sent.Select(Deliver), ReadStyle(".status", "height"), ReadStyle("#engine-chip", "height")]);

        Assert.Equal(at700.Styles["#engine-chip height"], at704.Styles["#engine-chip height"]);
        Assert.Equal(at700.Styles[".status height"], at704.Styles[".status height"]);
    }

    private static double ContrastRatio(string hexA, string hexB)
    {
        var a = Luminance(hexA);
        var b = Luminance(hexB);
        var lighter = Math.Max(a, b);
        var darker = Math.Min(a, b);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double Luminance(string hex)
    {
        var r = Linear(int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0);
        var g = Linear(int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0);
        var b = Linear(int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0);
        return (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
    }

    private static double Linear(double channel) =>
        channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);

    [GeneratedRegex(@":root(\[data-theme=""light""\])? \{[^}]*\}")]
    private static partial Regex ThemeBlock();

    [GeneratedRegex(@"(--[\w-]+):\s*(#[0-9a-fA-F]{6})\b")]
    private static partial Regex TokenHex();
}
