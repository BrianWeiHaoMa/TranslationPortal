using System.Text.Json.Nodes;
using TranslationPortal.Audio;
using TranslationPortal.Directions;
using TranslationPortal.Settings;
using TranslationPortal.Tests.Settings;
using TranslationPortal.Tests.Support;
using static TranslationPortal.Tests.Support.HeadlessPage;
using static TranslationPortal.Tests.Window.SoundsCardPageTests;

namespace TranslationPortal.Tests.Window;

/// <summary>
/// Settings that say what they do before they are changed, through the composed app and the shipped page operated with
/// a real pointer and keys: Cue volume is heard on the headphones when its save changes it and when Test is pressed (G30),
/// never on the virtual microphone and never on startup, an import, an equal or refused save, or with every sound
/// silenced; the four timing fields state their default and range and step on their grid while earlier builds' finer
/// values still load (G9, G10, G13, G31); Listening's explanation stands under its switch (G25); and a lag limit's
/// explanation leaves its own stepper usable (G15, G27).
/// </summary>
public sealed class SettingsFeedbackAndTimingPageTests
{
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_changed_cue_volume_save_plays_one_cue_on_the_headphones_at_the_new_volume_and_nothing_on_the_virtual_microphone(
        bool modeSoundsSilenced)
    {
        using var app = new AppRig();
        var headphones = app.MakeHeadphonesPresent();
        // The volume governs every group: silencing one group leaves the preview audible.
        Assert.True(app.Settings.SetModeSoundsSilenced(modeSoundsSilenced).IsSaved);
        app.PageLoaded();
        var start = headphones.Handed.Length;

        Assert.True((bool)app.PageAsks(900, "set-cue-volume", new JsonObject { ["value"] = "0.8" })["accepted"]!);
        app.Advance(Second);

        AssertPreview(headphones.Handed[start..], 0.8);
        Assert.Empty(app.ClipFrames());
    }

    [Fact]
    public void Nothing_plays_at_startup_on_an_equal_or_refused_save_with_sound_effects_off_or_on_an_import()
    {
        StandInEndpoint? headphones = null;
        using var app = new AppRig(beforeStart: rig =>
        {
            headphones = rig.Edge.AddHeadphones(format: StandInAudioEdge.Mono48k);
            Assert.True(rig.Settings.ChooseHeadphones(new DeviceChoice(headphones.Endpoint.Id, headphones.Endpoint.Name)).IsSaved);
            Assert.True(rig.Settings.SetCueVolume(0.9).IsSaved);
        });
        app.PageLoaded();
        app.Advance(Second);
        Assert.True(headphones!.Stream!.IsRunning);
        AssertSilent(headphones.Handed);

        var start = headphones.Handed.Length;
        Assert.True((bool)app.PageAsks(900, "set-cue-volume", new JsonObject { ["value"] = "0.9" })["accepted"]!);
        app.Advance(Second);
        AssertSilent(headphones.Handed[start..]);

        using (app.DenyCreatingSettingsFiles())
        {
            Assert.False((bool)app.PageAsks(901, "set-cue-volume", new JsonObject { ["value"] = "0.3" })["accepted"]!);
        }

        app.Advance(Second);
        AssertSilent(headphones.Handed[start..]);
        Assert.Equal(0.9, app.Settings.Current.CueVolume);

        Assert.True(app.Settings.SetSoundEffectsSilenced(true).IsSaved);
        Assert.True((bool)app.PageAsks(902, "set-cue-volume", new JsonObject { ["value"] = "0.4" })["accepted"]!);
        Assert.False((bool)app.PageAsks(903, "preview-cue-volume")["accepted"]!);
        app.Advance(Second);
        AssertSilent(headphones.Handed[start..]);

        using var otherPc = new ScratchFolder();
        using var elsewhere = new ScratchFolder();
        var exported = SettingsStore.Open(otherPc.Path);
        Assert.True(exported.SetCueVolume(0.2).IsSaved);
        var file = elsewhere.File("sounds.tpsettings");
        Assert.True(exported.Export(file).IsSaved);
        var reading = app.Settings.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(app.Settings.Import(reading.Import!).IsSaved);
        app.Settle();
        app.Advance(Second);
        Assert.Equal(0.2, app.Settings.Current.CueVolume);
        Assert.False(app.Settings.Current.SoundEffectsSilenced);
        AssertSilent(headphones.Handed[start..]);
    }

