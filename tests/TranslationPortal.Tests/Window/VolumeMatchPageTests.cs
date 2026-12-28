using System.Text.Json.Nodes;
using TranslationPortal.Engines;
using TranslationPortal.Hotkeys;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Support;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Match my volume through the shipped page and the composed app (G1, G6, G7, G12, G23, G24, G26, G28, G29, G31): what
/// is told before anything is recorded, one spoken sentence, its result heard, applied and undone, and the refusals.
/// </summary>
public sealed class VolumeMatchPageTests
{
    private const string Result = "Match your mic at 50% · Translated voice 40% → 25%";

    [Theory]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    [InlineData(533, 387, false)]
    [InlineData(533, 387, true)]
    public void One_sentence_is_matched_heard_applied_and_undone_from_Outgoing(int width, int height, bool collapsed)
    {
        using var app = new AppRig();
        VolumeMatchPage.Operate(app, VolumeMatchPage.Ready(app), page =>
        {
            var headphones = page.Headphones!;
            page.OpenPanel();
            Assert.Empty(page.Page.Intents());
            Assert.Equal("Test uses Local engine · Stays on this PC · Free", page.Text("volume-match-engine"));
            page.StartTest();
            if (collapsed)
            {
                page.Press("dock-minimize");
            }

            Assert.Equal("Hold F8 and say one sentence at your normal call volume.", page.Text(VolumeMatchPage.Status));
            Assert.Contains("headphone test", page.Page.TextOf("outgoing-now"), StringComparison.Ordinal);
            Assert.True(page.Shows(VolumeMatchPage.Cancel));
            Assert.False(page.Shows("cancel"));
            page.Speak();
            Assert.Equal("Translating your sentence. Only you will hear it.", page.Text(VolumeMatchPage.Status));
            Assert.True(page.Shows(VolumeMatchPage.Cancel));
            page.Voice();

            Assert.Equal(Result, page.Text(VolumeMatchPage.Status));
            Assert.Contains("microphone or distance", page.Text("volume-match-about"), StringComparison.Ordinal);
            Assert.Equal(40, page.Slider());
            Assert.False((bool)app.View["headphoneTest"]!["active"]!);

            // The idle microphone's lease ends ten seconds after the test; the result does not need it.
            var steps = app.Local.Steps.Count;
            app.Advance(TimeSpan.FromSeconds(11));
            page.Relay();
            var heard = headphones.Handed.Length;
            page.Press(VolumeMatchPage.Preview);
            Assert.True(page.Shows(VolumeMatchPage.Stop));
            app.Advance(TimeSpan.FromSeconds(1));
            page.Relay();
            Assert.Equal(0.0625f, Level(headphones.Handed[heard..]), 0.004f);
            Assert.True(page.Shows(VolumeMatchPage.Preview));
            Assert.Equal(steps, app.Local.Steps.Count);

            // Pressed and not yet saved, nothing shown has moved.
            page.Click(VolumeMatchPage.Apply);
            Assert.Equal((40, 0.4), (page.Slider(), app.Settings.Current.OutgoingVoiceVolume));
            Assert.Equal(Result, page.Text(VolumeMatchPage.Status));
            page.Relay();
            Assert.Equal("Translated voice is now 25%. It was 40%.", page.Text(VolumeMatchPage.Status));
            Assert.Equal(VolumeMatchPage.Status, page.Focused());
            Assert.Equal(0.25, app.Settings.Current.OutgoingVoiceVolume, 0.01);
            Assert.Equal(25, page.Slider(), 0.5);
            Assert.Equal((0.5, 0.6), (app.Settings.Current.OutgoingOriginalVolume, app.Settings.Current.MonitorVolume));
            page.Press(VolumeMatchPage.Undo);
            Assert.Equal(0.4, app.Settings.Current.OutgoingVoiceVolume);
            Assert.Equal(40, page.Slider());
            Assert.Equal(VolumeMatchPage.Status, page.Focused());
            Assert.True(page.Shows(VolumeMatchPage.Start));
            Assert.Empty(app.ClipFrames());
        }, width, height);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_engine_and_a_possible_charge_are_told_before_recording_and_an_earlier_disclosure_records_nothing(bool preparing)
    {
        using var app = new AppRig();
        VolumeMatchPage.Operate(app, VolumeMatchPage.Ready(app), page =>
        {
            page.OpenPanel();
            using var held = preparing ? app.Local.HoldPreparation() : null;
            if (preparing)
            {
                page.Press(VolumeMatchPage.Start);
                Assert.Equal("Getting the headphone test ready.", page.Text(VolumeMatchPage.Status));
            }

            // The page still shows Local while Gemini, ready, is chosen.
            app.Gemini.SetReady(true);
            Assert.True(app.Settings.ChooseEngine(EngineName.Gemini).IsSaved);
            app.WaitForView(view => (string?)view["engine"]!["name"] == "gemini");
            Assert.StartsWith("Test uses Local engine", page.Text("volume-match-engine"), StringComparison.Ordinal);
            if (preparing)
            {
                held!.Finish();
                app.Settle();
            }
            else
            {
                page.Page.ClickId(VolumeMatchPage.Start);
                page.HandToApp();
            }

            page.HandToPage();
            page.Speak();
            Assert.Null((string?)app.View["volumeMatch"]!["activeToken"]);
            Assert.Empty(app.Steps.Given<RecognizeGiven>());
            Assert.Equal(1, page.Showing("The test or its settings changed."));
            Assert.Equal("Test uses Gemini · Sent to Google · Each test can cost money", page.Text("volume-match-engine"));

            page.StartTest();
            page.Speak();
            page.Voice();
            Assert.Equal(Result, page.Text(VolumeMatchPage.Status));
            Assert.Empty(app.Local.Steps);
            // Try again follows the same line, so a change since the result is told before the next recording too.
            Assert.Equal("Try again", page.Text(VolumeMatchPage.Start));
            Assert.True(app.Settings.ChooseEngine(EngineName.Local).IsSaved);
            app.WaitForView(view => (string?)view["engine"]!["name"] == "local");
            page.Page.ClickId(VolumeMatchPage.Start);
            page.Relay();
            page.Speak();
            Assert.Empty(app.Local.Steps);
            Assert.StartsWith("Test uses Local engine", page.Text("volume-match-engine"), StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("translating", false)]
    [InlineData("pass-through", false)]
    [InlineData("translating", true)]
    public void A_live_or_starting_call_is_never_switched_off_for_a_test(string mode, bool pending)
    {
        using var app = new AppRig();
        VolumeMatchPage.Operate(app, VolumeMatchPage.Ready(app), page =>
        {
            page.OpenPanel();
            using var held = pending ? app.Local.HoldPreparation() : null;
            Assert.True((bool)(pending ? app.PageAsks(900, "outgoing-mode", new() { ["mode"] = mode }) : app.PageAsks(mode, 900))["accepted"]!);
            Assert.Equal(pending, (bool)app.View["outgoing"]!["translatingPending"]!);

            // Asked from the view shown before the switch.
            page.Page.ClickId(VolumeMatchPage.Start);
            page.HandToApp();
            Assert.Null((string?)app.View["volumeMatch"]!["activeToken"]);
            page.HandToPage();
            Assert.False(page.Shows(VolumeMatchPage.Start));
            Assert.Equal("Switch Outgoing to Off to test. Matching never ends a call for you.", page.Text("volume-match-blocked"));
            Assert.Equal(1, page.Showing("The test or its settings changed."));
            held?.Finish();
            app.WaitForView(view => (string?)view["outgoing"]!["mode"] == mode);
        });
    }

    [Fact]
    public void Prompts_follow_the_key_and_Open_mic_and_Cancel_ends_the_test()
    {
        using var app = new AppRig();
        VolumeMatchPage.Operate(app, VolumeMatchPage.Ready(app, original: 0), page =>
        {
            page.OpenPanel();
            app.Keyboard.Down(KeyboardKey.F8);
            page.Press(VolumeMatchPage.Start);
            app.WaitForView(view => (bool)view["volumeMatch"]!["awaitingHold"]!);
            page.Relay();
            Assert.Equal("Release F8, then hold it again.", page.Text(VolumeMatchPage.Status));
            Assert.Equal(VolumeMatchPage.Status, page.Focused());
            app.Keyboard.Up(KeyboardKey.F8);
            page.Relay();
            app.Keyboard.Down(KeyboardKey.F8);
            page.Relay();
            Assert.Equal("Listening. Release F8 to end.", page.Text(VolumeMatchPage.Status));

            // Away from the panel the shell still says a test runs, offers the way back, and has the one Cancel.
            page.Page.ClickId("nav-session");
            Assert.True(page.Shows(VolumeMatchPage.FromSession));
            Assert.True(page.Shows("cancel"));
            Assert.Equal("Capturing", page.Page.TextOf("session-outgoing-speak-title"));
            Assert.Contains("only you hear", page.Page.TextOf("outgoing-now"), StringComparison.Ordinal);
            page.Press(VolumeMatchPage.FromSession);
            page.Press(VolumeMatchPage.Cancel);
            Assert.Null((string?)app.View["volumeMatch"]!["activeToken"]);
            Assert.Equal(VolumeMatchPage.Status, page.Focused());
            app.Keyboard.Up(KeyboardKey.F8);
            page.Relay();
            Assert.Empty(app.Steps.Given<RecognizeGiven>());

            Assert.True(app.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.OpenMic).IsSaved);
            page.Relay();
            page.StartTest();
            Assert.Equal("Say one sentence at your normal call volume, then pause.", page.Text(VolumeMatchPage.Status));
            page.Press(VolumeMatchPage.Cancel);

            Assert.True(app.Settings.SetOutgoingCaptureStyle(OutgoingCaptureStyle.PushToTalk).IsSaved);
            page.Relay();
            page.StartTest();
            page.Speak();
            page.Voice();
            Assert.Equal("Match your normal pass-through voice · Translated voice 40% → 50%", page.Text(VolumeMatchPage.Status));
            Assert.StartsWith("Your mic stays off while translating.", page.Text("volume-match-about"), StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("apply", "slider")]
    [InlineData("undo", "slider")]
    [InlineData("apply", "import")]
    [InlineData("undo", "import")]
    public void A_page_behind_a_later_edit_or_import_cannot_undo_it(string action, string change)
    {
        using var app = new AppRig();
        VolumeMatchPage.Operate(app, VolumeMatchPage.Ready(app), page =>
        {
            page.MatchOneSentence();
            var expected = 0.4;
            if (action == "undo")
            {
                page.Press(VolumeMatchPage.Apply);
                expected = app.Settings.Current.OutgoingVoiceVolume;
            }

            if (change == "slider")
            {
                // Away and back: the level is the offer's own again, but the user chose it.
                Assert.True(app.Settings.SetOutgoingVoiceVolume(0.7).IsSaved);
                Assert.True(app.Settings.SetOutgoingVoiceVolume(expected).IsSaved);
            }
            else
            {
                expected = 0.55;
                var read = app.Settings.Current with { OutgoingVoiceVolume = expected };
                Assert.True(app.Settings.Import(new SettingsImport(read, app.Settings.Current)).IsSaved);
            }

            page.Page.ClickId(action == "apply" ? VolumeMatchPage.Apply : VolumeMatchPage.Undo);
            page.HandToApp();
            Assert.Equal(expected, app.Settings.Current.OutgoingVoiceVolume);
            page.Relay();
            Assert.Equal(expected * 100, page.Slider(), 0.5);
            Assert.False(page.Shows(VolumeMatchPage.Apply) || page.Shows(VolumeMatchPage.Undo));
            Assert.Equal(1, page.Showing("The test or its settings changed."));
        });
    }

    [Theory]
    [InlineData("apply")]
    [InlineData("undo")]
    public void A_change_that_cannot_be_saved_is_told_once_and_can_be_tried_again(string action)
    {
        using var app = new AppRig();
        VolumeMatchPage.Operate(app, VolumeMatchPage.Ready(app), page =>
        {
            page.MatchOneSentence();
            var button = action == "apply" ? VolumeMatchPage.Apply : VolumeMatchPage.Undo;
            if (action == "undo")
            {
                page.Press(VolumeMatchPage.Apply);
            }

            var path = Path.Combine(app.Settings.Folder, SettingsStore.FileName);
            var (volume, slider, saved) = (app.Settings.Current.OutgoingVoiceVolume, page.Slider(), File.ReadAllBytes(path));
            string words;
            using (app.DenyCreatingSettingsFiles())
            {
                page.Press(button);
                words = page.Text(VolumeMatchPage.Refusal);
                Assert.Contains("could not be saved", words, StringComparison.OrdinalIgnoreCase);
                Assert.Equal(1, page.Showing(words));
                Assert.Equal("status", page.Page.Evaluate<string>("document.getElementById('volume-match-refusal').getAttribute('role')"));
                Assert.True(page.Shows(button));
                Assert.Equal((volume, slider), (app.Settings.Current.OutgoingVoiceVolume, page.Slider()));
                Assert.Equal(saved, File.ReadAllBytes(path));

                // Answered after the user has left: the shell says it once instead.
                page.Page.ClickId(button);
                page.HandToApp();
                page.Page.ClickId("nav-general");
                page.Relay();
                Assert.Equal(1, page.Showing(words));
                Assert.Equal(words, page.Text("note-text"));
            }

            page.Page.ClickId("nav-outgoing");
            page.Press(button);
            Assert.Equal("", page.Text(VolumeMatchPage.Refusal));
            Assert.NotEqual(volume, app.Settings.Current.OutgoingVoiceVolume);
        });
    }

    [Fact]
    public void The_applied_level_survives_a_restart_and_exports_in_the_same_form()
    {
        using var folder = new ScratchFolder();
        using var exports = new ScratchFolder();
        var (before, after) = (exports.File("before.tpsettings"), exports.File("after.tpsettings"));
        using (var app = new AppRig(storage: folder))
        {
            VolumeMatchPage.Operate(app, VolumeMatchPage.Ready(app), page =>
            {
                Assert.True(app.Settings.Export(before).IsSaved);
                page.MatchOneSentence();
                page.Press(VolumeMatchPage.Apply);
                Assert.True(app.Settings.Export(after).IsSaved);
                var said = page.App.View["volumeMatch"]!.ToJsonString();
                Assert.DoesNotContain("Enemy", said, StringComparison.Ordinal);
            });
        }

        using var again = new AppRig(storage: folder);
        Assert.Equal(0.25, again.Settings.Current.OutgoingVoiceVolume, 0.01);
        JsonObject Fields(string path) => JsonNode.Parse(string.Join("\n", File.ReadAllLines(path)[..^1]))!.AsObject();
        var (first, second) = (Fields(before), Fields(after));
        Assert.Equal(first.Select(field => field.Key), second.Select(field => field.Key));
        Assert.Single(first, field => !JsonNode.DeepEquals(field.Value, second[field.Key]));
    }

    [Fact]
    public void Session_leads_to_the_latest_spoken_result_without_recording_or_ending_the_ordinary_test()
    {
        using var app = new AppRig();
        VolumeMatchPage.Operate(app, VolumeMatchPage.Ready(app), page =>
        {
            page.Page.ClickId("start-headphone-test");
            page.Relay();
            app.WaitForView(view => (bool)view["headphoneTest"]!["awaitingHold"]!);
            page.Relay();
            Assert.False(page.Shows(VolumeMatchPage.FromSession));
            Assert.True((bool)app.PageAsks(900, "say-text", new() { ["text"] = "こんにちは", ["test"] = "true" })["accepted"]!);
            page.Relay();
            app.Steps.EndTranslate("Hello.");
            page.Relay();
            app.Steps.EndSynthesize(new SynthesizedClip(VolumeMatchRig.Phrase(0.25f, 24_000), 24_000));
            page.Relay();
            app.Advance(TimeSpan.FromSeconds(1));
            page.Relay();
            Assert.Equal("voiced", (string?)app.Entry(1)["outcome"]);
            Assert.False(page.Shows(VolumeMatchPage.FromSession));

            // Too quiet to judge.
            page.Speak(0.0001f);
            page.Voice();
            Assert.False(page.Shows(VolumeMatchPage.FromSession));

            page.Speak();
            page.Voice();
            page.Speak(0.25f);
            page.Voice();
            Assert.True((bool)app.View["headphoneTest"]!["active"]!);
            var (intents, steps) = (page.Page.Intents().Length, app.Local.Steps.Count);
            page.Press(VolumeMatchPage.FromSession);
            Assert.Equal("Match your mic at 50% · Translated voice 40% → 50%", page.Text(VolumeMatchPage.Status));
            Assert.Equal(VolumeMatchPage.Status, page.Focused());
            Assert.Equal((intents, steps), (page.Page.Intents().Length, app.Local.Steps.Count));
            Assert.True((bool)app.View["headphoneTest"]!["active"]!);
            Assert.Equal("The headphone test is on. Say another sentence to try again.", page.Text("volume-match-blocked"));
            Assert.False(page.Shows(VolumeMatchPage.FromSession));
            page.Press(VolumeMatchPage.Apply);
            Assert.True((bool)app.View["headphoneTest"]!["active"]!);
            page.Page.ClickId("nav-session");
            Assert.False(page.Shows(VolumeMatchPage.FromSession));
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_a_small_window_the_way_from_Session_covers_nothing_and_the_dock_leaves_it_out(bool afterACall)
    {
        using var app = new AppRig();
        VolumeMatchPage.Operate(app, VolumeMatchPage.Ready(app), page =>
        {
            if (afterACall)
            {
                Assert.True((bool)app.PageAsks("translating", 900)["accepted"]!);
                page.Relay();
                page.Speak();
                page.Voice(translated: "One on the left.");
                Assert.True((bool)app.PageAsks("off", 901)["accepted"]!);
                page.Relay();
                Assert.NotEmpty(app.ClipFrames());
            }

            page.Page.ClickId(afterACall ? "headphone-test-switch" : "start-headphone-test");
            page.Relay();
            app.WaitForView(view => (bool)view["headphoneTest"]!["awaitingHold"]!);
            page.Relay();
            page.Speak();
            page.Voice();
            Assert.True(page.Shows(VolumeMatchPage.FromSession));
            Assert.Equal("", page.Page.Evaluate<string>("""
                (() => {
                  const action = document.getElementById('session-volume-match');
                  const pane = action.closest('.transcript-pane');
                  const box = (element) => element.getBoundingClientRect();
                  const own = box(action);
                  if (own.top < box(pane).top || own.bottom > box(pane).bottom || own.right > box(pane).right) return 'cut off by its pane';
                  const prompt = document.getElementById('headphone-test-status');
                  if (prompt.scrollHeight > prompt.clientHeight + 1) return 'the prompt no longer fits beside it';
                  const others = [...pane.querySelectorAll('button, select, input, .line.translated, .line.recognized')]
                    .filter((other) => other !== action && other.checkVisibility());
                  if (!others.some((other) => other.matches('.line.translated'))) return 'no entry to read';
                  for (const other of others) {
                    // What scrolls out of the transcript is not on screen to be covered.
                    const log = other.closest('#transcript');
                    const at = box(other);
                    const top = log ? Math.max(at.top, box(log).top) : at.top;
                    const bottom = log ? Math.min(at.bottom, box(log).bottom) : at.bottom;
                    if (bottom - top > 1 && own.left < at.right - 1 && at.left < own.right - 1 && own.top < bottom - 1 && top < own.bottom - 1) {
                      return 'overlaps ' + (other.id || other.className);
                    }
                  }
                  const latest = others.filter((other) => other.matches('.line.translated')).at(-1);
                  const at = box(latest);
                  const hit = document.elementFromPoint(at.left + 4, at.top + at.height / 2);
                  return latest.contains(hit) ? '' : 'the latest translation is covered';
                })()
                """));
            // Reached by keyboard, it opens the panel and hands it the focus.
            page.Page.Evaluate<bool>("(document.getElementById('session-volume-match').focus(), true)");
            page.Page.KeyWithText("Enter", 13, "\r");
            page.Relay();
            Assert.Equal(VolumeMatchPage.Status, page.Focused());
            Assert.True(page.Page.Evaluate<bool>("document.getElementById('session-view').closest('.live-transcript-dock') !== null"));
            Assert.False(page.Shows(VolumeMatchPage.FromSession));
            Assert.Equal(1, page.Showing("Match my volume"));
            Assert.All([VolumeMatchPage.Preview, VolumeMatchPage.Apply], button => Assert.True(page.Shows(button), button));
        }, 533, 387);
    }

    [Fact]
    public void Levels_that_cannot_be_matched_and_a_missing_device_say_what_to_do()
    {
        using var app = new AppRig();
        var devices = VolumeMatchPage.Ready(app, original: 1);
        VolumeMatchPage.Operate(app, devices, page =>
        {
            page.OpenPanel();
            page.StartTest();
            page.Speak(0.49f);
            page.Voice();
            Assert.Equal("These levels cannot be matched safely. Check your mic distance and try another sentence.", page.Text(VolumeMatchPage.Status));
            Assert.False(page.Shows(VolumeMatchPage.Apply) || page.Shows(VolumeMatchPage.Preview));
            Assert.Equal("Try again", page.Text(VolumeMatchPage.Start));
            Assert.Equal((0.4, 1), (app.Settings.Current.OutgoingVoiceVolume, app.Settings.Current.OutgoingOriginalVolume));

            page.StartTest();
            page.Speak(0.0001f);
            page.Voice();
            Assert.Equal("Try a clear sentence at normal call volume, away from background noise.", page.Text(VolumeMatchPage.Status));

            devices.Headphones!.Remove();
            page.Relay();
            Assert.False(page.Shows(VolumeMatchPage.Start));
            Assert.NotEmpty(page.Text("volume-match-blocked"));
            page.Press("volume-match-fix");
            Assert.True(page.Shows("headphones-choice"));
            Assert.Empty(app.ClipFrames());
        });
    }

    /// <summary>The usual level of a voice whose edges a resampler can overshoot.</summary>
    private static float Level(IEnumerable<float> samples)
    {
        var sounding = samples.Select(Math.Abs).Where(sample => sample > 0.001f).Order().ToList();
        return sounding[sounding.Count * 3 / 4];
    }
}
