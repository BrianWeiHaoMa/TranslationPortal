using System.Text.Json;
using System.Windows.Forms;
using TranslationPortal.Settings;
using TranslationPortal.Window;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Open mic sensitivity on Settings → Outgoing (G9, G23, State: Settings), operated with the browser's own pointer and
/// key input: three stops in one Tab stop inside Open mic timing, settable while Push-to-talk dims the group and dimmed
/// with it, the saved stop the only one marked, quick choices saved in the order made, a refused save leaving the saved
/// stop marked, and the group whole inside its card at the usual and smallest windows, at 150 %, docked or not, in both
/// themes.
/// </summary>
public sealed class OpenMicTuningPageTests
{
    private static readonly string[] Stops = ["low", "normal", "high"];

    public static TheoryData<int, int, bool, ThemeChoice> Viewports()
    {
        TheoryData<int, int, bool, ThemeChoice> cases = new();
        // 1280 × 800 docked and not; 800 × 580; the smallest window at 150 % (533 × 387 CSS pixels).
        foreach (var (width, height, docked) in new[] { (1280, 800, false), (1280, 800, true), (800, 580, false), (533, 387, true) })
        {
            cases.Add(width, height, docked, ThemeChoice.Light);
            cases.Add(width, height, docked, ThemeChoice.Dark);
        }

        return cases;
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public void Every_stop_is_chosen_by_pointer_and_by_keys_under_either_capture_style_and_the_group_fits_its_card(int width, int height, bool docked, ThemeChoice theme)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        if (docked)
        {
            Assert.True((bool)app.PageAsks("translating", id: 900)["accepted"]!);
        }

        app.Settle();
        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            var relayed = 0;
            page.ClickId("nav-outgoing");
            Assert.Equal("Open mic sensitivity", page.TextOf("open-mic-sensitivity-label"));
            Assert.Equal("LowNormalHigh", page.TextOf("open-mic-sensitivity"));
            Assert.StartsWith("Default: Normal.", page.TextOf("open-mic-sensitivity-hint"), StringComparison.Ordinal);
            AssertChosen(page, "normal");

            // Push-to-talk is chosen: the group and its label are dimmed, and every stop is still settable.
            AssertDimmed(page, dimmed: true);
            AssertFits(page, docked);
            foreach (var stop in new[] { "high", "low" })
            {
                page.ClickId(Button(stop));
                relayed = page.Relay(app, relayed);
                AssertChosen(page, stop);
                Assert.Equal(stop, app.Settings.Current.OpenMicSensitivity.StoredName());
            }

            page.Key("End", 0x23);
            relayed = page.Relay(app, relayed);
            AssertChosen(page, "high");
            Assert.Equal(Button("high"), page.Evaluate<string>("document.activeElement.id"));

            // Open mic chosen: no longer dimmed, and the keys go on from the saved stop.
            page.ClickId("outgoing-capture-open-mic");
            relayed = page.Relay(app, relayed);
            Assert.Equal(OutgoingCaptureStyle.OpenMic, app.Settings.Current.OutgoingCaptureStyle);
            AssertDimmed(page, dimmed: false);
            page.ClickId(Button("normal"));
            relayed = page.Relay(app, relayed);
            AssertChosen(page, "normal");
            page.Key("ArrowLeft", 0x25);
            relayed = page.Relay(app, relayed);
            AssertChosen(page, "low");
            Assert.Equal(Button("low"), page.Evaluate<string>("document.activeElement.id"));
            page.Key("ArrowRight", 0x27);
            page.Key("ArrowRight", 0x27);
            relayed = page.Relay(app, relayed);
            AssertChosen(page, "high");
            page.Key("Home", 0x24);
            relayed = page.Relay(app, relayed);
            AssertChosen(page, "low");
            Assert.Equal(OpenMicSensitivity.Low, app.Settings.Current.OpenMicSensitivity);
            Assert.Equal(Button("low"), page.Evaluate<string>("document.activeElement.id"));
            AssertFits(page, docked);
            return 0;
        });
    }

    [Fact]
    public void Quick_choices_are_saved_in_the_order_made_and_the_last_one_made_stays()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            page.ClickId(Button("high"));
            page.ClickId(Button("low"));
            page.ClickId(Button("high"));
            // Nothing is marked before the host says it is saved.
            AssertChosen(page, "normal", tabStop: "high");
            Assert.Equal(["high", "low", "high"], page.Intents().Select(intent => JsonDocument.Parse(intent).RootElement.GetProperty("arguments").GetProperty("value").GetString()));

            page.Relay(app, 0);
            AssertChosen(page, "high");
            Assert.Equal(OpenMicSensitivity.High, app.Settings.Current.OpenMicSensitivity);
            return 0;
        });
    }

    [Fact]
    public void A_refused_save_keeps_the_saved_stop_marked_and_the_next_choice_still_saves()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent();
        app.PageLoaded();
        app.Settle();
        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            page.ClickId(Button("low"));
            using (app.DenyCreatingSettingsFiles())
            {
                page.Relay(app, 0);
            }

            AssertChosen(page, "normal");
            Assert.Equal(OpenMicSensitivity.Normal, app.Settings.Current.OpenMicSensitivity);
            Assert.Contains("could not be saved", page.TextOf("save-feedback"), StringComparison.Ordinal);

            page.ClickId(Button("low"));
            page.Relay(app, 1);
            AssertChosen(page, "low");
            Assert.Equal(OpenMicSensitivity.Low, app.Settings.Current.OpenMicSensitivity);

            // By keys: after a refused save the arrows go on from the stop focus stands on, not from the saved one.
            page.Key("ArrowRight", 0x27);
            using (app.DenyCreatingSettingsFiles())
            {
                page.Relay(app, 2);
            }

            AssertChosen(page, "low");
            Assert.Equal(Button("normal"), page.Evaluate<string>("document.activeElement.id"));
            page.Key("ArrowRight", 0x27);
            page.Relay(app, 3);
            AssertChosen(page, "high");
            Assert.Equal(OpenMicSensitivity.High, app.Settings.Current.OpenMicSensitivity);
            return 0;
        });
    }

    public static TheoryData<int, int, ThemeChoice, bool> MeterViewports()
    {
        TheoryData<int, int, ThemeChoice, bool> cases = new();
        cases.Add(1280, 800, ThemeChoice.Light, false);
        cases.Add(1280, 800, ThemeChoice.Dark, true);
        cases.Add(800, 580, ThemeChoice.Dark, false);
        cases.Add(800, 580, ThemeChoice.Light, true);
        cases.Add(533, 387, ThemeChoice.Light, true);
        cases.Add(533, 387, ThemeChoice.Dark, false);
        return cases;
    }

    // Test timing in off, by pointer and by keys, under push-to-talk (the group dimmed) and open mic: the microphone
    // opens only for the test, the meter goes from listening through speech and its pause to the cut without moving
    // anything, and Stop or leaving the view closes the microphone at once.
    [Theory]
    [MemberData(nameof(MeterViewports))]
    public void Test_timing_shows_speech_its_pause_and_the_cut_and_ends_with_stop_or_leaving(int width, int height, ThemeChoice theme, bool openMic)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        var microphone = app.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(app.Settings.SetOpenMicPauseMilliseconds(600).IsSaved);
        if (openMic)
        {
            Assert.True(app.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        }

        app.PageLoaded();
        app.Settle();
        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            var relayed = RelayAll(page, app, 0);
            Assert.Empty(microphone.Streams);
            Assert.Equal("Test timing", page.TextOf("open-mic-test"));
            Assert.Equal("0.0 / 0.6 s", page.TextOf("open-mic-meter-pause-value"));
            AssertMeterFits(page);
            var resting = MeterHeight(page);

            page.ClickId("open-mic-test");
            relayed = RelayAll(page, app, relayed);
            Assert.True(microphone.Stream!.IsRunning);
            Assert.Equal("Stop", page.TextOf("open-mic-test"));
            Assert.Equal("true", page.Evaluate<string>("document.getElementById('open-mic-test').getAttribute('aria-pressed')"));

            microphone.Feed([.. Speech, .. new float[16_000]]);
            var statuses = Speak(page, app, TimeSpan.FromSeconds(3));
            Assert.Equal(["Listening…", "Speech detected", "Pause: ends when a bar fills", "Listening…"],
                statuses.Where((status, index) => status.Length > 0 && (index == 0 || statuses[index - 1] != status)).Take(4));
            Assert.Matches(@"^Last utterance: \d+\.\d s, ended by its pause\.$", page.TextOf("open-mic-meter-last"));
            Assert.Equal(resting, MeterHeight(page), 1);
            AssertMeterFits(page);
            Assert.Empty(app.EntriesSent);

            // Stop by Enter on the focused button, start again by Space.
            Assert.Equal("open-mic-test", page.Evaluate<string>("document.activeElement.id"));
            page.KeyWithText("Enter", 0x0D, "\r");
            relayed = RelayAll(page, app, relayed);
            Assert.True(microphone.Stream.IsDisposed);
            Assert.Equal("Test timing", page.TextOf("open-mic-test"));
            Assert.Equal("0.0 / 0.6 s", page.TextOf("open-mic-meter-pause-value"));
            page.KeyWithText(" ", 0x20, " ");
            relayed = RelayAll(page, app, relayed);
            Assert.Equal(2, microphone.Streams.Count);
            Assert.True(microphone.Stream!.IsRunning);
            Assert.Equal(resting, MeterHeight(page), 1);

            // The microphone going missing ends the test with its reason in place of the note, moving nothing.
            microphone.Remove();
            Speak(page, app, TimeSpan.FromMilliseconds(200));
            relayed = RelayAll(page, app, relayed);
            Assert.True(microphone.Stream.IsDisposed);
            Assert.Equal("The microphone went missing.", page.TextOf("open-mic-meter-note"));
            Assert.Equal(resting, MeterHeight(page), 1);
            AssertMeterFits(page);

            page.ClickId("nav-general");
            RelayAll(page, app, relayed);
            Assert.True(microphone.Stream.IsDisposed);
            return 0;
        });
    }

    [Fact]
    public void Switching_to_pass_through_or_live_open_mic_after_a_test_failure_replaces_the_error_note()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(app.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        app.PageLoaded();
        app.Settle();
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            var relayed = RelayAll(page, app, 0);
            microphone.RefusesToOpen = true;
            page.ClickId("open-mic-test");
            relayed = RelayAll(page, app, relayed);
            Assert.Equal("The microphone could not be opened.", page.TextOf("open-mic-meter-note"));

            // Direct Off -> Pass-through by pointer: no emitted view shows the stale error.
            microphone.RefusesToOpen = false;
            var sentBefore = app.Sent.Count;
            page.ClickId("outgoing-pass-through");
            relayed = RelayAll(page, app, relayed);
            Assert.DoesNotContain(app.Sent.Skip(sentBefore), message => message.Contains("The microphone could not be opened.", StringComparison.Ordinal));
            Assert.StartsWith("Not in Pass-through", page.TextOf("open-mic-meter-note"), StringComparison.Ordinal);

            // Return to Off, trigger a fresh failure, then switch directly Off -> Translating by keyboard Enter.
            app.Advance(TimeSpan.FromMilliseconds(250));
            page.ClickId("outgoing-off");
            relayed = RelayAll(page, app, relayed);
            app.Advance(TimeSpan.FromSeconds(10));
            microphone.RefusesToOpen = true;
            page.ClickId("open-mic-test");
            relayed = RelayAll(page, app, relayed);
            Assert.Equal("The microphone could not be opened.", page.TextOf("open-mic-meter-note"));

            microphone.RefusesToOpen = false;
            sentBefore = app.Sent.Count;
            page.Evaluate<bool>("document.getElementById('outgoing-translating').focus() === undefined");
            page.KeyWithText("Enter", 0x0D, "\r");
            RelayAll(page, app, relayed);
            Assert.DoesNotContain(app.Sent.Skip(sentBefore), message => message.Contains("The microphone could not be opened.", StringComparison.Ordinal));
            Assert.Equal("Showing open mic as it runs now.", page.TextOf("open-mic-meter-note"));
            return 0;
        });
    }

    [Fact]
    public void Test_timing_is_disabled_with_its_reason_in_pass_through_and_offered_again_in_off()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True((bool)app.PageAsks("pass-through", id: 900)["accepted"]!);
        app.PageLoaded();
        app.Settle();
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            var relayed = RelayAll(page, app, 0);
            Assert.True(page.Evaluate<bool>("document.getElementById('open-mic-test').disabled"));
            Assert.StartsWith("Not in Pass-through", page.TextOf("open-mic-meter-note"), StringComparison.Ordinal);
            page.ClickId("open-mic-test");
            Assert.Equal(relayed, RelayAll(page, app, relayed));

            page.ClickId("nav-session");
            relayed = RelayAll(page, app, relayed);
            Assert.True((bool)app.PageAsks("off", id: 901)["accepted"]!);
            app.Settle();
            foreach (var message in app.Sent.ToArray())
            {
                page.Deliver(message);
            }

            page.ClickId("nav-outgoing");
            relayed = RelayAll(page, app, relayed);
            Assert.False(page.Evaluate<bool>("document.getElementById('open-mic-test').disabled"));
            page.ClickId("open-mic-test");
            RelayAll(page, app, relayed);
            Assert.True(microphone.Stream!.IsRunning);
            return 0;
        });
    }

    // The quit question over the view (asked while Incoming is on), or the window hidden, ends the visit's test at once.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_quit_question_or_hiding_the_window_ends_the_test(bool question)
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent(DirectionsRig.Mono16k);
        app.MakeHeadphonesPresent();
        app.Edge.AddProcess(100, 0, 200, @"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.", format: new(16_000, 1));
        app.Settle();
        Assert.True(app.Settings.ChooseCallApp(new(@"C:\Apps\Discord\Discord.exe", "Discord", "Discord Inc.")).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsksIncoming("on", 900)["accepted"]!);
        app.Settle();
        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            var relayed = RelayAll(page, app, 0);
            page.ClickId("open-mic-test");
            relayed = RelayAll(page, app, relayed);
            Assert.True(microphone.Stream!.IsRunning);

            var before = app.Sent.Count;
            if (question)
            {
                app.WindowThread.Run(() => Assert.True(app.Host.HoldClose(CloseReason.UserClosing)));
            }
            else
            {
                app.WindowThread.Run(() => app.Host.WindowVisibilityChanged(false));
            }

            app.Settle();
            foreach (var message in app.Sent.Skip(before).ToArray())
            {
                page.Deliver(message);
            }

            RelayAll(page, app, relayed);
            Assert.True(microphone.Stream.IsDisposed);
            Assert.Equal("Test timing", page.TextOf("open-mic-test"));
            Assert.Equal(question, page.Evaluate<bool>("document.getElementById('quit-question').checkVisibility()"));
            return 0;
        });
    }

    // While open mic runs in a headphone test, the meter shows its utterances without a test of its own, docked beside
    // the transcript.
    [Fact]
    public void A_running_open_mic_headphone_test_is_shown_live_and_fits_docked()
    {
        using var app = new AppRig();
        var microphone = app.MakeEverythingPresent(DirectionsRig.Mono16k);
        app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
        Assert.True(app.Settings.SetOpenMicPauseMilliseconds(600).IsSaved);
        app.PageLoaded();
        Assert.True((bool)app.PageAsks(900, "start-headphone-test")["accepted"]!);
        app.Settle();
        OperateAtCssViewport(533, 387, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            RelayAll(page, app, 0);
            Assert.True(page.Evaluate<bool>("document.getElementById('open-mic-test').disabled"));
            Assert.Equal("Showing open mic as it runs now.", page.TextOf("open-mic-meter-note"));

            microphone.Feed([.. Speech, .. new float[16_000]]);
            var statuses = Speak(page, app, TimeSpan.FromSeconds(3));
            Assert.Contains("Speech detected", statuses);
            Assert.Matches(@"ended by its pause\.$", page.TextOf("open-mic-meter-last"));
            AssertMeterFits(page);

            // Choosing Push-to-talk ends the live meter; the last cut stays readable.
            page.ClickId("outgoing-capture-push-to-talk");
            var relayed = RelayAll(page, app, 0);
            Assert.True(page.Evaluate<bool>("document.getElementById('open-mic-test').disabled"));
            Assert.Matches(@"ended by its pause\.$", page.TextOf("open-mic-meter-last"));

            // A later visit starts from nothing shown.
            page.ClickId("nav-general");
            page.ClickId("nav-outgoing");
            RelayAll(page, app, relayed);
            Assert.Equal("", page.TextOf("open-mic-meter-last"));
            return 0;
        });
    }

    // Only this visit's readings show, and the longest (a 60 s maximum) narrows nothing: the numbers have their column.
    [Fact]
    public void Only_this_visits_readings_show_and_the_bars_keep_their_width_as_they_grow()
    {
        using var app = new AppRig();
        app.MakeEverythingPresent(DirectionsRig.Mono16k);
        Assert.True(app.Settings.SetOpenMicMaximumMilliseconds(60_000).IsSaved);
        app.PageLoaded();
        app.Settle();
        OperateAtCssViewport(533, 387, [.. app.Sent.Select(Deliver)], "", page =>
        {
            page.ClickId("nav-outgoing");
            var relayed = RelayAll(page, app, 0);
            page.ClickId("open-mic-test");
            RelayAll(page, app, relayed);
            const string Widths = "['level', 'pause', 'length'].map((key) => document.getElementById('open-mic-meter-' + key).getBoundingClientRect().width)";
            var resting = page.Evaluate<double[]>(Widths);
            // A reading for another visit is not this page's to show.
            page.Deliver("""
                {"type":"open-mic-meter","visit":2,"live":false,"phase":"speaking","speechMilliseconds":3000,"maximumMilliseconds":60000,
                 "pauseMilliseconds":0,"pauseLengthMilliseconds":5000,"ends":0,"lastCut":null,"lastLengthMilliseconds":0,"peak":0.5}
                """);
            Assert.Equal("0.0 / 60.0 s", page.TextOf("open-mic-meter-length-value"));
            page.Deliver("""
                {"type":"open-mic-meter","visit":1,"live":false,"phase":"pause","speechMilliseconds":59800,"maximumMilliseconds":60000,
                 "pauseMilliseconds":4900,"pauseLengthMilliseconds":5000,"ends":0,"lastCut":null,"lastLengthMilliseconds":0,"peak":0.5}
                """);
            Assert.Equal("59.8 / 60.0 s", page.TextOf("open-mic-meter-length-value"));
            Assert.Equal(resting, page.Evaluate<double[]>(Widths));
            AssertMeterFits(page);
            return 0;
        });
    }

    private static readonly float[] Speech = [.. SpeechSamples.Vowels(2 * 16_000).Select(sample => sample * 0.03f)];

    // The page's intents and its meter visits go to the app in the order posted, then the app's messages to the page.
    private static int RelayAll(PointerSession page, AppRig app, int posted)
    {
        var messages = page.Evaluate<string[]>(
            "window.standInPosted.filter((message) => ['intent', 'open-mic-meter-visit'].includes(JSON.parse(message).type))");
        var sentBefore = app.Sent.Count;
        foreach (var message in messages.Skip(posted))
        {
            app.PageSays(message);
        }

        app.Settle();
        foreach (var message in app.Sent.Skip(sentBefore).ToArray())
        {
            page.Deliver(message);
        }

        return messages.Length;
    }

    // Advances the app's clock in small steps, handing the page each message as it comes, and returns the status line seen at each.
    private static List<string> Speak(PointerSession page, AppRig app, TimeSpan span)
    {
        var statuses = new List<string>();
        var delivered = app.Sent.Count;
        for (var done = TimeSpan.Zero; done < span; done += TimeSpan.FromMilliseconds(20))
        {
            app.Advance(TimeSpan.FromMilliseconds(20));
            foreach (var message in app.Sent.Skip(delivered).ToArray())
            {
                page.Deliver(message);
            }

            delivered = app.Sent.Count;
            statuses.Add(page.TextOf("open-mic-meter-status"));
        }

        return statuses;
    }

    private static double MeterHeight(PointerSession page) =>
        page.Evaluate<double>("document.getElementById('open-mic-meter').getBoundingClientRect().height");

    // The meter lies inside its card, nothing in it clipped or covered, and the view spills nothing sideways.
    private static void AssertMeterFits(PointerSession page)
    {
        var problem = page.Evaluate<string>("""
            (() => {
              const meter = document.getElementById('open-mic-meter');
              const test = document.getElementById('open-mic-test');
              meter.scrollIntoView({ block: 'nearest' });
              const card = meter.closest('.card').getBoundingClientRect();
              const view = meter.closest('.page');
              if (view.scrollWidth > view.clientWidth + 1 || view.getBoundingClientRect().right > innerWidth + 0.5) return 'the view spills sideways';
              for (const node of meter.querySelectorAll('button, meter, span, p')) {
                const box = node.getBoundingClientRect();
                if (box.width === 0) continue;
                if (box.left < card.left - 0.5 || box.right > card.right + 0.5) return node.id + ' leaves its card';
                if (node.scrollWidth > node.clientWidth + 1) return node.id + ' clips its words';
              }
              test.scrollIntoView({ block: 'nearest' });
              const box = test.getBoundingClientRect();
              if (box.height < 30 || box.width < 44) return 'Test timing is ' + box.width + ' x ' + box.height;
              const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
              if (!test.contains(hit)) return 'Test timing is covered by ' + (hit?.id || hit?.className);
              return '';
            })()
            """);
        Assert.Equal("", problem);
    }

    private static string Button(string stop) => $"open-mic-sensitivity-{stop}";

    private static void AssertChosen(PointerSession page, string chosen, string? tabStop = null)
    {
        foreach (var stop in Stops)
        {
            var id = Button(stop);
            Assert.Equal(stop == chosen ? "true" : "false", page.Evaluate<string>($"document.getElementById('{id}').getAttribute('aria-checked')"));
            Assert.Equal(stop == (tabStop ?? chosen) ? 0 : -1, page.Evaluate<int>($"document.getElementById('{id}').tabIndex"));
            Assert.False(page.Evaluate<bool>($"document.getElementById('{id}').disabled"), $"{id} is disabled.");
        }
    }

    // Dimmed as the rest of Open mic timing is: its label in the dim colour, nothing faded or disabled.
    private static void AssertDimmed(PointerSession page, bool dimmed)
    {
        var problem = page.Evaluate<string>($$"""
            (() => {
              const group = document.getElementById('open-mic-timing');
              const probe = document.createElement('span');
              probe.style.color = 'var(--text-3)';
              group.append(probe);
              const dim = getComputedStyle(probe).color;
              probe.remove();
              const label = document.getElementById('open-mic-sensitivity-label');
              if ((getComputedStyle(label).color === dim) !== {{(dimmed ? "true" : "false")}}) return 'the label is ' + getComputedStyle(label).color;
              for (const node of [label, ...document.querySelectorAll('#open-mic-sensitivity, #open-mic-sensitivity .seg')]) {
                if (getComputedStyle(node).opacity !== '1') return node.id + ' is faded';
              }
              return '';
            })()
            """);
        Assert.Equal("", problem);
    }

    // The group, its hint and each stop lie inside the card, unclipped and at least 44 × 30 CSS pixels, nothing spills
    // sideways, and while translating the transcript is docked beside or below the view.
    private static void AssertFits(PointerSession page, bool docked)
    {
        var problem = page.Evaluate<string>($$"""
            (() => {
              const group = document.getElementById('open-mic-sensitivity');
              const hint = document.getElementById('open-mic-sensitivity-hint');
              hint.scrollIntoView({ block: 'nearest' });
              const card = group.closest('.card').getBoundingClientRect();
              // The view's own page, since the stand-in host's log of posted messages widens the document itself.
              const view = group.closest('.page');
              if (view.scrollWidth > view.clientWidth + 1 || view.getBoundingClientRect().right > innerWidth + 0.5) return 'the view spills sideways';
              const hintBox = hint.getBoundingClientRect();
              if (hintBox.left < card.left - 0.5 || hintBox.right > card.right + 0.5) return 'the hint leaves its card';
              if (hint.scrollWidth > hint.clientWidth + 1) return 'the hint clips its words';
              for (const button of group.querySelectorAll('.seg')) {
                const box = button.getBoundingClientRect();
                if (box.width < 44 || box.height < 30) return button.id + ' is ' + box.width + ' x ' + box.height;
                if (box.left < card.left - 0.5 || box.right > card.right + 0.5) return button.id + ' leaves its card';
                if (box.right > innerWidth + 0.5 || box.bottom > innerHeight + 0.5 || box.top < 0) return button.id + ' is out of sight';
                if (button.scrollWidth > button.clientWidth + 1) return button.id + ' clips its words';
                const hit = document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2);
                if (!button.contains(hit)) return button.id + ' is covered by ' + (hit?.id || hit?.className);
              }
              const dock = document.getElementById('live-transcript-dock');
              const dockShown = !!dock && getComputedStyle(dock).display !== 'none' && dock.getBoundingClientRect().height > 0
                && document.getElementById('session-view').parentElement === dock;
              if ({{(docked ? "true" : "false")}} !== dockShown) return 'docked transcript shown: ' + dockShown;
              return '';
            })()
            """);
        Assert.Equal("", problem);
    }
}