    [Fact]
    public async Task Test_plays_the_saved_volume_and_is_refused_with_arguments_without_headphones_and_once_quitting()
    {
        using (var bare = new AppRig())
        {
            bare.PageLoaded();
            var refused = bare.PageAsks(900, "preview-cue-volume");
            Assert.False((bool)refused["accepted"]!);
            Assert.Contains("headphones", (string?)refused["reason"], StringComparison.OrdinalIgnoreCase);
        }

        using var app = new AppRig();
        var headphones = app.MakeHeadphonesPresent();
        Assert.True(app.Settings.SetCueVolume(0.3).IsSaved);
        app.PageLoaded();
        var start = headphones.Handed.Length;

        Assert.False((bool)app.PageAsks(900, "preview-cue-volume", new JsonObject { ["volume"] = "1" })["accepted"]!);
        app.Advance(Second);
        AssertSilent(headphones.Handed[start..]);

        Assert.True((bool)app.PageAsks(901, "preview-cue-volume")["accepted"]!);
        app.Advance(Second);
        AssertPreview(headphones.Handed[start..], 0.3);
        Assert.Empty(app.ClipFrames());

        start = headphones.Handed.Length;
        await app.Directions.ShutDown().WaitAsync(EventWait.Limit);
        app.Directions.PreviewCueVolume();
        Assert.False((bool)app.PageAsks(902, "preview-cue-volume")["accepted"]!);
        app.Advance(Second);
        AssertSilent(headphones.Handed[start..]);
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light)]
    [InlineData(800, 580, ThemeChoice.Dark)]
    [InlineData(533, 387, ThemeChoice.Light)]
    public void On_the_Sounds_card_Test_a_slider_release_and_a_key_each_play_the_saved_volume_beside_its_default(
        int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        var headphones = app.MakeHeadphonesPresent();
        app.PageLoaded();

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Click("nav-hotkeys")], "", page =>
        {
            Assert.Equal("Cue volume", page.TextOf("cue-volume-label"));
            Assert.Equal("Default: 50%", page.TextOf("cue-volume-hint"));
            AssertReachable(page, "preview-cue-volume");
            AssertReachable(page, "cue-volume");
            Assert.True(page.Evaluate<bool>("document.querySelector('.sounds-card').scrollWidth <= document.querySelector('.sounds-card').clientWidth"));

            var start = headphones.Handed.Length;
            ClickAt(page, "preview-cue-volume");
            Answer(app, page);
            app.Advance(Second);
            AssertPreview(headphones.Handed[start..], 0.5);

            start = headphones.Handed.Length;
            ClickAt(page, "cue-volume", fraction: 1.0);
            Answer(app, page);
            app.Advance(Second);
            AssertPreview(headphones.Handed[start..], 1.0);

            start = headphones.Handed.Length;
            page.Key("ArrowLeft", 0x25);
            Answer(app, page);
            app.Advance(Second);
            AssertPreview(headphones.Handed[start..], 0.95);

            ClickAt(page, "sound-effects-switch");
            Answer(app, page);
            Assert.True(page.Evaluate<bool>("document.getElementById('preview-cue-volume').disabled"));
            return true;
        });
        Assert.Empty(app.ClipFrames());
    }

    [Fact]
    public void A_view_arriving_while_the_volume_is_held_keeps_the_thumb_and_the_release_saves_it_and_each_Test_press_asks()
    {
        using var app = new AppRig();
        app.MakeHeadphonesPresent();
        app.PageLoaded();

        OperateAtCssViewport(1280, 800, [.. app.Sent.Select(Deliver), Click("nav-hotkeys")], "", page =>
        {
            var box = page.Evaluate<double[]>("""
                (() => {
                  const slider = document.getElementById('cue-volume');
                  slider.scrollIntoView({ block: 'center' });
                  const box = slider.getBoundingClientRect();
                  return [box.left, box.top + box.height / 2, box.width];
                })()
                """);
            var (left, y, end) = (box[0] + box[2] / 2, box[1], box[0] + box[2] - 1);
            page.Move(left, y);
            page.Press(left, y);
            page.DragTo(end, y);
            // Another setting changes while the thumb is held: the host sends a new view.
            var sent = app.Sent.Count;
            Assert.True(app.Settings.SetMonitorVolume(0.3).IsSaved);
            app.Settle();
            foreach (var message in app.Sent.Skip(sent).ToArray())
            {
                page.Deliver(message);
            }

            Assert.Equal("100", page.Evaluate<string>("document.getElementById('cue-volume').value"));
            page.Release(end, y);
            var saves = page.Intents().Select(text => JsonNode.Parse(text)!).Where(intent => (string?)intent["name"] == "set-cue-volume").ToList();
            Assert.Equal("1", (string?)Assert.Single(saves)["arguments"]!["value"]);

            ClickAt(page, "preview-cue-volume");
            ClickAt(page, "preview-cue-volume");
            Assert.Equal(2, page.Intents().Count(text => (string?)JsonNode.Parse(text)!["name"] == "preview-cue-volume"));
            return true;
        });
    }

    [Fact]
    public void Test_waits_for_headphones_and_General_shows_the_conversation_memory_default()
    {
        using var app = new AppRig();
        app.PageLoaded();

        OperateAtCssViewport(800, 580, [.. app.Sent.Select(Deliver), Click("nav-hotkeys")], "", page =>
        {
            Assert.True(page.Evaluate<bool>("document.getElementById('preview-cue-volume').disabled"));
            var sent = app.Sent.Count;
            app.MakeHeadphonesPresent();
            foreach (var message in app.Sent.Skip(sent).ToArray())
            {
                page.Deliver(message);
            }

            Assert.False(page.Evaluate<bool>("document.getElementById('preview-cue-volume').disabled"));
            page.ClickId("nav-general");
            Assert.EndsWith("Default: 8.", page.TextOf("recent-conversation-hint"), StringComparison.Ordinal);
            return true;
        });
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Dark)]
    [InlineData(800, 580, ThemeChoice.Light)]
    [InlineData(533, 387, ThemeChoice.Dark)]
    public void The_timing_fields_state_their_default_and_range_and_snap_earlier_finer_values_to_their_step(
        int width, int height, ThemeChoice theme)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        // Values an earlier build let the user type to the millisecond.
        Assert.True(app.Settings.SetOpenMicPauseMilliseconds(1275).IsSaved);
        Assert.True(app.Settings.SetOpenMicMaximumMilliseconds(15500).IsSaved);
        Assert.True(app.Settings.SetIncomingPauseMilliseconds(1275).IsSaved);
        Assert.True(app.Settings.SetIncomingMaximumMilliseconds(15500).IsSaved);
        app.PageLoaded();

        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Click("nav-outgoing")], "", page =>
        {
            var relayed = 0;
            Assert.StartsWith("Default 0.8 s (0.1–5 s). ", page.TextOf("open-mic-pause-hint"), StringComparison.Ordinal);
            Assert.StartsWith("Default 15 s (1–60 s). ", page.TextOf("open-mic-maximum-hint"), StringComparison.Ordinal);
            Assert.Equal("1.275", Value(page, "open-mic-pause"));
            Assert.True(page.Evaluate<bool>("document.getElementById('open-mic-pause-error').hidden"));

            ClickStep(page, "open-mic-pause", 1);
            relayed = page.Relay(app, relayed);
            Assert.Equal(1300, app.Settings.Current.OpenMicPauseMilliseconds);
            Assert.Equal("1.3", Value(page, "open-mic-pause"));

            page.ClickId("open-mic-maximum");
            page.Key("ArrowUp", 38);
            Assert.Equal("16", Value(page, "open-mic-maximum"));
            page.KeyWithText("Enter", 13, "\r");
            relayed = page.Relay(app, relayed);
            Assert.Equal(16000, app.Settings.Current.OpenMicMaximumMilliseconds);

            page.ClickId("nav-incoming");
            Assert.StartsWith("Default 0.8 s (0.1–5 s). ", page.TextOf("incoming-pause-hint"), StringComparison.Ordinal);
            Assert.StartsWith("Default 15 s (1–60 s). ", page.TextOf("incoming-maximum-hint"), StringComparison.Ordinal);
            Assert.Equal("1.275", Value(page, "incoming-pause"));
            ClickStep(page, "incoming-pause", -1);
            relayed = page.Relay(app, relayed);
            Assert.Equal(1200, app.Settings.Current.IncomingPauseMilliseconds);

            page.ClickId("incoming-maximum");
            page.Key("ArrowDown", 40);
            Assert.Equal("15", Value(page, "incoming-maximum"));
            page.KeyWithText("Enter", 13, "\r");
            page.Relay(app, relayed);
            Assert.Equal(15000, app.Settings.Current.IncomingMaximumMilliseconds);

            // A finer typed value names the step and is not saved; leaving the field shows the saved value again.
            ReplaceText(page, "incoming-pause", "1.25");
            Assert.Contains("in increments of 0.1 seconds", page.TextOf("incoming-pause-error"), StringComparison.Ordinal);
            page.KeyWithText("Enter", 13, "\r");
            page.ClickId("incoming-voice-volume");
            Assert.Equal("1.2", Value(page, "incoming-pause"));
            return true;
        });
    }

    [Fact]
    public void Earlier_builds_millisecond_timings_load_from_settings_json_and_an_export_unchanged()
    {
        using var data = new ScratchFolder();
        var earlier = new JsonObject
        {
            ["version"] = "0.9.0",
            ["openMicPauseMilliseconds"] = 1275,
            ["openMicMaximumMilliseconds"] = 15125,
            ["incomingPauseMilliseconds"] = 333,
            ["incomingMaximumMilliseconds"] = 2001,
        };
        File.WriteAllText(data.File(SettingsStore.FileName), earlier.ToJsonString());
        var opened = SettingsStore.Open(data.Path).Current;
        Assert.Equal((1275, 15125, 333, 2001),
            (opened.OpenMicPauseMilliseconds, opened.OpenMicMaximumMilliseconds, opened.IncomingPauseMilliseconds, opened.IncomingMaximumMilliseconds));

        using var otherPc = new ScratchFolder();
        var file = otherPc.File("earlier.tpsettings");
        File.WriteAllBytes(file, SettingsImportTests.Seal(earlier));
        var target = SettingsStore.Open(otherPc.Path);
        var reading = target.ReadImport(file);
        Assert.Null(reading.Refusal);
        Assert.True(target.Import(reading.Import!).IsSaved);
        Assert.Equal((1275, 15125, 333, 2001),
            (target.Current.OpenMicPauseMilliseconds, target.Current.OpenMicMaximumMilliseconds,
                target.Current.IncomingPauseMilliseconds, target.Current.IncomingMaximumMilliseconds));
    }

    [Theory]
    [InlineData(1280, 800, ThemeChoice.Light, false)]
    [InlineData(1280, 800, ThemeChoice.Dark, true)]
    [InlineData(800, 580, ThemeChoice.Dark, false)]
    [InlineData(800, 580, ThemeChoice.Light, true)]
    [InlineData(533, 387, ThemeChoice.Light, false)]
    [InlineData(533, 387, ThemeChoice.Dark, true)]
    public void Listening_explains_itself_inline_and_a_lag_limit_explanation_leaves_its_stepper_usable(
        int width, int height, ThemeChoice theme, bool docked)
    {
        using var app = new AppRig();
        Assert.True(app.Settings.ChooseTheme(theme).IsSaved);
        app.MakeEverythingPresent();
        app.PageLoaded();
        if (docked)
        {
            // Translating docks the transcript beside or under the view.
            Assert.True((bool)app.PageAsks("translating")["accepted"]!);
        }

        app.Settle();
        OperateAtCssViewport(width, height, [.. app.Sent.Select(Deliver), Click("nav-incoming")], "", page =>
        {
            Assert.False(page.Evaluate<bool>("Boolean(document.getElementById('listening-info'))"));
            var listening = page.Evaluate<JsonObject>("""
                (() => {
                  const hint = document.getElementById('listening-hint');
                  hint.scrollIntoView({ block: 'center' });
                  const box = hint.getBoundingClientRect();
                  return { words: hint.textContent, shown: !hint.hidden && box.height > 0 && !hint.closest('.info-popover'),
                    onTop: hint.contains(document.elementFromPoint(box.left + 4, box.top + box.height / 2)),
                    described: document.getElementById('listening').getAttribute('aria-describedby').split(/\s+/).includes('listening-hint') };
                })()
                """);
            Assert.True((bool)listening["shown"]! && (bool)listening["onTop"]! && (bool)listening["described"]!);
            Assert.Matches("Heard and never voiced.*after your first direction switch", (string)listening["words"]!);

            foreach (var (tab, button, select) in new[] { ("nav-outgoing", "outgoing-lag-info", "outgoing-lag-limit"), ("nav-incoming", "incoming-lag-info", "incoming-lag-limit") })
            {
                page.ClickId(tab);
                foreach (var edge in new[] { "start", "end" })
                {
                    // The lag limit's whole field at the pane's top or bottom edge, as a user scrolls to it.
                    var middle = page.Evaluate<double[]>($$"""
                        (() => {
                          const button = document.getElementById('{{button}}');
                          button.closest('.field').scrollIntoView({ block: '{{edge}}' });
                          const box = button.getBoundingClientRect();
                          return [box.left + box.width / 2, box.top + box.height / 2];
                        })()
                        """);
                    page.Move(middle[0], middle[1]);
                    page.Press(middle[0], middle[1]);
                    page.Release(middle[0], middle[1]);
                    var placed = page.Evaluate<string>($$"""
                        (() => {
                          const popover = document.getElementById('{{button}}'.replace('-info', '-hint'));
                          if (popover.hidden) return 'did not open';
                          const p = popover.getBoundingClientRect();
                          const rail = document.querySelector('.rail').getBoundingClientRect();
                          if (p.left < rail.right || p.top < 0 || p.right > innerWidth || p.bottom > innerHeight) return 'outside the window at ' + JSON.stringify(p);
                          if (popover.scrollHeight > popover.clientHeight + 1) return 'cut short';
                          const stepper = document.getElementById('{{select}}').closest('.stepper-input');
                          for (const control of [document.getElementById('{{select}}'), ...stepper.querySelectorAll('button')]) {
                            const box = control.getBoundingClientRect();
                            if (document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2) !== control) return '#' + (control.id || control.getAttribute('aria-label')) + ' is covered';
                          }
                          return 'clear';
                        })()
                        """);
                    Assert.True(placed == "clear", $"{button} at {width}x{height} ({edge}): {placed}");
                    // The stepper's + is pressed with the explanation open: it takes the click.
                    var before = page.Intents().Length;
                    ClickSelector(page, $"[data-lag-target='{select}'][data-step-dir='1']");
                    Assert.Equal(before + 1, page.Intents().Length);
                }
            }

            return true;
        });
    }

    private static void AssertPreview(float[] samples, double volume)
    {
        var heard = HeardCues.TrimSilence(samples);
        var made = HeardCues.ReferenceCue(ProductSound.EnteredTranslating);
        var scale = (float)(volume / SettingsRules.DefaultCueVolume);
        Assert.Equal(made.Length, heard.Length);
        Assert.All(heard.Zip(made), pair => Assert.Equal(pair.Second * scale, pair.First, 1e-6f));
    }

    private static void AssertSilent(float[] samples) => Assert.Empty(HeardCues.TrimSilence(samples));

    private static void AssertReachable(PointerSession page, string id) =>
        Assert.True(page.Evaluate<bool>($$"""
            (() => {
              const control = document.getElementById('{{id}}');
              control.scrollIntoView({ block: 'center' });
              const box = control.getBoundingClientRect();
              return box.left >= 0 && box.right <= innerWidth && box.top >= 0 && box.bottom <= innerHeight
                && document.elementFromPoint(box.left + box.width / 2, box.top + box.height / 2) === control;
            })()
            """), $"#{id} is not whole in the window and on top.");

    private static string Value(PointerSession page, string id) => page.Evaluate<string>($"document.getElementById('{id}').value");

    private static void ClickStep(PointerSession page, string field, int direction) =>
        ClickSelector(page, $"[data-step-target='{field}'][data-step-dir='{direction}']");

    /// <summary>A real click at the middle of the element <paramref name="selector"/> names, scrolled into view.</summary>
    private static void ClickSelector(PointerSession page, string selector)
    {
        var middle = page.Evaluate<double[]>($$"""
            (() => {
              const element = document.querySelector("{{selector}}");
              element.scrollIntoView({ block: 'nearest' });
              const box = element.getBoundingClientRect();
              return [box.left + box.width / 2, box.top + box.height / 2];
            })()
            """);
        page.Move(middle[0], middle[1]);
        page.Press(middle[0], middle[1]);
        page.Release(middle[0], middle[1]);
    }

    private static void ReplaceText(PointerSession page, string id, string text)
    {
        page.ClickId(id);
        page.Key("a", 65, control: true);
        page.Key("Backspace", 8);
        page.TypeText(text);
    }
}
